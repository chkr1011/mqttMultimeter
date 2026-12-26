using System.Collections.Concurrent;
using System.Text;
using Avalonia;
using Avalonia.Threading;
using mqttMultimeter.Controls;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Services.Mqtt;
using MQTTnet;
using MQTTnet.Protocol;

namespace mqttMultimeter.Services.Scripting;

public sealed class ScriptClientAdapter : IScriptClientAdapter, IDisposable
{
    readonly IMqttClientService _mqttClientService;
    readonly ConnectionPageViewModel _connectionPage;
    readonly PublishPageViewModel _publishPage;
    readonly SubscriptionsPageViewModel _subscriptionsPage;
    readonly ConcurrentDictionary<Guid, PendingMessageWaiter> _waiters = new();

    IDisposable? _messageStreamSubscription;
    string? _activeConnectionName;

    public ScriptClientAdapter(
        IMqttClientService mqttClientService,
        ConnectionPageViewModel connectionPage,
        PublishPageViewModel publishPage,
        SubscriptionsPageViewModel subscriptionsPage)
    {
        _mqttClientService = mqttClientService ?? throw new ArgumentNullException(nameof(mqttClientService));
        _connectionPage = connectionPage ?? throw new ArgumentNullException(nameof(connectionPage));
        _publishPage = publishPage ?? throw new ArgumentNullException(nameof(publishPage));
        _subscriptionsPage = subscriptionsPage ?? throw new ArgumentNullException(nameof(subscriptionsPage));

        _mqttClientService.MessageStreamConnected += OnMessageStreamConnected;
        _mqttClientService.MessageStreamDisconnected += OnMessageStreamDisconnected;
        _mqttClientService.Disconnected += OnClientDisconnected;
    }

    public bool IsConnected => _mqttClientService.IsConnected;

    public string? ActiveConnectionName =>
        _mqttClientService.IsConnected
            ? _activeConnectionName ?? ReadOnUiThread(() => _connectionPage.Items.SelectedItem?.Name)
            : null;

    public string[] GetConnectionNames()
    {
        return ReadOnUiThread(() => _connectionPage.Items.Collection.Select(c => c.Name).ToArray());
    }

    public string[] GetPublishItemNames()
    {
        return ReadOnUiThread(() => _publishPage.Items.Collection.Select(p => p.Name).ToArray());
    }

    public string[] GetSubscriptionItemNames()
    {
        return ReadOnUiThread(() => _subscriptionsPage.Items.Collection.Select(s => s.Name).ToArray());
    }

    public async Task<ScriptConnectResult> ConnectAsync(string? connectionName = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var item = await RunOnUiThreadAsync(() =>
        {
            ConnectionItemViewModel? resolved;
            if (string.IsNullOrWhiteSpace(connectionName))
            {
                resolved = _connectionPage.Items.SelectedItem;
                if (resolved is null)
                {
                    throw new InvalidOperationException("No connection profile was specified and no connection is currently selected.");
                }
            }
            else
            {
                resolved = FindByName(_connectionPage.Items.Collection, connectionName, c => c.Name);
                if (resolved is null)
                {
                    var available = string.Join(", ", _connectionPage.Items.Collection.Select(c => $"'{c.Name}'"));
                    throw new InvalidOperationException(
                        $"Connection profile '{connectionName}' was not found. Available connections: {(string.IsNullOrEmpty(available) ? "(none)" : available)}.");
                }

                _connectionPage.Items.SelectedItem = resolved;
            }

            return Task.FromResult(resolved);
        }).ConfigureAwait(false);

        var response = await _mqttClientService.Connect(item).ConfigureAwait(false);
        _activeConnectionName = item.Name;

        await RunOnUiThreadAsync(() =>
        {
            item.Response.ApplyResponse(response);
            _connectionPage.IsConnected = _mqttClientService.IsConnected;
            _connectionPage.DisconnectedReason.Clear();
            return Task.FromResult(true);
        }).ConfigureAwait(false);

        var isSuccess = response.ResultCode == MqttClientConnectResultCode.Success;
        return new ScriptConnectResult(
            isSuccess,
            item.Name,
            response.ResultCode.ToString(),
            response.ReasonString);
    }

    public async Task DisconnectAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (!_mqttClientService.IsConnected)
        {
            return;
        }

        await _mqttClientService.Disconnect().ConfigureAwait(false);
        _activeConnectionName = null;

