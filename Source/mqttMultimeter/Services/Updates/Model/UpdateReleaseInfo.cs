namespace mqttMultimeter.Services.Updates.Model;

public sealed record UpdateReleaseInfo(
    Version Version,
    string VersionDisplay,
    DateTimeOffset? PublishedAt,
    string Changelog,
    string? ReleaseUrl);
