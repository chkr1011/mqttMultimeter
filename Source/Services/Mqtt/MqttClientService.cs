using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Threading.Channels;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Common;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Services.Scripting;
using MQTTnet;
using MQTTnet.Diagnostics.Logger;
using MQTTnet.Diagnostics.PacketInspection;
using MQTTnet.Exceptions;
using MQTTnet.Protocol;

namespace mqttMultimeter.Services.Mqtt;

public class MqttClientService : IMqttClientService
{
    const int ChannelCapacity = 50_000;
    const int UiBufferWindowMs = 200;
    const int CounterUpdateIntervalMs = 200;

    readonly ILogger<MqttClientService> _logger;
    readonly IScriptHookService? _scriptHookService;
    readonly MqttNetEventLogger _mqttNetEventLogger = new();

    Channel<MqttApplicationMessageReceivedEventArgs>? _receivedMessagesChannel;
    Channel<InspectMqttPacketEventArgs>? _packetInspectionChannel;
    CancellationTokenSource? _channelCancellationTokenSource;
    Task? _receivedMessagesTask;
    Task? _packetInspectionTask;
    Task? _keepAliveTask;
    bool _waitForMessageChannel;
    bool _isInspectingPackets;

    Subject<MqttApplicationMessageReceivedEventArgs>? _messageSubject;
    Subject<InspectMqttPacketEventArgs>? _packetSubject;
    Subject<MqttNetLogMessagePublishedEventArgs>? _logSubject;
    IObservable<MqttApplicationMessageReceivedEventArgs>? _messageStream;
    IObservable<InspectMqttPacketEventArgs>? _packetStream;
    IObservable<MqttNetLogMessagePublishedEventArgs>? _logStream;

    IMqttClient? _mqttClient;
    long _receivedPacketsCount;
    long _receivedMessagesCount;
    long _enqueuedMessagesCount;
    long _notifiedMessagesCount;
    long _droppedMessagesCount;

    public MqttClientService(ILogger<MqttClientService> logger, IScriptHookService? scriptHookService = null)
    {
        _logger = logger;
        _scriptHookService = scriptHookService;
        _mqttNetEventLogger.LogMessagePublished += OnLogMessagePublished;
    }

    public event Action<StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs>>? MessageStreamConnected;

    public event Action? MessageStreamDisconnected;

    public event Action<StreamConnectedEventArgs<InspectMqttPacketEventArgs>>? PacketStreamConnected;

    public event Action? PacketStreamDisconnected;

    public event Action<StreamConnectedEventArgs<MqttNetLogMessagePublishedEventArgs>>? LogStreamConnected;

    public event Action? LogStreamDisconnected;

    public event EventHandler<MqttClientDisconnectedEventArgs>? Disconnected;

    public event Func<CancellationToken, Task>? Disconnecting;

    public bool IsConnected => _mqttClient?.IsConnected == true;

    public long ReceivedMessagesCount => _receivedMessagesCount;

    public long NotifiedMessagesCount => _notifiedMessagesCount;

    public long BufferedMessagesCount => Math.Max(0, _enqueuedMessagesCount - _notifiedMessagesCount - _droppedMessagesCount);

    public long DroppedMessagesCount => _droppedMessagesCount;

    public bool IsDroppingMessagesOnOverload => !_waitForMessageChannel;

    public int MaxUiItems { get; private set; } = MessageProcessingOptionsViewModel.DefaultMaxUiItems;

    public bool IsSysTopicIsolationEnabled { get; set; }

    internal Func<Action, Task> UiThreadInvoker { get; set; } = UiThreadDispatcher.InvokeAsync;

