namespace mqttMultimeter.Pages.BrokerDashboard;

/// <summary>
/// Well-known broker telemetry metrics published under <c>$SYS/broker/...</c>.
/// </summary>
public enum SysMetricKind
{
    Unknown = 0,
    BrokerVersion,
    BrokerUptime,
    ClientsConnected,
    ClientsDisconnected,
    ClientsTotal,
    SubscriptionsCount,
    RetainedMessagesCount,
    HeapCurrent,
    MessagesReceived1Min,
    MessagesReceived5Min,
    MessagesReceived15Min,
    MessagesSent1Min,
    MessagesSent5Min,
    MessagesSent15Min,
    BytesReceived1Min,
    BytesReceived5Min,
    BytesReceived15Min,
    BytesSent1Min,
    BytesSent5Min,
    BytesSent15Min,
    MessagesReceivedTotal,
    MessagesSentTotal,
    BytesReceivedTotal,
    BytesSentTotal,
    PublishDroppedTotal
}
