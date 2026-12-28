using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Subscriptions;
using MQTTnet;
using MQTTnet.Packets;

namespace mqttMultimeter.Tests.Pages.Subscriptions;

[TestClass]
public sealed class SubscriptionResponseViewModelTests
{
    [TestMethod]
    public void InitialState_HasNoResponseAndReadOnlyUserProperties()
    {
        var vm = new SubscriptionResponseViewModel();

        Assert.IsFalse(vm.HasResponse);
        Assert.IsFalse(vm.IsSuccess);
        Assert.IsFalse(vm.IsWarning);
        Assert.IsFalse(vm.IsError);
        Assert.IsTrue(vm.UserProperties.IsReadOnly);
    }

    [TestMethod]
    public void ApplySubscribeResponse_GrantedQoS1_SetsSubackSuccessState()
    {
        var vm = new SubscriptionResponseViewModel();
        var response = new MqttClientSubscribeResult(
            12,
            [new MqttClientSubscribeResultItem(new MqttTopicFilter { Topic = "sensors/+/temp" }, MqttClientSubscribeResultCode.GrantedQoS1)],
            "Subscribed",
            [new MqttUserProperty("partition", Encoding.UTF8.GetBytes("0"))]);

        vm.ApplyResponse(response);

        Assert.IsTrue(vm.HasResponse);
        Assert.IsNotNull(vm.Timestamp);
        Assert.IsTrue(vm.IsSuccess);
        Assert.IsFalse(vm.IsWarning);
        Assert.IsFalse(vm.IsError);
        Assert.AreEqual("SUBACK", vm.PacketTypeBadgeText);
        Assert.AreEqual("Subscribe (SUBACK)", vm.OperationDisplay);
        Assert.AreEqual("sensors/+/temp", vm.TopicFilterDisplay);
        Assert.AreEqual(1, vm.ReasonCode);
        Assert.AreEqual("1 (0x01) — GrantedQoS1", vm.ReasonCodeDisplay);
        Assert.AreEqual("GrantedQoS1 · 1 (0x01)", vm.StatusBadgeText);
        Assert.AreEqual("Subscribed", vm.ReasonStringDisplay);
        Assert.AreEqual(12u, vm.PacketIdentifier);
        Assert.AreEqual("12", vm.PacketIdentifierDisplay);
        Assert.IsTrue(vm.HasUserProperties);
        Assert.AreEqual("User Properties (1)", vm.UserPropertiesTabHeader);
    }

    [TestMethod]
    public void ApplySubscribeResponse_ErrorCode_SetsErrorState()
    {
        var vm = new SubscriptionResponseViewModel();
        var response = new MqttClientSubscribeResult(
            15,
            [new MqttClientSubscribeResultItem(new MqttTopicFilter { Topic = "restricted/#" }, MqttClientSubscribeResultCode.NotAuthorized)],
            "Forbidden",
            []);

        vm.ApplyResponse(response);

        Assert.IsFalse(vm.IsSuccess);
        Assert.IsFalse(vm.IsWarning);
        Assert.IsTrue(vm.IsError);
        Assert.AreEqual(135, vm.ReasonCode);
        Assert.AreEqual("135 (0x87) — NotAuthorized", vm.ReasonCodeDisplay);
    }

    [TestMethod]
    public void ApplyUnsubscribeResponse_NoSubscriptionExisted_SetsWarningState()
    {
        var vm = new SubscriptionResponseViewModel();
        var response = new MqttClientUnsubscribeResult(
            19,
            [new MqttClientUnsubscribeResultItem("sensors/+/temp", MqttClientUnsubscribeResultCode.NoSubscriptionExisted)],
            null,
            []);

        vm.ApplyResponse(response);

        Assert.IsTrue(vm.HasResponse);
        Assert.IsFalse(vm.IsSuccess);
        Assert.IsTrue(vm.IsWarning);
        Assert.IsFalse(vm.IsError);
        Assert.AreEqual("UNSUBACK", vm.PacketTypeBadgeText);
        Assert.AreEqual("Unsubscribe (UNSUBACK)", vm.OperationDisplay);
        Assert.AreEqual("sensors/+/temp", vm.TopicFilterDisplay);
        Assert.AreEqual(17, vm.ReasonCode);
        Assert.AreEqual("17 (0x11) — NoSubscriptionExisted", vm.ReasonCodeDisplay);
        Assert.AreEqual("—", vm.ReasonStringDisplay);
    }

    [TestMethod]
    public void ApplySubscribeResponse_EmptyItems_DoesNotThrow()
    {
        var vm = new SubscriptionResponseViewModel();
        var response = new MqttClientSubscribeResult(20, [], null, []);

        vm.ApplyResponse(response);

        Assert.IsTrue(vm.HasResponse);
        Assert.IsNull(vm.ReasonCode);
        Assert.AreEqual("—", vm.TopicFilterDisplay);
        Assert.IsTrue(vm.IsError);
    }
}
