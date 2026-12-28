using System.Collections.Concurrent;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Threading.Channels;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using mqttMultimeter.Common;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Services.Mqtt.Auth;
using mqttMultimeter.Services.Scripting;
using mqttMultimeter.Services.Secrets;
using MQTTnet;
using MQTTnet.Diagnostics.Logger;
using MQTTnet.Diagnostics.PacketInspection;
using MQTTnet.Exceptions;
using MQTTnet.Formatter;
using MQTTnet.Protocol;

namespace mqttMultimeter.Services.Mqtt;

public class MqttClientService : IMqttClientService
{
    const int ChannelCapacity = 50_000;
    const int MaxPreConnectHandshakePackets = 64;
    const int UiBufferWindowMs = 200;
    const int CounterUpdateIntervalMs = 200;

    readonly ILogger<MqttClientService> _logger;
    readonly IScriptHookService? _scriptHookService;
    readonly IOAuth2TokenService _oauth2TokenService;
    readonly MqttNetEventLogger _mqttNetEventLogger = new();
    readonly ConcurrentQueue<InspectMqttPacketEventArgs> _preConnectPackets = new();

    Channel<MqttApplicationMessageReceivedEventArgs>? _receivedMessagesChannel;
    Channel<InspectMqttPacketEventArgs>? _packetInspectionChannel;
    CancellationTokenSource? _channelCancellationTokenSource;
    Task? _receivedMessagesTask;
    Task? _packetInspectionTask;
    Task? _keepAliveTask;
    Task? _oauthReAuthTask;
    bool _waitForMessageChannel;
    volatile bool _isInspectingPackets;

    Subject<MqttApplicationMessageReceivedEventArgs>? _messageSubject;
    Subject<InspectMqttPacketEventArgs>? _packetSubject;
    Subject<MqttNetLogMessagePublishedEventArgs>? _logSubject;
    IObservable<MqttApplicationMessageReceivedEventArgs>? _messageStream;
    IObservable<InspectMqttPacketEventArgs>? _packetStream;
    IObservable<MqttNetLogMessagePublishedEventArgs>? _logStream;

    IMqttClient? _mqttClient;
    MqttClientBuildContext? _activeBuildContext;
    long _receivedPacketsCount;
    long _receivedMessagesCount;
    long _enqueuedMessagesCount;
    long _notifiedMessagesCount;
    long _droppedMessagesCount;

    public MqttClientService(
        ILogger<MqttClientService> logger,
        IScriptHookService? scriptHookService = null,
        IOAuth2TokenService? oauth2TokenService = null)
    {
        _logger = logger;
        _scriptHookService = scriptHookService;
        _oauth2TokenService = oauth2TokenService ?? new OAuth2TokenService();
        _mqttNetEventLogger.LogMessagePublished += OnLogMessagePublished;
    }

    public event Action<StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs>>? MessageStreamConnected;

    public event Action? MessageStreamDisconnected;