    public async Task<MqttClientConnectResult> Connect(ConnectionItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (_mqttClient is not null)
        {
            if (_mqttClient.IsConnected)
            {
                await RaiseDisconnectingAsync().ConfigureAwait(false);
            }

            DetachClientHandlers();
            await StopReactiveStreamsAsync().ConfigureAwait(false);
            await StopChannelProcessingAsync().ConfigureAwait(false);

            try
            {
                if (_mqttClient.IsConnected)
                {
                    await _mqttClient.DisconnectAsync().ConfigureAwait(false);
                }
            }
            finally
            {
                _mqttClient.Dispose();
                _mqttClient = null;
            }
        }

        _mqttClient = new MqttClientFactory(_mqttNetEventLogger).CreateMqttClient();
        _mqttClient.DisconnectedAsync += OnDisconnected;

        var clientOptions = MqttClientOptionsFactory.Build(item);

        _mqttClient.ApplicationMessageReceivedAsync += OnApplicationMessageReceived;

        // Always register InspectPacketAsync BEFORE connecting because MQTTnet's AsyncEvent
        // is not thread-safe to subscribe/unsubscribe while packets are arriving.
        _mqttClient.InspectPacketAsync += OnInspectPacket;

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(item.ServerOptions.CommunicationTimeout));
        MqttClientConnectResult result;
        try
        {
            result = await _mqttClient.ConnectAsync(clientOptions, timeout.Token);
        }
        catch (OperationCanceledException ex)
        {
            DetachClientHandlers();

            if (timeout.IsCancellationRequested)
            {
                throw new MqttCommunicationTimedOutException(ex);
            }

            throw;
        }
        catch
        {
            DetachClientHandlers();
            throw;
        }

        PrepareChannelProcessing(item.MessageProcessingOptions);
        await StartReactiveStreamsAsync(
            BuildBrokerKey(item.ServerOptions),
            result.IsSessionPresent,
            item.SessionOptions.ClientId).ConfigureAwait(false);
        StartChannelConsumers();

        var keepAliveSeconds = item.SessionOptions.KeepAliveInterval;
        if (result.ServerKeepAlive > 0 && (keepAliveSeconds == 0 || result.ServerKeepAlive < keepAliveSeconds))
        {
            keepAliveSeconds = result.ServerKeepAlive;
        }

        if (keepAliveSeconds > 0)
        {
            _keepAliveTask = MqttKeepAliveMonitor.RunAsync(
                _mqttClient,
                TimeSpan.FromSeconds(keepAliveSeconds),
                () => Volatile.Read(ref _receivedPacketsCount),
                _logger,
                _channelCancellationTokenSource!.Token);
        }

