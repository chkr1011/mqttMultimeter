using System.Net.Security;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Channels;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Controls;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Services.Scripting;
using mqttMultimeter.Services.Secrets;
using MQTTnet;
using MQTTnet.Diagnostics.Logger;
using MQTTnet.Diagnostics.PacketInspection;
using MQTTnet.Exceptions;
using MQTTnet.Protocol;

namespace mqttMultimeter.Services.Mqtt;

public class MqttClientService : IMqttClientService, IAsyncDisposable
{
    const int ChannelCapacity = 50_000;
    const int UiBufferWindowMs = 200;
    const int CounterUpdateIntervalMs = 200;

    // The MQTTnet default (8 KB) also sets the size of the socket receive buffer. That limits the
    // download to a few KB per round trip, which is too slow for a busy broker on the internet.
    const int TcpBufferSize = 1024 * 1024;

    static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(2);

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

    // Reactive subjects for hot observable streams (one per session)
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

    /// <summary>
    /// Raised when a new message stream becomes available (on Connect).
    /// Subscribers should use this to subscribe to the observable for message data.
    /// </summary>
    public event Action<StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs>>? MessageStreamConnected;

    /// <summary>
    /// Raised when the message stream ends (on Disconnect).
    /// Subscribers should dispose their subscriptions.
    /// </summary>
    public event Action? MessageStreamDisconnected;

    /// <summary>
    /// Raised when a new packet inspection stream becomes available (on Connect).
    /// </summary>
    public event Action<StreamConnectedEventArgs<InspectMqttPacketEventArgs>>? PacketStreamConnected;

    /// <summary>
    /// Raised when the packet inspection stream ends (on Disconnect).
    /// </summary>
    public event Action? PacketStreamDisconnected;

    /// <summary>
    /// Raised when a new log stream becomes available (on Connect).
    /// </summary>
    public event Action<StreamConnectedEventArgs<MqttNetLogMessagePublishedEventArgs>>? LogStreamConnected;

    /// <summary>
    /// Raised when the log stream ends (on Disconnect).
    /// </summary>
    public event Action? LogStreamDisconnected;

    public event EventHandler<MqttClientDisconnectedEventArgs>? Disconnected;

    public bool IsConnected => _mqttClient?.IsConnected == true;

    // These counters are display-only. Plain reads are sufficient because:
    // - Each counter has a single writer thread (no torn reads on 64-bit)
    // - The UI polls periodically, so brief staleness is acceptable
    // - Cache coherence ensures eventual visibility across cores
    public long ReceivedMessagesCount => _receivedMessagesCount;

    public long NotifiedMessagesCount => _notifiedMessagesCount;

    public long BufferedMessagesCount => Math.Max(0, _enqueuedMessagesCount - _notifiedMessagesCount - _droppedMessagesCount);

    public long DroppedMessagesCount => _droppedMessagesCount;

    public bool IsDroppingMessagesOnOverload => !_waitForMessageChannel;

    /// <summary>
    /// Maximum items kept per UI-bound list. When exceeded the oldest items
    /// are removed so the list size matches this limit exactly.
    /// </summary>
    public int MaxUiItems { get; private set; } = MessageProcessingOptionsViewModel.DefaultMaxUiItems;

    public bool IsSysTopicIsolationEnabled { get; set; }

