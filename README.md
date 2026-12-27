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

## Installation

Download the file for your system from the [releases](https://github.com/chkr1011/mqttMultimeter/releases).

* **Windows**: extract the zip file and start `mqttMultimeter.exe`.
* **Linux**: extract the zip file, run `chmod +x mqttMultimeter` once and start `./mqttMultimeter`.
* **macOS**: open the `.dmg` file and drag the app to _Applications_. The app is not notarized, so macOS blocks the first start. Allow it in _System Settings > Privacy & Security > Open Anyway_.

## Supported MQTT versions

* 5.0.0
* 3.1.1
* 3.1.0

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