        await RunOnUiThreadAsync(() =>
        {
            _connectionPage.IsConnected = false;
            return Task.FromResult(true);
        }).ConfigureAwait(false);
    }

    public async Task<ScriptPublishResult> PublishAsync(ScriptPublishRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Topic);
        cancellationToken.ThrowIfCancellationRequested();

        var scriptMessage = new ScriptMqttMessage
        {
            Topic = request.Topic,
            PayloadBytes = request.PayloadBytes,
            Qos = request.Qos,
            Retain = request.Retain,
            ContentType = request.ContentType,
            ResponseTopic = request.ResponseTopic,
            CorrelationData = request.CorrelationData,
            MessageExpiryInterval = request.MessageExpiryInterval,
            PayloadFormatIndicator = request.PayloadFormatIndicator,
            UserProperties = request.UserProperties is not null
                ? new Dictionary<string, string>(request.UserProperties, StringComparer.Ordinal)
                : new Dictionary<string, string>(StringComparer.Ordinal)
        };

        var message = scriptMessage.ToApplicationMessage(request.MarkAsAutoResponder);
        var result = await _mqttClientService.Publish(message, cancellationToken).ConfigureAwait(false);

        return new ScriptPublishResult(
            result.IsSuccess,
            result.ReasonCode.ToString(),
            result.ReasonString,
            result.PacketIdentifier);
    }

    public async Task<ScriptPublishResult> PublishItemAsync(
        string itemName,
        ScriptPublishOverrides? overrides = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemName);
        cancellationToken.ThrowIfCancellationRequested();

        var item = ReadOnUiThread(() =>
        {
            var resolved = FindByName(_publishPage.Items.Collection, itemName, p => p.Name);
            if (resolved is null)
            {
                var available = string.Join(", ", _publishPage.Items.Collection.Select(p => $"'{p.Name}'"));
                throw new InvalidOperationException(
                    $"Publish item '{itemName}' was not found. Available publish items: {(string.IsNullOrEmpty(available) ? "(none)" : available)}.");
            }

            return resolved;
        });

        MqttClientPublishResult result;
        if (overrides is null)
        {
            result = await _mqttClientService.Publish(item).ConfigureAwait(false);
        }
        else
        {
            var request = await BuildRequestFromPublishItemAsync(item, overrides).ConfigureAwait(false);
            var message = new ScriptMqttMessage
            {
                Topic = request.Topic,
                PayloadBytes = request.PayloadBytes,
                Qos = request.Qos,
                Retain = request.Retain,
                ContentType = request.ContentType,
                ResponseTopic = request.ResponseTopic,
                CorrelationData = request.CorrelationData,
                MessageExpiryInterval = request.MessageExpiryInterval,
                PayloadFormatIndicator = request.PayloadFormatIndicator,
                UserProperties = request.UserProperties is not null
                    ? new Dictionary<string, string>(request.UserProperties, StringComparer.Ordinal)
                    : new Dictionary<string, string>(StringComparer.Ordinal)
            }.ToApplicationMessage();

            result = await _mqttClientService.Publish(message, cancellationToken).ConfigureAwait(false);
        }

        await RunOnUiThreadAsync(() =>
        {
            item.Response.ApplyResponse(result);
            return Task.FromResult(true);
        }).ConfigureAwait(false);

        return new ScriptPublishResult(
            result.IsSuccess,
            result.ReasonCode.ToString(),
            result.ReasonString,
            result.PacketIdentifier);
    }

    public async Task<ScriptSubscribeResult> SubscribeAsync(
        string topicFilter,
        int qos = 0,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topicFilter);
        cancellationToken.ThrowIfCancellationRequested();

        var qosLevel = Enum.IsDefined(typeof(MqttQualityOfServiceLevel), qos)
            ? (MqttQualityOfServiceLevel)qos
            : MqttQualityOfServiceLevel.AtMostOnce;

        var result = await _mqttClientService.Subscribe(topicFilter, qosLevel, cancellationToken).ConfigureAwait(false);
        var firstItem = result.Items.FirstOrDefault();
        var resultCode = firstItem?.ResultCode.ToString() ?? "Unknown";
        var isSuccess = firstItem is not null && (int)firstItem.ResultCode <= (int)MqttClientSubscribeResultCode.GrantedQoS2;

        return new ScriptSubscribeResult(isSuccess, topicFilter, resultCode, result.ReasonString);
    }

    public async Task<ScriptSubscribeResult> SubscribeItemAsync(
        string itemName,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemName);
        cancellationToken.ThrowIfCancellationRequested();

        var item = ReadOnUiThread(() =>
        {
            var resolved = FindByName(_subscriptionsPage.Items.Collection, itemName, s => s.Name);
            if (resolved is null)
            {
                var available = string.Join(", ", _subscriptionsPage.Items.Collection.Select(s => $"'{s.Name}'"));
                throw new InvalidOperationException(
                    $"Subscription item '{itemName}' was not found. Available subscriptions: {(string.IsNullOrEmpty(available) ? "(none)" : available)}.");
            }

            return resolved;
        });

        var result = await _mqttClientService.Subscribe(item).ConfigureAwait(false);

        await RunOnUiThreadAsync(() =>
        {
            item.Response.ApplyResponse(result);
            return Task.FromResult(true);
        }).ConfigureAwait(false);

        var firstItem = result.Items.FirstOrDefault();
        var resultCode = firstItem?.ResultCode.ToString() ?? "Unknown";
        var isSuccess = firstItem is not null && (int)firstItem.ResultCode <= (int)MqttClientSubscribeResultCode.GrantedQoS2;

        return new ScriptSubscribeResult(isSuccess, item.Topic, resultCode, result.ReasonString);
    }

    public Task UnsubscribeAsync(string topicFilter, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(topicFilter);
        cancellationToken.ThrowIfCancellationRequested();

        return _mqttClientService.Unsubscribe(topicFilter, cancellationToken);
    }

    public async Task UnsubscribeItemAsync(string itemName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemName);
        cancellationToken.ThrowIfCancellationRequested();

        var item = ReadOnUiThread(() =>
        {
            var resolved = FindByName(_subscriptionsPage.Items.Collection, itemName, s => s.Name);
            if (resolved is null)
            {
                throw new InvalidOperationException($"Subscription item '{itemName}' was not found.");
            }

            return resolved;
        });

        var result = await _mqttClientService.Unsubscribe(item).ConfigureAwait(false);

        await RunOnUiThreadAsync(() =>
        {
            item.Response.ApplyResponse(result);
            return Task.FromResult(true);
        }).ConfigureAwait(false);
    }

    public async Task<ScriptMqttMessage> WaitForMessageAsync(
        string topicFilter = "#",
        int timeoutMs = 10_000,
        Func<ScriptMqttMessage, bool>? predicate = null,
        CancellationToken cancellationToken = default)
    {
        if (timeoutMs <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(timeoutMs), "Timeout must be greater than zero milliseconds.");
        }

        var normalizedFilter = string.IsNullOrWhiteSpace(topicFilter) ? "#" : topicFilter.Trim();
        var waiterId = Guid.NewGuid();
        var tcs = new TaskCompletionSource<ScriptMqttMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var waiter = new PendingMessageWaiter(normalizedFilter, predicate, tcs);

        _waiters[waiterId] = waiter;
        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(timeoutMs);

            await using var registration = timeoutCts.Token.Register(() =>
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    tcs.TrySetCanceled(cancellationToken);
                }
                else
                {
                    tcs.TrySetException(new TimeoutException(
                        $"Timed out after {timeoutMs} ms waiting for an MQTT message matching '{normalizedFilter}'."));
                }
            });

            return await tcs.Task.ConfigureAwait(false);
        }
        finally
        {
            _waiters.TryRemove(waiterId, out _);
        }
    }

    public void Dispose()
    {
        _mqttClientService.MessageStreamConnected -= OnMessageStreamConnected;
        _mqttClientService.MessageStreamDisconnected -= OnMessageStreamDisconnected;
        _mqttClientService.Disconnected -= OnClientDisconnected;
        _messageStreamSubscription?.Dispose();
        _messageStreamSubscription = null;
    }

    void OnMessageStreamConnected(StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs> args)
    {
        _messageStreamSubscription?.Dispose();
        _messageStreamSubscription = args.Stream.Subscribe(OnMessageReceived);
    }

    void OnMessageStreamDisconnected()
    {
        _messageStreamSubscription?.Dispose();
        _messageStreamSubscription = null;
    }

    void OnClientDisconnected(object? sender, MqttClientDisconnectedEventArgs e)
    {
        _activeConnectionName = null;
    }

    void OnMessageReceived(MqttApplicationMessageReceivedEventArgs eventArgs)
    {
        if (_waiters.IsEmpty)
        {
            return;
        }

        var message = ScriptMqttMessage.FromApplicationMessage(eventArgs.ApplicationMessage);
        foreach (var kvp in _waiters)
        {
            var waiter = kvp.Value;
            if (!ScriptTopicMatcher.IsMatch(message.Topic, waiter.TopicFilter))
            {
                continue;
            }

            if (waiter.Predicate is not null)
            {
                try
                {
                    if (!waiter.Predicate(message))
                    {
                        continue;
                    }
                }
                catch
                {
                    continue;
                }
            }

            waiter.CompletionSource.TrySetResult(message);
        }
    }

    static async Task<ScriptPublishRequest> BuildRequestFromPublishItemAsync(PublishItemViewModel item, ScriptPublishOverrides overrides)
    {
        var snapshot = ReadOnUiThread(() =>
        {
            var props = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var prop in item.UserProperties.Items)
            {
                if (!string.IsNullOrEmpty(prop.Name))
                {
                    props[prop.Name] = prop.Value;
                }
            }

            return (
                Topic: item.Topic ?? string.Empty,
                Payload: item.Payload,
                PayloadFormat: item.PayloadFormat,
                Qos: (int)item.QualityOfServiceLevel.Value,
                Retain: item.Retain,
                ContentType: item.ContentType,
                ResponseTopic: item.ResponseTopic,
                MessageExpiryInterval: item.MessageExpiryInterval,
                PayloadFormatIndicator: (int)item.PayloadFormatIndicator.Value,
                UserProperties: props);
        });

        byte[] payloadBytes;
        if (overrides.PayloadBytes is not null)
        {
            payloadBytes = overrides.PayloadBytes;
        }
        else
        {
            payloadBytes = snapshot.PayloadFormat switch
            {
                BufferFormat.Plain => Encoding.UTF8.GetBytes(snapshot.Payload),
                BufferFormat.Base64 => Convert.FromBase64String(snapshot.Payload),
                BufferFormat.Path => await File.ReadAllBytesAsync(snapshot.Payload).ConfigureAwait(false),
                _ => throw new NotSupportedException("Unsupported buffer format.")
            };
        }

        if (overrides.UserProperties is not null)
        {
            foreach (var kvp in overrides.UserProperties)
            {
                snapshot.UserProperties[kvp.Key] = kvp.Value;
            }
        }

        return new ScriptPublishRequest
        {
            Topic = overrides.Topic ?? snapshot.Topic,
            PayloadBytes = payloadBytes,
            Qos = overrides.Qos ?? snapshot.Qos,
            Retain = overrides.Retain ?? snapshot.Retain,
            ContentType = overrides.ContentType ?? snapshot.ContentType,
            ResponseTopic = overrides.ResponseTopic ?? snapshot.ResponseTopic,
            CorrelationData = overrides.CorrelationData,
            MessageExpiryInterval = snapshot.MessageExpiryInterval,
            PayloadFormatIndicator = snapshot.PayloadFormatIndicator,
            UserProperties = snapshot.UserProperties
        };
    }

    static T? FindByName<T>(IEnumerable<T> items, string name, Func<T, string> nameSelector) where T : class
    {
        var list = items as IList<T> ?? [.. items];
        return list.FirstOrDefault(x => string.Equals(nameSelector(x), name, StringComparison.Ordinal))
            ?? list.FirstOrDefault(x => string.Equals(nameSelector(x), name, StringComparison.OrdinalIgnoreCase));
    }

    static T ReadOnUiThread<T>(Func<T> func)
    {
        if (Application.Current is null || Dispatcher.UIThread.CheckAccess())
        {
            return func();
        }

        return Dispatcher.UIThread.Invoke(func);
    }

    static async Task<T> RunOnUiThreadAsync<T>(Func<Task<T>> action)
    {
        if (Application.Current is null || Dispatcher.UIThread.CheckAccess())
        {
            return await action().ConfigureAwait(false);
        }

        return await Dispatcher.UIThread.InvokeAsync(action).ConfigureAwait(false);
    }

    sealed record PendingMessageWaiter(
        string TopicFilter,
        Func<ScriptMqttMessage, bool>? Predicate,
        TaskCompletionSource<ScriptMqttMessage> CompletionSource);
}