    public async Task<MqttClientConnectResult> Connect(ConnectionItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (_mqttClient != null)
        {
            DetachClientHandlers();

            StopReactiveStreams();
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

        var resolvedPassword = EnvironmentVariableResolver.Resolve(item.SessionOptions.Password);

        var clientOptionsBuilder = new MqttClientOptionsBuilder().WithTimeout(TimeSpan.FromSeconds(item.ServerOptions.CommunicationTimeout))
            .WithProtocolVersion(item.ServerOptions.SelectedProtocolVersion.Value)
            .WithClientId(item.SessionOptions.ClientId)
            .WithCleanSession(item.SessionOptions.CleanSession)
            .WithCredentials(item.SessionOptions.UserName, resolvedPassword)
            .WithRequestProblemInformation(item.SessionOptions.RequestProblemInformation)
            .WithRequestResponseInformation(item.SessionOptions.RequestResponseInformation)
            .WithKeepAlivePeriod(TimeSpan.FromSeconds(item.SessionOptions.KeepAliveInterval))
            .WithReceiveMaximum(item.ServerOptions.ReceiveMaximum)
            .WithoutPacketFragmentation(); // We do not need this optimization is this type of client. It will also increase compatibility.

        if (item.SessionOptions.SessionExpiryInterval > 0)
        {
            clientOptionsBuilder.WithSessionExpiryInterval((uint)item.SessionOptions.SessionExpiryInterval);
        }

        if (!string.IsNullOrEmpty(item.SessionOptions.AuthenticationMethod))
        {
            var resolvedAuthenticationData = EnvironmentVariableResolver.Resolve(item.SessionOptions.AuthenticationData);
            clientOptionsBuilder.WithEnhancedAuthentication(item.SessionOptions.AuthenticationMethod, Convert.FromBase64String(resolvedAuthenticationData));
        }

        if (item.ServerOptions.SelectedTransport.Value == Transport.Tcp)
        {
            clientOptionsBuilder.WithTcpServer(item.ServerOptions.Host, item.ServerOptions.Port);
            clientOptionsBuilder.WithTcpServer(o => o.BufferSize = TcpBufferSize);
        }
        else
        {
            clientOptionsBuilder.WithWebSocketServer(o =>
            {
                o.WithUri(item.ServerOptions.Host);
            });
        }

        SetupTls(item, clientOptionsBuilder);
        SetupUserProperties(item, clientOptionsBuilder);

        _mqttClient.ApplicationMessageReceivedAsync += OnApplicationMessageReceived;

        // Always register the packet inspector BEFORE connecting.
        // 
        // IMPORTANT: MQTTnet's InspectPacketAsync event is not safe to subscribe/unsubscribe
        // while the client is connected and processing packets. Doing so causes disconnections
        // due to race conditions in the event invocation during the receive loop.
        // 
        // ROOT CAUSE (MQTTnet source code references):
        // 
        // 1. AsyncEvent<T>.AddHandler() in MQTTnet/Internal/AsyncEvent.cs:
        //    - Creates a NEW list copy: _handlersForInvoke = new List<>(_handlers)
        //    - This invalidates any existing iteration over _handlersForInvoke
        // 
        // 2. MqttPacketInspector.InspectPacket() in MQTTnet/Diagnostics/PacketInspection/MqttPacketInspector.cs:
        //    - Calls: await _asyncEvent.InvokeAsync(eventArgs).ConfigureAwait(false)
        //    - This is called on the receive loop thread for EVERY packet (including keep-alive)
        // 
        // 3. AsyncEvent<T>.InvokeAsync() in MQTTnet/Internal/AsyncEvent.cs:
        //    - Gets reference: var handlers = _handlersForInvoke
        //    - Iterates: foreach (var handler in handlers)
        //    - If AddHandler() replaces _handlersForInvoke mid-iteration, behavior is undefined
        // 
        // 4. The race window:
        //    - Receive loop calls InvokeAsync(), gets _handlersForInvoke reference
        //    - User calls AddHandler() on another thread, replaces _handlersForInvoke
        //    - Iteration may fail or handler list becomes inconsistent
        //    - Socket operations fail, keep-alive times out, connection drops
        // 
        // WORKAROUND: Register handler BEFORE ConnectAsync() when no packets are being processed.
        // The handler checks _isInspectingPackets flag internally to decide whether to process.
        // This has minimal overhead (just a boolean check) when inspection is disabled.
        _mqttClient.InspectPacketAsync += OnInspectPacket;

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(item.ServerOptions.CommunicationTimeout));
        MqttClientConnectResult result;
        try
        {
            result = await _mqttClient.ConnectAsync(clientOptionsBuilder.Build(), timeout.Token);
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

        // Start channels and reactive streams only after a successful connection.
        // This ensures that consumer tasks, subjects, and subscriber pipelines are
        // never left running when no MQTT session exists.
        StartChannelProcessing(item.MessageProcessingOptions);
        StartReactiveStreams();

        // MQTTnet always uses its own keep alive period, even when the server sends a longer one.
        var keepAliveSeconds = item.SessionOptions.KeepAliveInterval;
        if (result.ServerKeepAlive > 0 && (keepAliveSeconds == 0 || result.ServerKeepAlive < keepAliveSeconds))
        {
            keepAliveSeconds = result.ServerKeepAlive;
        }

        if (keepAliveSeconds > 0)
        {
            _keepAliveTask = KeepConnectionAliveAsync(_mqttClient, TimeSpan.FromSeconds(keepAliveSeconds), _channelCancellationTokenSource!.Token);
        }

        return result;
    }

    public async Task Disconnect()
    {
        ThrowIfNotConnected();

        ReleaseBlockedMessageHandler();

        try
        {
            await _mqttClient!.DisconnectAsync().ConfigureAwait(false);
        }
        finally
        {
            StopReactiveStreams();
            await StopChannelProcessingAsync().ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Called by the container when the app closes. Says goodbye to the broker, which would
    /// otherwise see a lost connection and publish the last will. The pages are not notified
    /// because they are going away as well.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        if (_mqttClient == null)
        {
            return;
        }

        DetachClientHandlers();

        ReleaseBlockedMessageHandler();

        try
        {
            if (_mqttClient.IsConnected)
            {
                using var timeout = new CancellationTokenSource(ShutdownTimeout);
                await _mqttClient.DisconnectAsync(new MqttClientDisconnectOptions(), timeout.Token).ConfigureAwait(false);
            }
        }
        catch (Exception exception)
        {
            _logger.LogDisconnectOnShutdownFailed(exception);
        }

        await StopChannelProcessingAsync().ConfigureAwait(false);
        _mqttClient.Dispose();
        _mqttClient = null;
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

        byte[] payload = item.PayloadFormat switch
        {
            BufferFormat.Plain => Encoding.UTF8.GetBytes(item.Payload),
            BufferFormat.Base64 => Convert.FromBase64String(item.Payload),
            BufferFormat.Path => await File.ReadAllBytesAsync(item.Payload),
            _ => throw new NotSupportedException("Unsupported buffer format.")
        };

        var applicationMessageBuilder = new MqttApplicationMessageBuilder().WithTopic(item.Topic)
            .WithQualityOfServiceLevel(item.QualityOfServiceLevel.Value)
            .WithRetainFlag(item.Retain)
            .WithMessageExpiryInterval(item.MessageExpiryInterval)
            .WithContentType(item.ContentType)
            .WithPayloadFormatIndicator(item.PayloadFormatIndicator.Value)
            .WithPayload(payload)
            .WithResponseTopic(item.ResponseTopic);

        if (item.SubscriptionIdentifier > 0)
        {
            applicationMessageBuilder.WithSubscriptionIdentifier(item.SubscriptionIdentifier);
        }

        if (item.TopicAlias > 0)
        {
            applicationMessageBuilder.WithTopicAlias(item.TopicAlias);
        }

        foreach (var userProperty in item.UserProperties.Items)
        {
            if (!string.IsNullOrEmpty(userProperty.Name))
            {
                applicationMessageBuilder.WithUserProperty(userProperty.Name, Encoding.UTF8.GetBytes(userProperty.Value));
            }
        }

        var applicationMessage = applicationMessageBuilder.Build();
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

        var topicFilter = new MqttTopicFilterBuilder().WithTopic(subscriptionItem.Topic)
            .WithQualityOfServiceLevel(subscriptionItem.QualityOfServiceLevel.Value)
            .WithNoLocal(subscriptionItem.NoLocal)
            .WithRetainHandling(subscriptionItem.RetainHandling.Value)
            .WithRetainAsPublished(subscriptionItem.RetainAsPublished)
            .Build();

        var subscribeOptionsBuilder = new MqttClientSubscribeOptionsBuilder().WithTopicFilter(topicFilter);

        foreach (var userProperty in subscriptionItem.UserProperties.Items)
        {
            if (!string.IsNullOrEmpty(userProperty.Name))
            {
                subscribeOptionsBuilder.WithUserProperty(userProperty.Name, Encoding.UTF8.GetBytes(userProperty.Value));
            }
        }

        var subscribeOptions = subscribeOptionsBuilder.Build();

        return await _mqttClient!.SubscribeAsync(subscribeOptions).ConfigureAwait(false);
    }

    public async Task<MqttClientSubscribeResult> Subscribe(
        string topicFilter,
        MqttQualityOfServiceLevel qualityOfServiceLevel = MqttQualityOfServiceLevel.AtMostOnce,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topicFilter);

        ThrowIfNotConnected();

        var filter = new MqttTopicFilterBuilder()
            .WithTopic(topicFilter)
            .WithQualityOfServiceLevel(qualityOfServiceLevel)
            .Build();

        var subscribeOptions = new MqttClientSubscribeOptionsBuilder()
            .WithTopicFilter(filter)
            .Build();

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

    /// <summary>
    /// Starts inspecting MQTT packets. The handler is always registered at connect time,
    /// this just enables actual processing.
    /// </summary>
    public void StartInspectingPackets()
    {
        ThrowIfNotConnected();
        _isInspectingPackets = true;
    }

    /// <summary>
    /// Stops inspecting MQTT packets. The handler remains registered,
    /// this just disables processing.
    /// </summary>
    public void StopInspectingPackets()
    {
        _isInspectingPackets = false;
    }

    async Task OnApplicationMessageReceived(MqttApplicationMessageReceivedEventArgs eventArgs)
    {
        // Single writer thread - plain increment is safe
        _receivedMessagesCount++;

        // In backpressure (Wait) mode, disable auto-acknowledge so PUBACK/PUBREC is sent
        // only after the consumer drains the message, applying MQTT flow control.
        // In drop mode, keep auto-acknowledge enabled so messages dropped by the channel
        // are never left unacknowledged at the broker.
        eventArgs.AutoAcknowledge = !_waitForMessageChannel;
        var channel = _receivedMessagesChannel;
        if (channel == null)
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
            else
            {
                if (channel.Writer.TryWrite(eventArgs))
                {
                    _enqueuedMessagesCount++;
                }

                // Yield here to allow the MQTT client's internal processing thread to continue
                // and avoid potential congestion when processing messages faster than they can be consumed.
                // await Task.Yield();
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ChannelClosedException)
        {
            // This can happen when the channel is completed while we are trying to write to it.
            _logger.LogReceivedMessageWriteFailed(e);
        }
    }

    /// <summary>
    /// Sends pings while the broker keeps sending packets, even when it does not answer them.
    /// MQTTnet closes the connection when one of its own pings is not answered within half of the
    /// keep alive period, but a busy broker can be that late while messages still arrive.
    /// When nothing arrives anymore this method stops sending, so that the MQTTnet keep alive
    /// takes over and detects the dead connection.
    /// </summary>
    async Task KeepConnectionAliveAsync(IMqttClient client, TimeSpan keepAlive, CancellationToken cancellationToken)
    {
        var interval = keepAlive / 4;
        var receivedAtLastPing = -1L;

        try
        {
            using var timer = new PeriodicTimer(interval);
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false) && client.IsConnected)
            {
                var received = Volatile.Read(ref _receivedPacketsCount);
                if (received == receivedAtLastPing)
                {
                    continue;
                }

                receivedAtLastPing = received;

                // Waits for at most one interval, so a late answer does not delay the next ping.
                await SendPingAsync(client, interval, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Expected on disconnect.
        }
        catch (Exception exception)
        {
            // An error here must not block the next connect or disconnect. The MQTTnet keep alive takes over.
            _logger.LogPingFailed(exception);
        }
    }

    async Task SendPingAsync(IMqttClient client, TimeSpan answerTimeout, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(answerTimeout);

        try
        {
            await client.PingAsync(timeout.Token).ConfigureAwait(false);
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested || !client.IsConnected)
        {
            // Expected when the connection ends.
        }
        catch (Exception exception) when (exception is OperationCanceledException or MqttCommunicationTimedOutException)
        {
            _logger.LogPingNotAnswered();
        }
        catch (Exception exception)
        {
            _logger.LogPingFailed(exception);
        }
    }

    Task OnInspectPacket(InspectMqttPacketEventArgs eventArgs)
    {
        if (eventArgs.Direction == MqttPacketFlowDirection.Inbound)
        {
            // Only the receive loop writes this counter.
            Volatile.Write(ref _receivedPacketsCount, _receivedPacketsCount + 1);
        }

        // IMPORTANT: This method is called on the MQTT client's internal packet processing thread.
        // Return immediately if inspection is not enabled.
        if (!_isInspectingPackets)
        {
            return Task.CompletedTask;
        }

        var channel = _packetInspectionChannel;
        if (channel == null)
        {
            return Task.CompletedTask;
        }

        // IMPORTANT: Never await/block here! This method is called on the MQTT client's
        // internal packet processing thread. Blocking here will prevent keep-alive packets
        // from being processed, causing connection timeouts and disconnections.
        // Always use TryWrite for packet inspection to avoid blocking.
        // Even when the channel is full, we want to return immediately and drop the packet inspection data
        if(!channel.Writer.TryWrite(eventArgs))
        {
            // This can happen when the channel is completed while we are trying to write to it.
            _logger.LogPacketInspectionWriteFailed();
        }
        return Task.CompletedTask;
    }

    static void SetupTls(ConnectionItemViewModel source, MqttClientOptionsBuilder target)
    {
        if (source.ServerOptions.SelectedTlsVersion.Value != SslProtocols.None)
        {
            target.WithTlsOptions(o =>
            {
                o.UseTls();
                o.WithSslProtocols(source.ServerOptions.SelectedTlsVersion.Value);
                o.WithIgnoreCertificateChainErrors(source.ServerOptions.IgnoreCertificateErrors);
                o.WithIgnoreCertificateRevocationErrors(source.ServerOptions.IgnoreCertificateErrors);


                if (source.ServerOptions.IgnoreCertificateErrors)
                {
                    o.WithCertificateValidationHandler(_ => true);
                    o.WithAllowUntrustedCertificates();
                    o.WithIgnoreCertificateChainErrors();
                    o.WithIgnoreCertificateRevocationErrors();
                }

                if (!string.IsNullOrEmpty(source.SessionOptions.CertificatePath))
                {
                    X509Certificate2Collection certificates = new();
                    var resolvedCertificatePassword = EnvironmentVariableResolver.Resolve(source.SessionOptions.CertificatePassword);

                    if (string.IsNullOrEmpty(resolvedCertificatePassword))
                    {
                        certificates.Add(X509CertificateLoader.LoadCertificateFromFile(source.SessionOptions.CertificatePath));
                    }
                    else
                    {
                        certificates.Add(X509CertificateLoader.LoadPkcs12FromFile(source.SessionOptions.CertificatePath, resolvedCertificatePassword));
                    }

                    o.WithClientCertificates(certificates);
                    o.WithApplicationProtocols([new SslApplicationProtocol("mqtt")]);
                }
            });
        }
    }

    static void SetupUserProperties(ConnectionItemViewModel source, MqttClientOptionsBuilder target)
    {
        foreach (var userProperty in source.SessionOptions.UserProperties.Items)
        {
            if (string.IsNullOrEmpty(userProperty.Name))
            {
                // This is an empty entry from the UI.
                continue;
            }

            target.WithUserProperty(userProperty.Name, Encoding.UTF8.GetBytes(userProperty.Value));
        }
    }
    async Task ConsumeReceivedMessagesAsync(ChannelReader<MqttApplicationMessageReceivedEventArgs> reader, CancellationToken cancellationToken)
    {
        try
        {
            while (await reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
            {
                while (reader.TryRead(out var eventArgs))
                {
                    _notifiedMessagesCount++;

                    // Push into the hot observable stream for all reactive subscribers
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
                            // Connection was lost or client disposed while acknowledging; avoid faulting
                            // the consumer task so subsequent reconnects are never blocked.
                            _logger.LogMessageAcknowledgeFailed(eventArgs.PacketIdentifier, ex);
                        }
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Expected on shutdown after the channel cancellation token is canceled.
            _logger.LogReceivedMessagesProcessingCanceled();
        }
    }

    async Task ConsumePacketInspectionsAsync(ChannelReader<InspectMqttPacketEventArgs> reader, CancellationToken cancellationToken)
    {
        try
        {
            while (await reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
            {
                while (reader.TryRead(out var eventArgs))
                {
                    // Push into the hot observable stream for all reactive subscribers
                    _packetSubject?.OnNext(eventArgs);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Expected on shutdown after the channel cancellation token is canceled.
            _logger.LogPacketInspectionProcessingCanceled();
        }
    }

    void StartChannelProcessing(MessageProcessingOptionsViewModel options)
    {
        _channelCancellationTokenSource?.Dispose();
        _channelCancellationTokenSource = new CancellationTokenSource();

        MaxUiItems = Math.Clamp(
            options.MaxUiItems,
            MessageProcessingOptionsViewModel.MinMaxUiItems,
            MessageProcessingOptionsViewModel.MaxMaxUiItems);

        // Reset counters for new session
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

        // Packet inspection always drops oldest on overload so keep-alive processing is never blocked.
        var boundedInspectionOptions = new BoundedChannelOptions(ChannelCapacity)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false // Multiple thread pool threads may write
        };

        _receivedMessagesChannel = Channel.CreateBounded<MqttApplicationMessageReceivedEventArgs>(boundedMessageOptions, OnMessageDropped);
        _packetInspectionChannel = Channel.CreateBounded<InspectMqttPacketEventArgs>(boundedInspectionOptions, OnPacketInspectionDropped);

        var cancellationToken = _channelCancellationTokenSource.Token;

        _receivedMessagesTask = Task.Factory.StartNew(() => ConsumeReceivedMessagesAsync(_receivedMessagesChannel.Reader, cancellationToken),
            cancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).Unwrap();

        _packetInspectionTask = Task.Factory.StartNew(() => ConsumePacketInspectionsAsync(_packetInspectionChannel.Reader, cancellationToken),
            cancellationToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default).Unwrap();
    }

    /// <summary>
    /// Must be called before a disconnect. The disconnect waits for the message handler, which can
    /// itself wait for free space in the channel when messages are not dropped on overload. Nothing
    /// frees that space once the consumer has failed. Completing the channel releases the handler.
    /// The consumer must keep running until then: canceling it first can cost the clean goodbye.
    /// </summary>
    void ReleaseBlockedMessageHandler()
    {
        _receivedMessagesChannel?.Writer.TryComplete();
    }

    async Task StopChannelProcessingAsync()
    {
        var cancellationTokenSource = _channelCancellationTokenSource;
        if (cancellationTokenSource == null)
        {
            return;
        }

        try
        {
            await cancellationTokenSource.CancelAsync().ConfigureAwait(false);
            _receivedMessagesChannel?.Writer.TryComplete();
            _packetInspectionChannel?.Writer.TryComplete();
            var receivedMessagesTask = _receivedMessagesTask;
            var packetInspectionTask = _packetInspectionTask;
            var keepAliveTask = _keepAliveTask;
            var tasks = new List<Task>(3);
            if (receivedMessagesTask is not null)
            {
                tasks.Add(receivedMessagesTask);
            }

            if (packetInspectionTask is not null)
            {
                tasks.Add(packetInspectionTask);
            }

            if (keepAliveTask is not null)
            {
                tasks.Add(keepAliveTask);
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
        Dispatcher.UIThread.Post((state) =>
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
        // Push into the hot observable stream for all reactive subscribers
        _logSubject?.OnNext(e);
    }

    /// <summary>
    /// Creates new reactive subjects and multicasted observable streams for the current session.
    /// Notifies subscribers via session events so they can subscribe to the new streams.
    /// </summary>
    void StartReactiveStreams()
    {
        // Message stream
        _messageSubject = new Subject<MqttApplicationMessageReceivedEventArgs>();
        _messageStream = _messageSubject.Publish().RefCount();

        // Packet inspection stream
        _packetSubject = new Subject<InspectMqttPacketEventArgs>();
        _packetStream = _packetSubject.Publish().RefCount();

        // Log stream
        _logSubject = new Subject<MqttNetLogMessagePublishedEventArgs>();
        _logStream = _logSubject.Publish().RefCount();

        // Notify subscribers that new streams are available
        MessageStreamConnected?.Invoke(new StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs>(
            _messageStream, UiBufferWindowMs, MaxUiItems, CounterUpdateIntervalMs));
        PacketStreamConnected?.Invoke(new StreamConnectedEventArgs<InspectMqttPacketEventArgs>(
            _packetStream, UiBufferWindowMs, MaxUiItems, CounterUpdateIntervalMs));
        LogStreamConnected?.Invoke(new StreamConnectedEventArgs<MqttNetLogMessagePublishedEventArgs>(
            _logStream, UiBufferWindowMs, MaxUiItems, CounterUpdateIntervalMs));
    }

    /// <summary>
    /// Completes and disposes the reactive subjects, ending all observable streams.
    /// Notifies subscribers via session events.
    /// </summary>
    void StopReactiveStreams()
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

        // Notify subscribers that streams have ended
        MessageStreamDisconnected?.Invoke();
        PacketStreamDisconnected?.Invoke();
        LogStreamDisconnected?.Invoke();
    }

    void DetachClientHandlers()
    {
        if (_mqttClient == null)
        {
            return;
        }

        _mqttClient.ApplicationMessageReceivedAsync -= OnApplicationMessageReceived;
        _mqttClient.InspectPacketAsync -= OnInspectPacket;
        _mqttClient.DisconnectedAsync -= OnDisconnected;
    }

    void ThrowIfNotConnected()
    {
        if (_mqttClient == null || !_mqttClient.IsConnected)
        {
            throw new InvalidOperationException("The MQTT client is not connected.");
        }
    }
}

internal static partial class MqttClientServiceExtensions
{
    [LoggerMessage(EventId = 0, Level = LogLevel.Error, Message = "Error in packet inspector.")]
    public static partial void LogPackageInspectorError(this ILogger<MqttClientService> logger, Exception? exception);

    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Message {PacketIdentifier} was dropped in the received messages channel. This can happen when the channel is full and messages are being produced faster than they are being consumed.")]
    public static partial void LogReceivedMessageDropped(this ILogger<MqttClientService> logger, ushort packetIdentifier);

    [LoggerMessage(EventId = 2, Level = LogLevel.Error, Message = "Error in application message received event handler.")]
    public static partial void LogApplicationMessageReceivedError(this ILogger<MqttClientService> logger, Exception exception);

    [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "Packet inspection was dropped in the channel. This can happen when the channel is full and packets are being produced faster than they are being consumed.")]
    public static partial void LogPacketInspectionDropped(this ILogger<MqttClientService> logger);

    [LoggerMessage(EventId = 4, Level = LogLevel.Warning, Message = "Failed to write received message to channel because the operation was canceled.")]
    public static partial void LogReceivedMessageWriteFailed(this ILogger<MqttClientService> logger, Exception exception);

    [LoggerMessage(EventId = 5, Level = LogLevel.Warning, Message = "Failed to write packet inspection event to channel because the channel is full or completed.")]
    public static partial void LogPacketInspectionWriteFailed(this ILogger<MqttClientService> logger);

    [LoggerMessage(EventId = 6, Level = LogLevel.Debug, Message = "Packet inspection channel processing was canceled.")]
    public static partial void LogPacketInspectionProcessingCanceled(this ILogger<MqttClientService> logger);

    [LoggerMessage(EventId = 7, Level = LogLevel.Debug, Message = "Received messages channel processing was canceled.")]
    public static partial void LogReceivedMessagesProcessingCanceled(this ILogger<MqttClientService> logger);

    [LoggerMessage(EventId = 8, Level = LogLevel.Warning, Message = "Failed to acknowledge message {PacketIdentifier} because the connection was lost or closed.")]
    public static partial void LogMessageAcknowledgeFailed(this ILogger<MqttClientService> logger, ushort packetIdentifier, Exception exception);

    [LoggerMessage(EventId = 9, Level = LogLevel.Warning, Message = "Channel processing task faulted during shutdown.")]
    public static partial void LogChannelProcessingShutdownError(this ILogger<MqttClientService> logger, Exception exception);

    [LoggerMessage(EventId = 10, Level = LogLevel.Debug, Message = "The broker did not answer a ping in time.")]
    public static partial void LogPingNotAnswered(this ILogger<MqttClientService> logger);

    [LoggerMessage(EventId = 11, Level = LogLevel.Error, Message = "Sending a ping failed.")]
    public static partial void LogPingFailed(this ILogger<MqttClientService> logger, Exception exception);

    [LoggerMessage(EventId = 12, Level = LogLevel.Warning, Message = "Disconnecting while closing the app failed.")]
    public static partial void LogDisconnectOnShutdownFailed(this ILogger<MqttClientService> logger, Exception exception);
}

