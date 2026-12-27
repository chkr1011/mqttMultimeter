<p align="center">
<img src="Images/Icons/icon_det_256.png" width="128">
</p>

[![Downloads](https://img.shields.io/github/downloads/chkr1011/mqttMultimeter/total?color=green)](https://github.com/chkr1011/mqttMultimeter/releases)
[![CI](https://github.com/chkr1011/mqttMultimeter/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/chkr1011/mqttMultimeter/actions/workflows/ci.yml)
[![Join the chat at https://gitter.im/MQTTnet/community](https://badges.gitter.im/MQTTnet/community.svg)](https://gitter.im/MQTTnet/community?utm_source=badge&utm_medium=badge&utm_campaign=pr-badge&utm_content=badge)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](https://raw.githubusercontent.com/chkr1011/mqttMultimeter/main/LICENSE)
  
**MQTT Multimeter** alias MQTTnetApp is a cross platform .NET application for MQTT communication testing and analysing.

The protocol implementation is based on the _MQTTnet_ project. The application uses Avalonia for UI rendering and runs on nearly any platform and CPU architecture.

## Features

### General

* Powerful inspection of message data.
* Inspection of raw MQTT messages.
* Publishing of messages.
* Subscribing of messages.
* MQTTv5 features like user properties etc.
* Storage of application state (connections, subscriptions etc.).
* Light and dark theme.

## Supported operating systems

| OS              | x86 | x64 | ARM | ARM64 |
|-----------------|-----|-----|-----|-------|
| Windows         |  x  |  x  |     |   x   |
| Linux           |     |  x  |  x  |   x   |
| macOS           |     |  x  |     |   x   |
| Raspberry Pi OS |     |     |  x  |   x   |

## Supported MQTT versions

* 5.0.0
* 3.1.1
* 3.1.0

## Log

The *Log* page shows two lists: the log of the application, and the log of the MQTT client, which is only recorded on demand.

The application log is also written to `mqttMultimeter.log` in this folder. When it is full, the log continues in `mqttMultimeter_001.log`, `mqttMultimeter_002.log` and so on. The highest number is the newest file, and the oldest files are deleted.

| OS           | Folder                                                                                  |
|--------------|-----------------------------------------------------------------------------------------|
| Windows      | `%USERPROFILE%\mqtt-multimeter\Logs`                                                    |
| Linux, macOS | `~/.config/mqtt-multimeter/Logs` (`$XDG_CONFIG_HOME/mqtt-multimeter/Logs` if it is set) |

### Settings

*Settings* > *Log* sets the level (Debug, Information, Warning, Error) and turns the file on or off. *Apply* takes effect at once and also shows whether the file can be written.

The settings are saved in `State/Logging.json`, next to the `Logs` folder. The file also has the size and number of the log files (`FileSizeLimitBytes`, `RetainedFiles`), the size and refresh interval of the list on the page (`PageEntries`, `PageBufferMs`) and how often dropped messages are summarized (`DropSummaryMs`). Change these while the app is closed.

### Export

The save button of the *Log* page writes the application log, with the versions of the app and its libraries, to a text file for a bug report. The entries of the MQTT client are only added with *Export MQTT client entries too*, as they contain topics and client data. The settings are never part of the export, but error texts may contain topics, host names or file paths.

## Update checks

On startup, mqttMultimeter checks the GitHub Releases API (`api.github.com`) for newer versions. This can be disabled in **Settings** or by setting the environment variable `MQTT_MULTIMETER_DISABLE_UPDATE_CHECK=1` (automatically disabled in Flatpak builds).

## Screenshots

### Inflight Page

<p align="center">
<img src="Images/Screenshots/InflightPage.png">
</p>

### Topic Explorer Page

<p align="center">
<img src="Images/Screenshots/TopicExplorerPage.png">
</p>

The same page in the light theme:

<p align="center">
<img src="Images/Screenshots/TopicExplorerPageLight.png">
</p>

### Connect Page

<p align="center">
<img src="Images/Screenshots/ConnectPage.png">
</p>

### Packet Inspection Page

<p align="center">
<img src="Images/Screenshots/PacketInspectionPage.png">
</p>

### Publish Page

<p align="center">
<img src="Images/Screenshots/PublishPage.png">
</p>

### Subscribe Page

<p align="center">
<img src="Images/Screenshots/SubscribePage.png">
</p>
