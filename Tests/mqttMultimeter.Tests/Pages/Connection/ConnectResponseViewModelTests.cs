using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Pages.Connection;
using MQTTnet;
using MQTTnet.Packets;
using MQTTnet.Protocol;

namespace mqttMultimeter.Tests.Pages.Connection;

[TestClass]
public sealed class ConnectResponseViewModelTests
{
    [TestMethod]
    public void InitialState_HasNoResponseAndReadOnlyUserProperties()
    {
        var vm = new ConnectResponseViewModel();

        Assert.IsFalse(vm.HasResponse);
        Assert.IsFalse(vm.IsSuccess);
        Assert.IsFalse(vm.IsError);
        Assert.IsNull(vm.Timestamp);
        Assert.IsTrue(vm.UserProperties.IsReadOnly);
        Assert.IsFalse(vm.HasUserProperties);
        Assert.AreEqual("User Properties", vm.UserPropertiesTabHeader);
        Assert.AreEqual("Authentication", vm.AuthenticationTabHeader);
    }

    [TestMethod]
    public void ApplyResponse_PopulatesAllMqtt5PropertiesForSuccess()
    {
        var vm = new ConnectResponseViewModel();
        var authData = Encoding.UTF8.GetBytes("challenge-token");
        var response = new MqttClientConnectResult
        {
            ResultCode = MqttClientConnectResultCode.Success,
            ReasonString = "Welcome to broker",
            IsSessionPresent = true,
            AssignedClientIdentifier = "broker-assigned-42",
            ResponseInformation = "resp/client-42",
            ServerReference = "mqtt://backup.example.org:1883",
            MaximumQoS = MqttQualityOfServiceLevel.AtLeastOnce,
            RetainAvailable = true,
            WildcardSubscriptionAvailable = true,
            SubscriptionIdentifiersAvailable = false,
            SharedSubscriptionAvailable = true,
            SessionExpiryInterval = 3665,
            ServerKeepAlive = 45,
            ReceiveMaximum = 1024,
            MaximumPacketSize = 1048576,
            TopicAliasMaximum = 16,
            AuthenticationMethod = "SCRAM-SHA-256",
            AuthenticationData = authData,
            UserProperties =
            [
                new MqttUserProperty("cluster", Encoding.UTF8.GetBytes("eu-west-1")),
                new MqttUserProperty("node", Encoding.UTF8.GetBytes("broker-03"))
            ]
        };

        vm.ApplyResponse(response);

        Assert.IsTrue(vm.HasResponse);
        Assert.IsNotNull(vm.Timestamp);
        Assert.IsTrue(vm.IsSuccess);
        Assert.IsFalse(vm.IsError);
        Assert.AreEqual(0, vm.ReasonCode);
        Assert.AreEqual("Success", vm.ReasonCodeText);
        Assert.AreEqual("0 (0x00) — Success", vm.ReasonCodeDisplay);
        Assert.AreEqual("Success · 0 (0x00)", vm.StatusBadgeText);
        Assert.AreEqual("Welcome to broker", vm.ReasonString);
        Assert.AreEqual("Welcome to broker", vm.ReasonStringDisplay);
        Assert.IsTrue(vm.IsSessionPresent);
        Assert.IsTrue(vm.IsSessionPresentFlag);
        Assert.AreEqual("Session Present", vm.SessionBadgeText);

        Assert.AreEqual("broker-assigned-42", vm.AssignedClientIdentifierDisplay);
        Assert.AreEqual("resp/client-42", vm.ResponseInformationDisplay);
        Assert.AreEqual("mqtt://backup.example.org:1883", vm.ServerReferenceDisplay);

        Assert.AreEqual(MqttQualityOfServiceLevel.AtLeastOnce, vm.MaximumQoS);
        Assert.AreEqual("Max QoS 1", vm.MaximumQoSBadgeText);
        Assert.IsTrue(vm.RetainAvailable);
        Assert.IsTrue(vm.WildcardSubscriptionAvailable);
        Assert.IsFalse(vm.SubscriptionIdentifiersAvailable);
        Assert.IsTrue(vm.SharedSubscriptionAvailable);

        Assert.AreEqual(3665u, vm.SessionExpiryInterval);
        Assert.AreEqual("3,665 s (1h 1m 5s)", vm.SessionExpiryIntervalDisplay);
        Assert.AreEqual((ushort)45, vm.ServerKeepAlive);
        Assert.AreEqual("45 s", vm.ServerKeepAliveDisplay);
        Assert.AreEqual((ushort)1024, vm.ReceiveMaximum);
        Assert.AreEqual("1,024", vm.ReceiveMaximumDisplay);
        Assert.AreEqual(1048576u, vm.MaximumPacketSize);
        Assert.AreEqual("1,048,576 bytes (1.00 MiB)", vm.MaximumPacketSizeDisplay);
        Assert.AreEqual((ushort)16, vm.TopicAliasMaximum);
        Assert.AreEqual("16", vm.TopicAliasMaximumDisplay);

        Assert.AreEqual("SCRAM-SHA-256", vm.AuthenticationMethodDisplay);
        Assert.IsTrue(vm.HasAuthentication);
        Assert.IsTrue(vm.HasAuthenticationData);
        Assert.AreEqual("15 bytes", vm.AuthenticationDataSizeDisplay);
        Assert.AreEqual("Authentication •", vm.AuthenticationTabHeader);
        CollectionAssert.AreEqual(authData, vm.AuthenticationData);

        Assert.IsTrue(vm.HasUserProperties);
        Assert.HasCount(2, vm.UserProperties.Items);
        Assert.AreEqual("User Properties (2)", vm.UserPropertiesTabHeader);
    }

    [TestMethod]
    public void ApplyResponse_HandlesErrorResultAndUnspecifiedOptionalFields()
    {
        var vm = new ConnectResponseViewModel();
        var response = new MqttClientConnectResult
        {
            ResultCode = MqttClientConnectResultCode.NotAuthorized,
            IsSessionPresent = false,
            ServerKeepAlive = 0,
            TopicAliasMaximum = 0
        };

        vm.ApplyResponse(response);

        Assert.IsTrue(vm.HasResponse);
        Assert.IsFalse(vm.IsSuccess);
        Assert.IsTrue(vm.IsError);
        Assert.AreEqual(135, vm.ReasonCode);
        Assert.AreEqual("135 (0x87) — NotAuthorized", vm.ReasonCodeDisplay);
        Assert.AreEqual("NotAuthorized · 135 (0x87)", vm.StatusBadgeText);
        Assert.AreEqual("New Session", vm.SessionBadgeText);
        Assert.AreEqual("—", vm.ReasonStringDisplay);
        Assert.AreEqual("—", vm.AssignedClientIdentifierDisplay);
        Assert.AreEqual("Not specified", vm.SessionExpiryIntervalDisplay);
        Assert.AreEqual("Not specified (client default)", vm.ServerKeepAliveDisplay);
        Assert.AreEqual("Not specified", vm.ReceiveMaximumDisplay);
        Assert.AreEqual("Not specified", vm.MaximumPacketSizeDisplay);
        Assert.AreEqual("0 (disabled)", vm.TopicAliasMaximumDisplay);
        Assert.IsFalse(vm.HasAuthentication);
        Assert.AreEqual("Authentication", vm.AuthenticationTabHeader);
        Assert.IsFalse(vm.HasUserProperties);
        Assert.AreEqual("User Properties", vm.UserPropertiesTabHeader);
    }
}