    public event Action<MqttApplicationMessage>? MessagePublished;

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
                _activeBuildContext?.Dispose();
                _activeBuildContext = null;
            }
        }

        while (_preConnectPackets.TryDequeue(out _))
        {
        }

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Max(1, item.ServerOptions.CommunicationTimeout)));

        OAuth2TokenSnapshot? acquiredToken = null;
        if (item.AuthenticationOptions.OAuth2.IsEnabled)
        {
            var resolvedPassword = EnvironmentVariableResolver.Resolve(item.AuthenticationOptions.Password);
            var tokenRequest = item.AuthenticationOptions.OAuth2.ToRequest(
                item.AuthenticationOptions.UserName,
                resolvedPassword,
                static v => EnvironmentVariableResolver.Resolve(v));

            acquiredToken = await _oauth2TokenService
                .GetOrAcquireTokenAsync(item.Id, tokenRequest, forceRefresh: false, timeout.Token)
                .ConfigureAwait(false);

            await UpdateOAuthUiStateAsync(item, acquiredToken, error: null).ConfigureAwait(false);
        }
        else
        {
            // If the user provided a raw JWT in password or authentication data, inspect claims read-only.
            var inspectedJwt = TryInspectManualJwt(item.AuthenticationOptions);
            await UiThreadInvoker(() => item.Response.ApplyJwtInspection(inspectedJwt)).ConfigureAwait(false);
        }

        _mqttClient = new MqttClientFactory(_mqttNetEventLogger).CreateMqttClient();
        _mqttClient.DisconnectedAsync += OnDisconnected;

        var buildContext = MqttClientOptionsFactory.BuildContext(item, acquiredToken);
        _activeBuildContext = buildContext;

        _mqttClient.ApplicationMessageReceivedAsync += OnApplicationMessageReceived;

        // Always register InspectPacketAsync BEFORE connecting because MQTTnet's AsyncEvent
        // is not thread-safe to subscribe/unsubscribe while packets are arriving, and this lets us
        // capture CONNECT / AUTH / CONNACK handshake packets for the Packet Inspector.
        _mqttClient.InspectPacketAsync += OnInspectPacket;

        MqttClientConnectResult result;
        try
        {
            result = await _mqttClient.ConnectAsync(buildContext.Options, timeout.Token);

            // Verify server-side mutual authentication (e.g. SCRAM server-final signature in CONNACK, Kerberos mutual auth).
            buildContext.AuthSession?.VerifyConnectResult(result);
        }
        catch (OperationCanceledException ex)
        {
            DetachClientHandlers();
            await SafeDisconnectOnFailedConnectAsync().ConfigureAwait(false);

            if (timeout.IsCancellationRequested)
            {
                throw new MqttCommunicationTimedOutException(ex);
            }

            throw;
        }
        catch
        {
            DetachClientHandlers();
            await SafeDisconnectOnFailedConnectAsync().ConfigureAwait(false);
            throw;
        }

        PrepareChannelProcessing(item.MessageProcessingOptions);
        await StartReactiveStreamsAsync(
            BuildBrokerKey(item.ServerOptions),
            result.IsSessionPresent,
            item.SessionOptions.ClientId).ConfigureAwait(false);
        StartChannelConsumers();

        // Replay handshake packets (CONNECT / AUTH / CONNACK) captured during ConnectAsync so they appear in Packet Inspector.
        FlushPreConnectPackets();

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

        StartProactiveOAuthReAuthIfConfigured(item, buildContext, acquiredToken);

        return result;
    }

    public async Task ReAuthenticateAsync(ConnectionItemViewModel item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        ThrowIfNotConnected();

        if (item.ServerOptions.SelectedProtocolVersion.Value != MqttProtocolVersion.V500)
        {
            throw new InvalidOperationException("MQTT 5.0 re-authentication requires protocol version 5.0.0.");
        }

        if (item.AuthenticationOptions.OAuth2.IsEnabled)
        {
            var resolvedPassword = EnvironmentVariableResolver.Resolve(item.AuthenticationOptions.Password);
            var tokenRequest = item.AuthenticationOptions.OAuth2.ToRequest(
                item.AuthenticationOptions.UserName,
                resolvedPassword,
                static v => EnvironmentVariableResolver.Resolve(v));

            var freshToken = await _oauth2TokenService
                .GetOrAcquireTokenAsync(item.Id, tokenRequest, forceRefresh: true, cancellationToken)
                .ConfigureAwait(false);

            var authData = MqttClientOptionsFactory.BuildReAuthenticationData(item, freshToken);
            await _mqttClient!.SendEnhancedAuthenticationExchangeDataAsync(
                new MqttEnhancedAuthenticationExchangeData
                {
                    ReasonCode = MqttAuthenticateReasonCode.ReAuthenticate,
                    AuthenticationData = authData
                },
                cancellationToken).ConfigureAwait(false);

            await UpdateOAuthUiStateAsync(item, freshToken, error: null).ConfigureAwait(false);
            return;
        }

        if (_activeBuildContext?.AuthSession is { } activeSession)
        {
            var reAuthData = activeSession.CreateInitialData() ?? [];
            await _mqttClient!.SendEnhancedAuthenticationExchangeDataAsync(
                new MqttEnhancedAuthenticationExchangeData
                {
                    ReasonCode = MqttAuthenticateReasonCode.ReAuthenticate,
                    AuthenticationData = reAuthData
                },
                cancellationToken).ConfigureAwait(false);
            return;
        }

        var customData = EnvironmentVariableResolver.Resolve(item.AuthenticationOptions.AuthenticationData);
        var customBytes = string.IsNullOrWhiteSpace(customData) ? [] : Convert.FromBase64String(customData.Trim());
        await _mqttClient!.SendEnhancedAuthenticationExchangeDataAsync(
            new MqttEnhancedAuthenticationExchangeData
            {
                ReasonCode = MqttAuthenticateReasonCode.ReAuthenticate,
                AuthenticationData = customBytes
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task Disconnect()
    {
        ThrowIfNotConnected();

        await RaiseDisconnectingAsync().ConfigureAwait(false);
        await _mqttClient!.DisconnectAsync().ConfigureAwait(false);
        await StopReactiveStreamsAsync().ConfigureAwait(false);
        await StopChannelProcessingAsync().ConfigureAwait(false);

        _activeBuildContext?.Dispose();
        _activeBuildContext = null;
    }

    public async Task<MqttClientPublishResult> Publish(MqttApplicationMessage message, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(message);

        ThrowIfNotConnected();

        var result = await _mqttClient!.PublishAsync(message, cancellationToken).ConfigureAwait(false);
        NotifyMessagePublished(message);
        return result;
    }

    public async Task<MqttClientPublishResult> Publish(PublishItemViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);

        ThrowIfNotConnected();

        var applicationMessage = await MqttMessageMapper.BuildPublishMessageAsync(item).ConfigureAwait(false);
        if (_scriptHookService is not null)
        {
            applicationMessage = _scriptHookService.ApplyPublishPreProcessors(applicationMessage);
        }

        var result = await _mqttClient!.PublishAsync(applicationMessage).ConfigureAwait(false);
        NotifyMessagePublished(applicationMessage);
        return result;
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
        // Allow arming packet recording BEFORE connecting so CONNECT / AUTH / CONNACK handshake packets are captured.
        _isInspectingPackets = true;
    }

    public void StopInspectingPackets()
    {
        _isInspectingPackets = false;
    }

    void StartProactiveOAuthReAuthIfConfigured(
        ConnectionItemViewModel item,
        MqttClientBuildContext buildContext,
        OAuth2TokenSnapshot? initialToken)
    {
        var oauth = item.AuthenticationOptions.OAuth2;
        if (initialToken is null ||
            !oauth.IsTokenEndpointVisible ||
            !oauth.ProactiveReAuthenticate ||
            item.ServerOptions.SelectedProtocolVersion.Value != MqttProtocolVersion.V500 ||
            !EnhancedAuthenticationModeInfo.SupportsProactiveReAuthentication(buildContext.EffectiveAuthMode))
        {
            return;
        }

        var client = _mqttClient!;
        var token = _channelCancellationTokenSource!.Token;
        var leadTime = TimeSpan.FromSeconds(Math.Clamp(oauth.RefreshLeadSeconds, 5, 3600));

        _oauthReAuthTask = OAuth2ProactiveReAuthMonitor.RunAsync(
            isConnected: () => client.IsConnected,
            sendReAuthAsync: (data, ct) => client.SendEnhancedAuthenticationExchangeDataAsync(data, ct),
            acquireFreshTokenAsync: ct =>
            {
                var resolvedPassword = EnvironmentVariableResolver.Resolve(item.AuthenticationOptions.Password);
                var req = oauth.ToRequest(item.AuthenticationOptions.UserName, resolvedPassword, static v => EnvironmentVariableResolver.Resolve(v));
                return _oauth2TokenService.GetOrAcquireTokenAsync(item.Id, req, forceRefresh: true, ct);
            },
            buildReAuthData: fresh => MqttClientOptionsFactory.BuildReAuthenticationData(item, fresh),
            initialToken: initialToken,
            refreshLeadTime: leadTime,
            onTokenRefreshed: fresh => _ = UpdateOAuthUiStateAsync(item, fresh, error: null),
            onRefreshFailed: ex => _ = UpdateOAuthUiStateAsync(item, token: null, error: $"Proactive re-auth failed: {ex.Message}"),
            logger: _logger,
            cancellationToken: token);
    }

    Task UpdateOAuthUiStateAsync(ConnectionItemViewModel item, OAuth2TokenSnapshot? token, string? error)
    {
        return UiThreadInvoker(() =>
        {
            if (token is not null)
            {
                item.AuthenticationOptions.OAuth2.ActiveToken = token;
                item.Response.ApplyJwtInspection(token.JwtInspection);
            }

            item.AuthenticationOptions.OAuth2.LastError = error;
        });
    }

    static JwtInspectionResult? TryInspectManualJwt(AuthenticationOptionsViewModel auth)
    {
        var resolvedPassword = EnvironmentVariableResolver.Resolve(auth.Password);
        if (JwtTokenInspector.TryInspect(resolvedPassword, out var passwordJwt))
        {
            return passwordJwt;
        }

        var resolvedAuthData = EnvironmentVariableResolver.Resolve(auth.AuthenticationData);
        if (JwtTokenInspector.TryInspect(resolvedAuthData, out var authDataJwt))
        {
            return authDataJwt;
        }

        return null;
    }

    async Task SafeDisconnectOnFailedConnectAsync()
    {
        try
        {
            if (_mqttClient is { IsConnected: true })
            {
                await _mqttClient.DisconnectAsync().ConfigureAwait(false);
            }
        }
        catch
        {
            // Ignore cleanup disconnect errors after a failed handshake.
        }
        finally
        {
            _activeBuildContext?.Dispose();
            _activeBuildContext = null;
        }
    }

    void FlushPreConnectPackets()
    {
        var channel = _packetInspectionChannel;
        if (channel is null)
        {
            return;
        }

        while (_preConnectPackets.TryDequeue(out var packet))
        {
            if (_isInspectingPackets)
            {
                channel.Writer.TryWrite(packet);
            }
        }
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
            // Buffer handshake packets (CONNECT / AUTH / CONNACK) arriving before post-connect channels start.
            if (_preConnectPackets.Count < MaxPreConnectHandshakePackets)
            {
                _preConnectPackets.Enqueue(new InspectMqttPacketEventArgs(
                    eventArgs.Direction,
                    eventArgs.Buffer is not null ? (byte[])eventArgs.Buffer.Clone() : []));
            }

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

            var tasks = new List<Task>(4);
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

            if (_oauthReAuthTask is not null)
            {
                tasks.Add(_oauthReAuthTask);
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
            _oauthReAuthTask = null;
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

    internal void NotifyMessagePublished(MqttApplicationMessage message)
    {
        MessagePublished?.Invoke(message);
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
