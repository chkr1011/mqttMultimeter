---
title: Getting Started — Install on Windows, Linux, macOS & Raspberry Pi
description: Download and run mqttMultimeter on Windows, Linux (AppImage or ZIP), macOS, and Raspberry Pi OS. Covers MQTT 5.0/3.1.1 support, local state storage, and OS key store secrets.
---

# Getting Started

mqttMultimeter is a self-contained desktop app built with .NET, MQTTnet, and Avalonia. You do not need to install a .NET runtime separately.

## Supported Platforms

| OS | x86 | x64 | ARM | ARM64 | Format |
|---|---|---|---|---|---|
| Windows | x | x | | x | `.zip` |
| Linux | | x | x | x | `.zip`, `.AppImage` |
| macOS | | x | | x | `.zip` |
| Raspberry Pi OS | | | x | x | `.zip`, `.AppImage` |

Download the latest release from [GitHub Releases](https://github.com/chkr1011/mqttMultimeter/releases).

## Starting on Windows

1. Extract the `.zip` archive to a folder of your choice.
2. Run `mqttMultimeter.exe`.

## Starting on Linux

### Using the AppImage

1. Make the AppImage executable:
   ```bash
   chmod +x ./mqttMultimeter-linux-x64.AppImage
   ```
2. Launch it from your file manager or terminal:
   ```bash
   ./mqttMultimeter-linux-x64.AppImage
   ```

### Using the ZIP archive

1. Extract the `.zip` archive.
2. Add execute permissions to the binary:
   ```bash
   chmod +x ./mqttMultimeter
   ```
3. Launch the app:
   ```bash
   ./mqttMultimeter
   ```

## Starting on macOS

1. Extract the `.zip` archive.
2. Open a terminal and add execute permissions to `mqttMultimeter`:
   ```bash
   chmod +x ./mqttMultimeter
   ```
3. Launch the application:
   ```bash
   ./mqttMultimeter
   ```
4. macOS will show a security warning because the binary is not notarized. Open **System Settings → Privacy & Security** (or **System Preferences → Security & Privacy** on older macOS) and allow `mqttMultimeter` to run.
5. Start `./mqttMultimeter` again as in step 3.
6. macOS will show a confirmation prompt. Click **Open** to launch the application.

## Supported MQTT Versions

- MQTT 5.0 (`5.0.0`)
- MQTT 3.1.1 (`3.1.1`)
- MQTT 3.1 (`3.1.0`)

## Application State & Secrets

Saved connections, publish items, subscriptions, scripts, filter presets, and theme settings are stored locally:

- **Linux / macOS:** `$XDG_CONFIG_HOME/mqtt-multimeter/State` (defaults to `~/.config/mqtt-multimeter/State`)
- **Windows:** `%USERPROFILE%\mqtt-multimeter\State`

Passwords, tokens, inline TLS private keys, and secret WebSocket headers can be saved in the native OS key store (Windows Credential Manager, macOS Keychain, or Linux Secret Service via `libsecret`). They are never written to plaintext JSON files when stored there.

## Update Checks

On startup, mqttMultimeter checks the GitHub Releases API (`api.github.com`) for newer versions and shows a dialog with release notes when an update is available.

You can turn this off in **Settings → Updates** or by setting the environment variable:

```bash
MQTT_MULTIMETER_DISABLE_UPDATE_CHECK=1
```

Automatic update checks are disabled by default in Flatpak builds.
