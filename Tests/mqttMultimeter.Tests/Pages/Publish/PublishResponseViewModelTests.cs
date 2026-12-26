using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Publish;
using MQTTnet;
using MQTTnet.Packets;

namespace mqttMultimeter.Tests.Pages.Publish;

[TestClass]
public sealed class PublishResponseViewModelTests
{
    [TestMethod]
    public void InitialState_HasNoResponseAndReadOnlyUserProperties()
    {
        var vm = new PublishResponseViewModel();

        Assert.IsFalse(vm.HasResponse);
        Assert.IsFalse(vm.IsSuccess);
        Assert.IsFalse(vm.IsWarning);
        Assert.IsFalse(vm.IsError);
        Assert.IsTrue(vm.UserProperties.IsReadOnly);
    }

    [TestMethod]
    public void ApplyResponse_QoS1Success_SetsSuccessStateAndPacketId()
    {
        var vm = new PublishResponseViewModel();
        var response = new MqttClientPublishResult(
            42,
            MqttClientPublishReasonCode.Success,
            "Delivered",
            [new MqttUserProperty("trace-id", Encoding.UTF8.GetBytes("abc-123"))]);

        vm.ApplyResponse(response);

        Assert.IsTrue(vm.HasResponse);
        Assert.IsNotNull(vm.Timestamp);
        Assert.IsTrue(vm.IsSuccess);
        Assert.IsFalse(vm.IsWarning);
        Assert.IsFalse(vm.IsError);
        Assert.AreEqual(0, vm.ReasonCode);
        Assert.AreEqual("0 (0x00) — Success", vm.ReasonCodeDisplay);
        Assert.AreEqual("Success · 0 (0x00)", vm.StatusBadgeText);
        Assert.AreEqual("Delivered", vm.ReasonStringDisplay);
        Assert.AreEqual((ushort)42, vm.PacketIdentifier);
        Assert.IsTrue(vm.HasPacketIdentifier);
        Assert.AreEqual("42", vm.PacketIdentifierDisplay);
        Assert.AreEqual("PUBACK / PUBCOMP", vm.PacketTypeBadgeText);
        Assert.IsTrue(vm.HasUserProperties);
        Assert.AreEqual("User Properties (1)", vm.UserPropertiesTabHeader);
    }

    [TestMethod]
    public void ApplyResponse_QoS0_FormatsPacketIdentifierAsQoS0()
    {
        var vm = new PublishResponseViewModel();
        var response = new MqttClientPublishResult(null, MqttClientPublishReasonCode.Success, null, []);

        vm.ApplyResponse(response);

        Assert.IsTrue(vm.IsSuccess);
        Assert.IsFalse(vm.HasPacketIdentifier);
        Assert.AreEqual("— (QoS 0)", vm.PacketIdentifierDisplay);
        Assert.AreEqual("QoS 0", vm.PacketTypeBadgeText);
        Assert.AreEqual("—", vm.ReasonStringDisplay);
        Assert.IsFalse(vm.HasUserProperties);
    }

    [TestMethod]
    public void ApplyResponse_NoMatchingSubscribers_SetsWarningState()
    {
        var vm = new PublishResponseViewModel();
        var response = new MqttClientPublishResult(7, MqttClientPublishReasonCode.NoMatchingSubscribers, null, []);

        vm.ApplyResponse(response);

        Assert.IsFalse(vm.IsSuccess);
        Assert.IsTrue(vm.IsWarning);
        Assert.IsFalse(vm.IsError);
        Assert.AreEqual(16, vm.ReasonCode);
        Assert.AreEqual("16 (0x10) — NoMatchingSubscribers", vm.ReasonCodeDisplay);
    }

    [TestMethod]
    public void ApplyResponse_ErrorReasonCode_SetsErrorState()
    {
        var vm = new PublishResponseViewModel();
        var response = new MqttClientPublishResult(9, MqttClientPublishReasonCode.NotAuthorized, "ACL denied", []);

        vm.ApplyResponse(response);

        Assert.IsFalse(vm.IsSuccess);
        Assert.IsFalse(vm.IsWarning);
        Assert.IsTrue(vm.IsError);
        Assert.AreEqual(135, vm.ReasonCode);
        Assert.AreEqual("135 (0x87) — NotAuthorized", vm.ReasonCodeDisplay);
        Assert.AreEqual("ACL denied", vm.ReasonStringDisplay);
    }
}
