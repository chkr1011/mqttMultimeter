using System;
using System.Threading;
using System.Threading.Tasks;
using mqttMultimeter.Pages.Connection;
using mqttMultimeter.Pages.Publish;
using mqttMultimeter.Pages.Subscriptions;
using MQTTnet;
using MQTTnet.Diagnostics.Logger;
using MQTTnet.Diagnostics.PacketInspection;

namespace mqttMultimeter.Services.Mqtt;

public interface IMqttClientService
{
    event Action<StreamConnectedEventArgs<MqttApplicationMessageReceivedEventArgs>>? MessageStreamConnected;

    event Action? MessageStreamDisconnected;

    event Action<StreamConnectedEventArgs<InspectMqttPacketEventArgs>>? PacketStreamConnected;

    event Action? PacketStreamDisconnected;

    event Action<StreamConnectedEventArgs<MqttNetLogMessagePublishedEventArgs>>? LogStreamConnected;

    event Action? LogStreamDisconnected;

    event EventHandler<MqttClientDisconnectedEventArgs>? Disconnected;

    bool IsConnected { get; }

    long ReceivedMessagesCount { get; }

    long NotifiedMessagesCount { get; }

    long BufferedMessagesCount { get; }

    long DroppedMessagesCount { get; }

    bool IsDroppingMessagesOnOverload { get; }

    int MaxUiItems { get; }

    Task<MqttClientConnectResult> Connect(ConnectionItemViewModel item);

    Task Disconnect();

    Task<MqttClientPublishResult> Publish(MqttApplicationMessage message, CancellationToken cancellationToken);

    Task<MqttClientPublishResult> Publish(PublishItemViewModel item);

    Task<MqttClientSubscribeResult> Subscribe(SubscriptionItemViewModel subscriptionItem);

    Task<MqttClientUnsubscribeResult> Unsubscribe(SubscriptionItemViewModel subscriptionItem);

    void StartInspectingPackets();

    void StopInspectingPackets();
}
