using MQTTnet;

namespace mqttMultimeter.Pages.Inflight.Export.Model;

public sealed record InflightPageImportedMessage(
    MqttApplicationMessage Message,
    DateTime Timestamp,
    InflightMessageDirection Direction = InflightMessageDirection.Received);
