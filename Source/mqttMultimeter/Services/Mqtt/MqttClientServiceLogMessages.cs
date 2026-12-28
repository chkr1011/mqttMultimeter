using Microsoft.Extensions.Logging;

namespace mqttMultimeter.Services.Mqtt;

internal static partial class MqttClientServiceLogMessages
{
    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Message {PacketIdentifier} was dropped in the received messages channel. This can happen when the channel is full and messages are being produced faster than they are being consumed.")]
    public static partial void LogReceivedMessageDropped(this ILogger<MqttClientService> logger, ushort packetIdentifier);

    [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "Packet inspection was dropped in the channel. This can happen when the channel is full and packets are being produced faster than they are being consumed.")]
    public static partial void LogPacketInspectionDropped(this ILogger<MqttClientService> logger);

    [LoggerMessage(EventId = 4, Level = LogLevel.Warning, Message = "Failed to write received message to channel because the operation was canceled.")]
    public static partial void LogReceivedMessageWriteFailed(this ILogger<MqttClientService> logger, Exception exception);

    [LoggerMessage(EventId = 5, Level = LogLevel.Warning, Message = "Failed to write packet inspection event to channel because the channel is full or completed.")]
    public static partial void LogPacketInspectionWriteFailed(this ILogger<MqttClientService> logger);

    [LoggerMessage(EventId = 6, Level = LogLevel.Debug, Message = "Packet inspection channel processing was canceled.")]
    public static partial void LogPacketInspectionProcessingCanceled(this ILogger<MqttClientService> logger);

    [LoggerMessage(EventId = 7, Level = LogLevel.Debug, Message = "Received messages channel processing was canceled.")]
    public static partial void LogReceivedMessagesProcessingCanceled(this ILogger<MqttClientService> logger);

    [LoggerMessage(EventId = 8, Level = LogLevel.Warning, Message = "Failed to acknowledge message {PacketIdentifier} because the connection was lost or closed.")]
    public static partial void LogMessageAcknowledgeFailed(this ILogger<MqttClientService> logger, ushort packetIdentifier, Exception exception);

    [LoggerMessage(EventId = 9, Level = LogLevel.Warning, Message = "Channel processing task faulted during shutdown.")]
    public static partial void LogChannelProcessingShutdownError(this ILogger<MqttClientService> logger, Exception exception);

    [LoggerMessage(EventId = 10, Level = LogLevel.Debug, Message = "The broker did not answer a ping in time.")]
    public static partial void LogPingNotAnswered(this ILogger<MqttClientService> logger);

    [LoggerMessage(EventId = 11, Level = LogLevel.Error, Message = "Sending a ping failed.")]
    public static partial void LogPingFailed(this ILogger<MqttClientService> logger, Exception exception);
}
