using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.BrokerDashboard;

namespace mqttMultimeter.Tests.Pages.BrokerDashboard;

[TestClass]
public sealed class SysMetricParserTests
{
    [TestMethod]
    [DataRow("$SYS/broker/version", SysMetricKind.BrokerVersion)]
    [DataRow("$SYS/broker/uptime", SysMetricKind.BrokerUptime)]
    [DataRow("$SYS/broker/clients/connected", SysMetricKind.ClientsConnected)]
    [DataRow("$SYS/broker/clients/disconnected", SysMetricKind.ClientsDisconnected)]
    [DataRow("$SYS/broker/subscriptions/count", SysMetricKind.SubscriptionsCount)]
    [DataRow("$SYS/broker/retained messages/count", SysMetricKind.RetainedMessagesCount)]
    [DataRow("$SYS/broker/heap/current", SysMetricKind.HeapCurrent)]
    [DataRow("$SYS/broker/load/messages/received/1min", SysMetricKind.MessagesReceived1Min)]
    [DataRow("$SYS/broker/load/messages/received/5min", SysMetricKind.MessagesReceived5Min)]
    [DataRow("$SYS/broker/load/messages/received/15min", SysMetricKind.MessagesReceived15Min)]
    [DataRow("$SYS/broker/load/messages/sent/1min", SysMetricKind.MessagesSent1Min)]
    [DataRow("$SYS/broker/load/messages/sent/5min", SysMetricKind.MessagesSent5Min)]
    [DataRow("$SYS/broker/load/bytes/received/1min", SysMetricKind.BytesReceived1Min)]
    [DataRow("$SYS/broker/load/bytes/sent/15min", SysMetricKind.BytesSent15Min)]
    [DataRow("$SYS/brokers/emqx@127.0.0.1/version", SysMetricKind.BrokerVersion)]
    [DataRow("$SYS/custom/metric", SysMetricKind.Unknown)]
    [DataRow("sensors/temperature", SysMetricKind.Unknown)]
    public void ClassifyTopic_ReturnsExpectedMetricKind(string topic, SysMetricKind expected)
    {
        Assert.AreEqual(expected, SysMetricParser.ClassifyTopic(topic));
    }

    [TestMethod]
    [DataRow("$SYS/broker/clients/connected", SysMetricKind.ClientsConnected, false)]
    [DataRow("$SYS/broker/clients/active", SysMetricKind.ClientsConnected, true)]
    [DataRow("$SYS/broker/clients/disconnected", SysMetricKind.ClientsDisconnected, false)]
    [DataRow("$SYS/broker/clients/inactive", SysMetricKind.ClientsDisconnected, true)]
    [DataRow("$SYS/broker/load/messages/received/1min", SysMetricKind.MessagesReceived1Min, false)]
    [DataRow("$SYS/broker/load/publish/received/1min", SysMetricKind.MessagesReceived1Min, true)]
    [DataRow("$SYS/broker/load/messages/sent/5min", SysMetricKind.MessagesSent5Min, false)]
    [DataRow("$SYS/broker/load/publish/sent/5min", SysMetricKind.MessagesSent5Min, true)]
    public void ClassifyTopicWithPriority_DistinguishesPrimaryAndFallbackAliases(
        string topic,
        SysMetricKind expectedKind,
        bool expectedFallback)
    {
        var (kind, isFallback) = SysMetricParser.ClassifyTopicWithPriority(topic);

        Assert.AreEqual(expectedKind, kind);
        Assert.AreEqual(expectedFallback, isFallback);
    }

    [TestMethod]
    [DataRow("42", true, 42.0)]
    [DataRow("12.75", true, 12.75)]
    [DataRow("45210 seconds", true, 45210.0)]
    [DataRow("1048576 bytes", true, 1048576.0)]
    [DataRow("mosquitto version 2.0.18", false, 0.0)]
    [DataRow("", false, 0.0)]
    public void TryParseNumericPayload_ParsesPlainAndUnitSuffixedNumbers(string payload, bool expectedOk, double expectedValue)
    {
        var ok = SysMetricParser.TryParseNumericPayload(payload, out var actual);

        Assert.AreEqual(expectedOk, ok);
        if (expectedOk)
        {
            Assert.AreEqual(expectedValue, actual, 0.0001);
        }
    }

    [TestMethod]
    public void FormatBytes_ScalesAppropriately()
    {
        Assert.AreEqual("512 B", SysMetricParser.FormatBytes(512));
        Assert.AreEqual("2 KB", SysMetricParser.FormatBytes(2048));
        Assert.AreEqual("1.5 MB", SysMetricParser.FormatBytes(1.5 * 1024 * 1024));
    }

    [TestMethod]
    public void FormatUptime_FormatsSecondsIntoHumanReadableDuration()
    {
        Assert.AreEqual("1d 2h 3m", SysMetricParser.FormatUptime("93780 seconds"));
        Assert.AreEqual("2h 15m 5s", SysMetricParser.FormatUptime("8105"));
        Assert.AreEqual("3m 10s", SysMetricParser.FormatUptime("190"));
    }

    [TestMethod]
    public void CreateDisplayTitle_FormatsSysTopicSegmentsCleanly()
    {
        Assert.AreEqual("Connections · Socket · Count", SysMetricParser.CreateDisplayTitle("$SYS/broker/connections/socket/count"));
        Assert.AreEqual("Heap · Maximum", SysMetricParser.CreateDisplayTitle("$SYS/broker/heap/maximum"));
    }
}
