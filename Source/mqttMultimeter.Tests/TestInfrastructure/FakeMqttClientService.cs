using System;
using System.Collections.Generic;
using System.Reactive.Subjects;
using System.Threading;
using System.Threading.Tasks;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Subscriptions;
using mqttMultimeter.Services.Mqtt;
using MQTTnet;
using MQTTnet.Diagnostics.Logger;
using MQTTnet.Diagnostics.PacketInspection;
using MQTTnet.Packets;
using MQTTnet.Protocol;

namespace mqttMultimeter.Tests.TestInfrastructure;

public sealed class FakeMqttClientService : IMqttClientService
{
    readonly Subject<MqttApplicationMessageReceivedEventArgs> _messageSubject = new();
    readonly Subject<InspectMqttPacketEventArgs> _packetSubject = new();
    readonly Subject<MqttNetLogMessagePublishedEventArgs> _logSubject = new();

    public event Action<StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs>>? MessageStreamConnected;

    public event Action? MessageStreamDisconnected;

    public event Action<MqttApplicationMessage>? MessagePublished;

    public event Action<StreamConnectedEventArgs<InspectMqttPacketEventArgs>>? PacketStreamConnected;

    public event Action? PacketStreamDisconnected;

    public event Action<StreamConnectedEventArgs<MqttNetLogMessagePublishedEventArgs>>? LogStreamConnected;

    public event Action? LogStreamDisconnected;

    public event EventHandler<MqttClientDisconnectedEventArgs>? Disconnected;

    public event Func<CancellationToken, Task>? Disconnecting;

    public bool IsConnected { get; set; }

    public long ReceivedMessagesCount { get; set; }

    public long NotifiedMessagesCount { get; set; }

    public long BufferedMessagesCount { get; set; }

    public long DroppedMessagesCount { get; set; }

    public bool IsDroppingMessagesOnOverload { get; set; } = true;

    public int MaxUiItems { get; set; } = MessageProcessingOptionsViewModel.DefaultMaxUiItems;

    public bool IsSysTopicIsolationEnabled { get; set; }

    public bool IsInspectingPackets { get; private set; }

    public List<ConnectionItemViewModel> ConnectCalls { get; } = [];

    public List<ConnectionItemViewModel> ReAuthenticateCalls { get; } = [];

    public int DisconnectCalls { get; private set; }

    public List<MqttApplicationMessage> PublishedMessages { get; } = [];

    public List<PublishItemViewModel> PublishedItems { get; } = [];

    public List<SubscriptionItemViewModel> SubscribedItems { get; } = [];

    public List<SubscriptionItemViewModel> UnsubscribedItems { get; } = [];

    public List<string> SubscribedTopicFilters { get; } = [];

    public List<string> UnsubscribedTopicFilters { get; } = [];

    public Func<ConnectionItemViewModel, MqttClientConnectResult>? ConnectResultFactory { get; set; }

    public Func<PublishItemViewModel, MqttClientPublishResult>? PublishItemResultFactory { get; set; }

    public Func<SubscriptionItemViewModel, MqttClientSubscribeResult>? SubscribeResultFactory { get; set; }

    public Func<string, MqttClientSubscribeResult>? SubscribeTopicFilterResultFactory { get; set; }

    public Func<SubscriptionItemViewModel, MqttClientUnsubscribeResult>? UnsubscribeResultFactory { get; set; }

    public Task<MqttClientConnectResult> Connect(ConnectionItemViewModel item)
    {
        ConnectCalls.Add(item);
        IsConnected = true;

        var result = ConnectResultFactory?.Invoke(item) ?? new MqttClientConnectResult();
        return Task.FromResult(result);
    }

    public Task ReAuthenticateAsync(ConnectionItemViewModel item, CancellationToken cancellationToken = default)
    {
        ReAuthenticateCalls.Add(item);
        return Task.CompletedTask;
    }

    public async Task Disconnect()
    {
        DisconnectCalls++;

        var handlers = Disconnecting;
        if (handlers is not null)
        {
            foreach (var handler in handlers.GetInvocationList().Cast<Func<CancellationToken, Task>>())
            {
                await handler(CancellationToken.None);
            }
        }

        IsConnected = false;
    }

    public Task<MqttClientPublishResult> Publish(MqttApplicationMessage message, CancellationToken cancellationToken)
    {
        PublishedMessages.Add(message);
        MessagePublished?.Invoke(message);
        return Task.FromResult(new MqttClientPublishResult(null, MqttClientPublishReasonCode.Success, null, []));
    }

    public Task<MqttClientPublishResult> Publish(PublishItemViewModel item)
    {
        PublishedItems.Add(item);
        var result = PublishItemResultFactory?.Invoke(item)
            ?? new MqttClientPublishResult(null, MqttClientPublishReasonCode.Success, null, []);
        return Task.FromResult(result);
    }

    public void EmitPublishedMessage(MqttApplicationMessage message)
    {
        MessagePublished?.Invoke(message);
    }