        return result;
    }

    public async Task Disconnect()
    {
        ThrowIfNotConnected();

        await RaiseDisconnectingAsync().ConfigureAwait(false);
        await _mqttClient!.DisconnectAsync().ConfigureAwait(false);
        await StopReactiveStreamsAsync().ConfigureAwait(false);
        await StopChannelProcessingAsync().ConfigureAwait(false);
    }

    public async Task<MqttClientPublishResult> Publish(MqttApplicationMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        ThrowIfNotConnected();

        return await _mqttClient!.PublishAsync(message, cancellationToken);
    }

    public async Task<MqttClientPublishResult> Publish(PublishItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);

        ThrowIfNotConnected();

        var applicationMessage = await MqttMessageMapper.BuildPublishMessageAsync(item);
        if (_scriptHookService is not null)
        {
            applicationMessage = _scriptHookService.ApplyPublishPreProcessors(applicationMessage);
        }

        return await _mqttClient!.PublishAsync(applicationMessage);
    }

    public async Task<MqttClientSubscribeResult> Subscribe(SubscriptionItemViewModel subscriptionItem)
    {
        ArgumentNullException.ThrowIfNull(subscriptionItem);

        ThrowIfNotConnected();

        var subscribeOptions = MqttMessageMapper.BuildSubscribeOptions(subscriptionItem);
        return await _mqttClient!.SubscribeAsync(subscribeOptions).ConfigureAwait(false);
    }

    public async Task<MqttClientSubscribeResult> Subscribe(
        string topicFilter,
        MqttQualityOfServiceLevel qualityOfServiceLevel = MqttQualityOfServiceLevel.AtMostOnce,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topicFilter);

        ThrowIfNotConnected();

        var subscribeOptions = MqttMessageMapper.BuildSubscribeOptions(topicFilter, qualityOfServiceLevel);
        return await _mqttClient!.SubscribeAsync(subscribeOptions, cancellationToken).ConfigureAwait(false);
    }

    public async Task<MqttClientUnsubscribeResult> Unsubscribe(SubscriptionItemViewModel subscriptionItem)
    {
        ArgumentNullException.ThrowIfNull(subscriptionItem);

        ThrowIfNotConnected();

        return await _mqttClient!.UnsubscribeAsync(subscriptionItem.Topic).ConfigureAwait(false);
    }

    public async Task<MqttClientUnsubscribeResult> Unsubscribe(string topicFilter, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topicFilter);

        ThrowIfNotConnected();

        return await _mqttClient!.UnsubscribeAsync(topicFilter, cancellationToken).ConfigureAwait(false);
    }

    public void StartInspectingPackets()
    {
        ThrowIfNotConnected();
        _isInspectingPackets = true;
    }

    public void StopInspectingPackets()
    {
        _isInspectingPackets = false;
    }

    async Task OnApplicationMessageReceived(MqttApplicationMessageReceivedEventArgs eventArgs)
    {
        _receivedMessagesCount++;

        eventArgs.AutoAcknowledge = !_waitForMessageChannel;
        var channel = _receivedMessagesChannel;
        if (channel is null)
        {
            return;
        }

        try
        {
            if (_waitForMessageChannel)
            {
                var cancellationToken = _channelCancellationTokenSource?.Token ?? CancellationToken.None;
                await channel.Writer.WriteAsync(eventArgs, cancellationToken).ConfigureAwait(false);
                _enqueuedMessagesCount++;
            }
            else if (channel.Writer.TryWrite(eventArgs))
            {
                _enqueuedMessagesCount++;
            }
        }
        catch (OperationCanceledException e)
        {
            _logger.LogReceivedMessageWriteFailed(e);
        }
    }

    Task OnInspectPacket(InspectMqttPacketEventArgs eventArgs)
    {
        if (eventArgs.Direction == MqttPacketFlowDirection.Inbound)
        {
            Volatile.Write(ref _receivedPacketsCount, _receivedPacketsCount + 1);
        }

        if (!_isInspectingPackets)
        {
            return Task.CompletedTask;
        }

        var channel = _packetInspectionChannel;
        if (channel is null)
        {
            return Task.CompletedTask;
        }

        if (!channel.Writer.TryWrite(eventArgs))
        {
            _logger.LogPacketInspectionWriteFailed();
        }

        return Task.CompletedTask;
    }

    async Task ConsumeReceivedMessagesAsync(
        ChannelReader<MqttApplicationMessageReceivedEventArgs> reader,
        CancellationToken cancellationToken)
    {
        try
        {
            while (await reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
            {
                while (reader.TryRead(out var eventArgs))
                {
                    _notifiedMessagesCount++;
                    _messageSubject?.OnNext(eventArgs);

                    if (!eventArgs.AutoAcknowledge && _mqttClient?.IsConnected == true)
                    {
                        try
                        {
                            await eventArgs.AcknowledgeAsync(cancellationToken).ConfigureAwait(false);
                        }
                        catch (OperationCanceledException)
                        {
                            throw;
                        }
                        catch (Exception ex) when (ex is MqttCommunicationException or ObjectDisposedException or InvalidOperationException)
                        {
                            _logger.LogMessageAcknowledgeFailed(eventArgs.PacketIdentifier, ex);
                        }
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogReceivedMessagesProcessingCanceled();
        }
    }

    async Task ConsumePacketInspectionsAsync(
        ChannelReader<InspectMqttPacketEventArgs> reader,
        CancellationToken cancellationToken)
    {
        try
        {
            while (await reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
            {
                while (reader.TryRead(out var eventArgs))
                {
                    _packetSubject?.OnNext(eventArgs);
                }
            }
        }
        catch (OperationCanceledException)
        {
            _logger.LogPacketInspectionProcessingCanceled();
        }
    }

    void PrepareChannelProcessing(MessageProcessingOptionsViewModel options)
    {
        _channelCancellationTokenSource?.Dispose();
        _channelCancellationTokenSource = new CancellationTokenSource();

        MaxUiItems = Math.Clamp(
            options.MaxUiItems,
            MessageProcessingOptionsViewModel.MinMaxUiItems,
            MessageProcessingOptionsViewModel.MaxMaxUiItems);

        _receivedMessagesCount = 0;
        _enqueuedMessagesCount = 0;
        _notifiedMessagesCount = 0;
        _droppedMessagesCount = 0;

        _waitForMessageChannel = !options.DropMessagesOnOverload;

        var boundedMessageOptions = new BoundedChannelOptions(ChannelCapacity)
        {
            FullMode = options.DropMessagesOnOverload
                ? BoundedChannelFullMode.DropOldest
                : BoundedChannelFullMode.Wait,
            SingleReader = true,
            SingleWriter = true
        };

        var boundedInspectionOptions = new BoundedChannelOptions(ChannelCapacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        };

        _receivedMessagesChannel = Channel.CreateBounded<MqttApplicationMessageReceivedEventArgs>(boundedMessageOptions, OnMessageDropped);
        _packetInspectionChannel = Channel.CreateBounded<InspectMqttPacketEventArgs>(boundedInspectionOptions, OnPacketInspectionDropped);
    }

    void StartChannelConsumers()
    {
        var cancellationToken = _channelCancellationTokenSource!.Token;

        _receivedMessagesTask = Task.Factory.StartNew(
            () => ConsumeReceivedMessagesAsync(_receivedMessagesChannel!.Reader, cancellationToken),
            cancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).Unwrap();

        _packetInspectionTask = Task.Factory.StartNew(
            () => ConsumePacketInspectionsAsync(_packetInspectionChannel!.Reader, cancellationToken),
            cancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).Unwrap();
    }

    async Task StopChannelProcessingAsync()
    {
        var cancellationTokenSource = _channelCancellationTokenSource;
        if (cancellationTokenSource is null)
        {
            return;
        }

        try
        {
            await cancellationTokenSource.CancelAsync().ConfigureAwait(false);
            _receivedMessagesChannel?.Writer.TryComplete();
            _packetInspectionChannel?.Writer.TryComplete();

            var tasks = new List<Task>(3);
            if (_receivedMessagesTask is not null)
            {
                tasks.Add(_receivedMessagesTask);
            }

            if (_packetInspectionTask is not null)
            {
                tasks.Add(_packetInspectionTask);
            }

            if (_keepAliveTask is not null)
            {
                tasks.Add(_keepAliveTask);
            }

            if (tasks.Count > 0)
            {
                try
                {
                    await Task.WhenAll(tasks).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    // Expected during normal shutdown after CancelAsync().
                }
                catch (Exception ex)
                {
                    _logger.LogChannelProcessingShutdownError(ex);
                }
            }
        }
        finally
        {
            _receivedMessagesTask = null;
            _packetInspectionTask = null;
            _keepAliveTask = null;
            _receivedMessagesChannel = null;
            _packetInspectionChannel = null;
            _channelCancellationTokenSource = null;
            cancellationTokenSource.Dispose();
        }
    }

    Task OnDisconnected(MqttClientDisconnectedEventArgs eventArgs)
    {
        Dispatcher.UIThread.Post(state =>
        {
            var args = (MqttClientDisconnectedEventArgs)state!;
            Disconnected?.Invoke(this, args);
        }, eventArgs);

        return Task.CompletedTask;
    }

    void OnMessageDropped(MqttApplicationMessageReceivedEventArgs e)
    {
        _droppedMessagesCount++;
        _logger.LogReceivedMessageDropped(e.PacketIdentifier);
    }

    void OnPacketInspectionDropped(InspectMqttPacketEventArgs e)
    {
        _logger.LogPacketInspectionDropped();
    }

    void OnLogMessagePublished(object? sender, MqttNetLogMessagePublishedEventArgs e)
    {
        _logSubject?.OnNext(e);
    }

    internal static string BuildBrokerKey(ServerOptionsViewModel serverOptions)
    {
        ArgumentNullException.ThrowIfNull(serverOptions);

        var normalizedHost = (serverOptions.Host ?? string.Empty).Trim().ToLowerInvariant();
        return serverOptions.SelectedTransport.Value == Transport.Tcp
            ? $"tcp://{normalizedHost}:{serverOptions.Port}"
            : $"ws://{normalizedHost}";
    }

    internal Task StartReactiveStreamsAsync(
        string? brokerKey = null,
        bool isSessionPresent = false,
        string? clientId = null)
    {
        return UiThreadInvoker(() =>
        {
            _messageSubject = new Subject<MqttApplicationMessageReceivedEventArgs>();
            _messageStream = _messageSubject.Publish().RefCount();

            _packetSubject = new Subject<InspectMqttPacketEventArgs>();
            _packetStream = _packetSubject.Publish().RefCount();

            _logSubject = new Subject<MqttNetLogMessagePublishedEventArgs>();
            _logStream = _logSubject.Publish().RefCount();

            MessageStreamConnected?.Invoke(new StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs>(
                _messageStream, UiBufferWindowMs, MaxUiItems, CounterUpdateIntervalMs, brokerKey, isSessionPresent, clientId));
            PacketStreamConnected?.Invoke(new StreamConnectedEventArgs<InspectMqttPacketEventArgs>(
                _packetStream, UiBufferWindowMs, MaxUiItems, CounterUpdateIntervalMs, brokerKey, isSessionPresent, clientId));
            LogStreamConnected?.Invoke(new StreamConnectedEventArgs<MqttNetLogMessagePublishedEventArgs>(
                _logStream, UiBufferWindowMs, MaxUiItems, CounterUpdateIntervalMs, brokerKey, isSessionPresent, clientId));
        });
    }

    async Task RaiseDisconnectingAsync()
    {
        var handlers = Disconnecting;
        if (handlers is null)
        {
            return;
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        foreach (var handler in handlers.GetInvocationList().Cast<Func<CancellationToken, Task>>())
        {
            try
            {
                await handler(timeout.Token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Pre-disconnect handler failed.");
            }
        }
    }

    internal Task StopReactiveStreamsAsync()
    {
        return UiThreadInvoker(() =>
        {
            _messageSubject?.OnCompleted();
            _messageSubject?.Dispose();
            _messageSubject = null;
            _messageStream = null;

            _packetSubject?.OnCompleted();
            _packetSubject?.Dispose();
            _packetSubject = null;
            _packetStream = null;

            _logSubject?.OnCompleted();
            _logSubject?.Dispose();
            _logSubject = null;
            _logStream = null;

            MessageStreamDisconnected?.Invoke();
            PacketStreamDisconnected?.Invoke();
            LogStreamDisconnected?.Invoke();
        });
    }

    void DetachClientHandlers()
    {
        if (_mqttClient is null)
        {
            return;
        }

        _mqttClient.ApplicationMessageReceivedAsync -= OnApplicationMessageReceived;
        _mqttClient.InspectPacketAsync -= OnInspectPacket;
        _mqttClient.DisconnectedAsync -= OnDisconnected;
    }

    void ThrowIfNotConnected()
    {
        if (_mqttClient is null || !_mqttClient.IsConnected)
        {
            throw new InvalidOperationException("The MQTT client is not connected.");
        }
    }
}
