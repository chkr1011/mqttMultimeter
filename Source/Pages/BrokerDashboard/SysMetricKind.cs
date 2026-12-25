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
    MessagesSent1Min,
    BytesReceived1Min,
    BytesSent1Min,
    MessagesReceivedTotal,
    MessagesSentTotal,
    BytesReceivedTotal,
    BytesSentTotal,
    PublishDroppedTotal
}
