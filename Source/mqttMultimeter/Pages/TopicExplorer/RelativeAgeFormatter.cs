namespace mqttMultimeter.Pages.TopicExplorer;

public static class RelativeAgeFormatter
{
    public static string Format(DateTime? timestamp, DateTime now)
    {
        if (timestamp is null)
        {
            return string.Empty;
        }

        var elapsed = now - timestamp.Value;
        if (elapsed < TimeSpan.Zero)
        {
            return "just now";
        }

        if (elapsed.TotalSeconds < 5)
        {
            return "just now";
        }

        if (elapsed.TotalSeconds < 60)
        {
            return $"{(int)elapsed.TotalSeconds}s ago";
        }

        if (elapsed.TotalMinutes < 60)
        {
            return $"{(int)elapsed.TotalMinutes}m ago";
        }

        if (elapsed.TotalHours < 24)
        {
            return $"{(int)elapsed.TotalHours}h ago";
        }

        return $"{(int)elapsed.TotalDays}d ago";
    }
}
