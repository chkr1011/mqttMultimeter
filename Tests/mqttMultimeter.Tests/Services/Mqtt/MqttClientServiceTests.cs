using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using mqttMultimeter.Services.Mqtt;

namespace mqttMultimeter.Tests.Services.Mqtt;

[TestClass]
public sealed class MqttClientServiceTests
{
    [TestMethod]
    public async Task ReactiveStreamLifecycle_DispatchesAllStreamEventsThroughUiThreadInvoker()
    {
        var service = new MqttClientService(NullLogger<MqttClientService>.Instance);
        var dispatchedEvents = new List<string>();
        var insideUiInvoker = false;

        service.UiThreadInvoker = action =>
        {
            insideUiInvoker = true;
            try
            {
                action();
            }
            finally
            {
                insideUiInvoker = false;
            }

            return Task.CompletedTask;
        };

        service.MessageStreamConnected += _ =>
        {
            Assert.IsTrue(insideUiInvoker);
            dispatchedEvents.Add("MessageConnected");
        };
        service.PacketStreamConnected += _ =>
        {
            Assert.IsTrue(insideUiInvoker);
            dispatchedEvents.Add("PacketConnected");
        };
        service.LogStreamConnected += _ =>
        {
            Assert.IsTrue(insideUiInvoker);
            dispatchedEvents.Add("LogConnected");
        };
        service.MessageStreamDisconnected += () =>
        {
            Assert.IsTrue(insideUiInvoker);
            dispatchedEvents.Add("MessageDisconnected");
        };
        service.PacketStreamDisconnected += () =>
        {
            Assert.IsTrue(insideUiInvoker);
            dispatchedEvents.Add("PacketDisconnected");
        };
        service.LogStreamDisconnected += () =>
        {
            Assert.IsTrue(insideUiInvoker);
            dispatchedEvents.Add("LogDisconnected");
        };

        // Run from a ThreadPool thread to simulate continuation after ConfigureAwait(false).
        await Task.Run(() => service.StartReactiveStreamsAsync());
        await Task.Run(() => service.StopReactiveStreamsAsync());

        CollectionAssert.AreEqual(
            new[]
            {
                "MessageConnected",
                "PacketConnected",
                "LogConnected",
                "MessageDisconnected",
                "PacketDisconnected",
                "LogDisconnected"
            },
            dispatchedEvents);
    }
}
