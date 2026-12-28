using System;
using System.Threading;
using System.Threading.Tasks;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Subscriptions;
using MQTTnet;
using MQTTnet.Diagnostics.Logger;
using MQTTnet.Diagnostics.PacketInspection;
using MQTTnet.Protocol;

namespace mqttMultimeter.Services.Mqtt;

public interface IMqttClientService
{
    event Action<StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs>>? MessageStreamConnected;

    event Action? MessageStreamDisconnected;

    event Action<MqttApplicationMessage>? MessagePublished;

    event Action<StreamConnectedEventArgs<InspectMqttPacketEventArgs>>? PacketStreamConnected;

    event Action? PacketStreamDisconnected;

    event Action<StreamConnectedEventArgs<MqttNetLogMessagePublishedEventArgs>>? LogStreamConnected;

    event Action? LogStreamDisconnected;

    event EventHandler<MqttClientDisconnectedEventArgs>? Disconnected;

    event Func<CancellationToken, Task>? Disconnecting;

    bool IsConnected { get; }

    long ReceivedMessagesCount { get; }

    long NotifiedMessagesCount { get; }

    long BufferedMessagesCount { get; }

    long DroppedMessagesCount { get; }

    bool IsDroppingMessagesOnOverload { get; }

    int MaxUiItems { get; }

    bool IsSysTopicIsolationEnabled { get; set; }

    Task<MqttClientConnectResult> Connect(ConnectionItemViewModel item);

    Task ReAuthenticateAsync(ConnectionItemViewModel item, CancellationToken cancellationToken = default);

    Task Disconnect();

    Task<MqttClientPublishResult> Publish(MqttApplicationMessage message, CancellationToken cancellationToken);

    Task<MqttClientPublishResult> Publish(PublishItemViewModel item);

    Task<MqttClientSubscribeResult> Subscribe(SubscriptionItemViewModel subscriptionItem);

    Task<MqttClientSubscribeResult> Subscribe(
        string topicFilter,
        MqttQualityOfServiceLevel qualityOfServiceLevel = MqttQualityOfServiceLevel.AtMostOnce,
        CancellationToken cancellationToken = default);

    Task<MqttClientUnsubscribeResult> Unsubscribe(SubscriptionItemViewModel subscriptionItem);

    Task<MqttClientUnsubscribeResult> Unsubscribe(string topicFilter, CancellationToken cancellationToken = default);

    void StartInspectingPackets();

    void StopInspectingPackets();
}