    public Task<MqttClientSubscribeResult> Subscribe(SubscriptionItemViewModel subscriptionItem)
    {
        SubscribedItems.Add(subscriptionItem);
        var result = SubscribeResultFactory?.Invoke(subscriptionItem)
            ?? new MqttClientSubscribeResult(
                1,
                [new MqttClientSubscribeResultItem(new MqttTopicFilter { Topic = subscriptionItem.Topic }, MqttClientSubscribeResultCode.GrantedQoS0)],
                null,
                []);
        return Task.FromResult(result);
    }

    public Task<MqttClientSubscribeResult> Subscribe(
        string topicFilter,
        MqttQualityOfServiceLevel qualityOfServiceLevel = MqttQualityOfServiceLevel.AtMostOnce,
        CancellationToken cancellationToken = default)
    {
        SubscribedTopicFilters.Add(topicFilter);
        var result = SubscribeTopicFilterResultFactory?.Invoke(topicFilter)
            ?? new MqttClientSubscribeResult(
                1,
                [new MqttClientSubscribeResultItem(new MqttTopicFilter { Topic = topicFilter, QualityOfServiceLevel = qualityOfServiceLevel }, MqttClientSubscribeResultCode.GrantedQoS0)],
                null,
                []);
        return Task.FromResult(result);
    }

    public Task<MqttClientUnsubscribeResult> Unsubscribe(SubscriptionItemViewModel subscriptionItem)
    {
        UnsubscribedItems.Add(subscriptionItem);
        var result = UnsubscribeResultFactory?.Invoke(subscriptionItem)
            ?? new MqttClientUnsubscribeResult(
                1,
                [new MqttClientUnsubscribeResultItem(subscriptionItem.Topic, MqttClientUnsubscribeResultCode.Success)],
                null,
                []);
        return Task.FromResult(result);
    }

    public Task<MqttClientUnsubscribeResult> Unsubscribe(string topicFilter, CancellationToken cancellationToken = default)
    {
        UnsubscribedTopicFilters.Add(topicFilter);
        var result = new MqttClientUnsubscribeResult(
            1,
            [new MqttClientUnsubscribeResultItem(topicFilter, MqttClientUnsubscribeResultCode.Success)],
            null,
            []);
        return Task.FromResult(result);
    }

    public void StartInspectingPackets()
    {
        IsInspectingPackets = true;
    }

    public void StopInspectingPackets()
    {
        IsInspectingPackets = false;
    }

    public void ConnectMessageStream(
        int bufferMs = 10,
        int maxUiItems = 1000,
        int counterUpdateMs = 10,
        string? brokerKey = null,
        bool isSessionPresent = false,
        string? clientId = null)
    {
        MessageStreamConnected?.Invoke(new StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs>(
            _messageSubject,
            bufferMs,
            maxUiItems,
            counterUpdateMs,
            brokerKey,
            isSessionPresent,
            clientId));
    }

    public void DisconnectMessageStream()
    {
        MessageStreamDisconnected?.Invoke();
    }

    public void EmitMessage(MqttApplicationMessage message, string clientId = "test-client")
    {
        var publishPacket = new MqttPublishPacket { Topic = message.Topic };
        _messageSubject.OnNext(new MqttApplicationMessageReceivedEventArgs(clientId, message, publishPacket, null));
    }

    public void ConnectPacketStream(int bufferMs = 10, int maxUiItems = 1000, int counterUpdateMs = 10)
    {
        PacketStreamConnected?.Invoke(new StreamConnectedEventArgs<InspectMqttPacketEventArgs>(
            _packetSubject,
            bufferMs,
            maxUiItems,
            counterUpdateMs));
    }

    public void DisconnectPacketStream()
    {
        PacketStreamDisconnected?.Invoke();
    }

    public void EmitPacket(MqttPacketFlowDirection direction, byte[] buffer)
    {
        _packetSubject.OnNext(new InspectMqttPacketEventArgs(direction, buffer));
    }

    public void ConnectLogStream(int bufferMs = 10, int maxUiItems = 1000, int counterUpdateMs = 10)
    {
        LogStreamConnected?.Invoke(new StreamConnectedEventArgs<MqttNetLogMessagePublishedEventArgs>(
            _logSubject,
            bufferMs,
            maxUiItems,
            counterUpdateMs));
    }

    public void DisconnectLogStream()
    {
        LogStreamDisconnected?.Invoke();
    }

    public void EmitLog(MqttNetLogLevel level, string source, string message, Exception? exception = null)
    {
        var eventLogger = new MqttNetEventLogger();
        eventLogger.LogMessagePublished += (_, args) => _logSubject.OnNext(args);
        eventLogger.Publish(level, source, message, null, exception);
    }

    public void RaiseDisconnected(MqttClientDisconnectReason reason, string? reasonString = null)
    {
        IsConnected = false;
        var args = new MqttClientDisconnectedEventArgs(true, null, reason, reasonString, [], null);
        Disconnected?.Invoke(this, args);
    }
}
