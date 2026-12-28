using System;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Inflight;
using MQTTnet;
using MQTTnet.Packets;
using MQTTnet.Protocol;

namespace mqttMultimeter.Tests.Pages.Inflight;

[TestClass]
public sealed class InflightPageItemViewModelTests
{
    [TestMethod]
    public void TopicAlias_ReturnsMessageTopicAliasInsteadOfExpiryInterval()
    {
        var message = new MqttApplicationMessageBuilder()
            .WithTopic("sensors/temp")
            .WithTopicAlias(7)
            .WithMessageExpiryInterval(300)
            .Build();

        var item = InflightPageItemViewModelFactory.Create(message, 1, DateTime.UtcNow);

        Assert.AreEqual((ushort)7, item.TopicAlias);
        Assert.AreEqual("7", item.TopicAliasDisplay);
        Assert.AreEqual((uint)300, item.MessageExpiryInterval);
        Assert.AreEqual("300 s", item.MessageExpiryIntervalDisplay);
    }

    [TestMethod]
    public void DisplayProperties_FormatEmptyAndDefaultValues()
    {
        var message = new MqttApplicationMessageBuilder()
            .WithTopic("sensors/empty")
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtMostOnce)
            .Build();

        var item = InflightPageItemViewModelFactory.Create(message, 1, DateTime.UtcNow);

        Assert.AreEqual("QoS 0", item.QoSBadgeText);
        Assert.AreEqual("0 bytes", item.SizeBadgeText);
        Assert.AreEqual("—", item.ContentTypeDisplay);
        Assert.AreEqual("—", item.ResponseTopicDisplay);
        Assert.AreEqual("0 (None)", item.TopicAliasDisplay);
        Assert.AreEqual("0 (No expiry)", item.MessageExpiryIntervalDisplay);
        Assert.IsFalse(item.HasCorrelationData);
        Assert.AreEqual("Correlation Data", item.CorrelationDataTabHeader);
        Assert.AreEqual("User Properties", item.UserPropertiesTabHeader);
    }

    [TestMethod]
    public void DisplayProperties_FormatPopulatedMetadataAndTabHeaders()
    {
        var message = new MqttApplicationMessageBuilder()
            .WithTopic("sensors/data")
            .WithPayload("hello")
            .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
            .WithContentType("text/plain")
            .WithResponseTopic("sensors/ack")
            .WithCorrelationData([0x01, 0x02, 0x03])
            .WithUserProperty("env", Encoding.UTF8.GetBytes("prod"))
            .WithUserProperty("unit", Encoding.UTF8.GetBytes("C"))
            .Build();

        var item = InflightPageItemViewModelFactory.Create(message, 2, DateTime.UtcNow);

        Assert.AreEqual("QoS 1", item.QoSBadgeText);
        Assert.AreEqual("5 bytes", item.SizeBadgeText);
        Assert.AreEqual("text/plain", item.ContentTypeDisplay);
        Assert.AreEqual("sensors/ack", item.ResponseTopicDisplay);
        Assert.IsTrue(item.HasCorrelationData);
        Assert.AreEqual("Correlation Data (3 B)", item.CorrelationDataTabHeader);
        Assert.AreEqual("User Properties (2)", item.UserPropertiesTabHeader);
        Assert.HasCount(2, item.UserProperties.Items);
    }
}
