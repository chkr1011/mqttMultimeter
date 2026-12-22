using System;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using MQTTnet;

namespace mqttMultimeter.Common;

/// <summary>
/// The versions the app runs with.
/// </summary>
public sealed record AppVersions(Version App, Version DotNet, Version Avalonia, Version MqttNet, string OperatingSystem)
{
    public static AppVersions Current { get; } = new(
        typeof(Program).Assembly.GetName().Version!,
        Environment.Version,
        typeof(Label).Assembly.GetName().Version!,
        typeof(MqttClient).Assembly.GetName().Version!,
        RuntimeInformation.OSDescription);
}
