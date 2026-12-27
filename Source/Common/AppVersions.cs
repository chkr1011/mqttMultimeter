using System.Runtime.InteropServices;
using Avalonia.Controls;
using mqttMultimeter.Services.Updates;
using MQTTnet;

namespace mqttMultimeter.Common;

/// <summary>
/// The versions the app runs with. The one of the app is written like the name of its release.
/// </summary>
public sealed record AppVersions(string App, Version DotNet, Version Avalonia, Version MqttNet, string OperatingSystem)
{
    public static AppVersions Current { get; } = new(
        AppUpdateService.GetCurrentVersionDisplay(),
        Environment.Version,
        typeof(Label).Assembly.GetName().Version!,
        typeof(MqttClient).Assembly.GetName().Version!,
        RuntimeInformation.OSDescription);
}
