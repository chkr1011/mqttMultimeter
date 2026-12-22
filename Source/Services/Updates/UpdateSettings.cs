using System;
using System.Text.Json.Serialization;

namespace mqttMultimeter.Services.Updates;

public sealed record UpdateSettings
{
    public const string Key = "Updates";

    // GitHub allows only 60 anonymous requests per hour and IP address, which all users
    // behind the same router share.
    public const int MinCheckIntervalHours = 1;
    public const int MaxCheckIntervalHours = 168;

    public bool IsCheckEnabled { get; init; } = true;

    public int CheckIntervalHours { get; init; } = 4;

    // The file can be edited by hand, so the limits also apply here.
    [JsonIgnore]
    public TimeSpan CheckInterval => TimeSpan.FromHours(Math.Clamp(CheckIntervalHours, MinCheckIntervalHours, MaxCheckIntervalHours));
}
