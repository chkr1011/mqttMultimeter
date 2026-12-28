using Microsoft.Extensions.Logging;

namespace mqttMultimeter.Pages.TopicExplorer;

internal static partial class TopicExplorerLogMessages
{
    [LoggerMessage(EventId = 0, Level = LogLevel.Error, Message = "Error while inserting MQTT message into topic explorer tree.")]
    public static partial void LogInsertMessageException(this ILogger<TopicExplorerPageViewModel> logger, Exception exception);
}
