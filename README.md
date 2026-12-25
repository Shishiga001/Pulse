<div align="center">

  <img src="docs/brand/pulse-banner.png" alt="Pulse — focus on the game" width="100%">

  <h1>Pulse</h1>
  <p><strong>A smarter way to manage your Windows gaming sessions.</strong></p>

  <a href="https://github.com/Shishiga001/Pulse/releases/tag/v1.9.0"><img alt="Download Pulse" src="https://img.shields.io/badge/DOWNLOAD-PULSE%20v1.9.0-BCFA67?style=for-the-badge&logo=github&logoColor=101312"></a>
  <a href="https://github.com/Shishiga001/Pulse/releases"><img alt="Preview release" src="https://img.shields.io/badge/STATUS-PREVIEW-334155?style=for-the-badge"></a>

  <p>
    <img alt="Windows x64" src="https://img.shields.io/badge/Windows-x64-2675BF?style=flat-square&logo=windows&logoColor=white">
    <img alt="C sharp and WPF" src="https://img.shields.io/badge/C%23-WPF-6842B9?style=flat-square">
    <img alt=".NET Framework 4.8" src="https://img.shields.io/badge/.NET%20Framework-4.8-512BD4?style=flat-square">
    <img alt="Portable executable" src="https://img.shields.io/badge/Distribution-portable-30363D?style=flat-square">
  </p>

  <p>
    <a href="#overview">Overview</a> ·
    <a href="#features">Features</a> ·
    <a href="#screenshots">Screenshots</a> ·
    <a href="#download">Download</a> ·
    <a href="#build">Build</a> ·
    <a href="README.ru.md">Русский</a>
  </p>
</div>

---

## Overview

Pulse is a portable Windows utility that helps you focus system resources on the game you are playing. See what competes for CPU, GPU and memory, choose which background processes can be managed, and return to your usual desktop when the session is over.

<div align="center">
  <img src="docs/screenshots/pulse.png" alt="Pulse dashboard with gaming modes and hardware telemetry" width="860">
  <br>
  <sub>Pulse 1.9 · Dashboard and maximum-mode controls</sub>
</div>

> [!NOTE]
> Pulse is a performance-management tool, not a guaranteed FPS booster. Results depend on the game, hardware and workload. The current build is a preview and the interface is in Russian.

## Features

| Capability | What it does |
| :--- | :--- |
| **Smart Background** | Monitors process activity and selectively limits approved background tasks under sustained load. |
| **Hardware monitoring** | Displays CPU, GPU, RAM and VRAM metrics in one window. |
| **Game profiles** | Remembers per-game settings and exceptions for applications that must remain active. |
| **CPU scheduling** | Provides optional process priority, EcoQoS and supported CPU Sets controls. |
| **FPS comparison** | Measures frame-time differences with compatible PresentMon captures; compare the same scene under different settings. |
| **Session management** | Tracks supported changes, restores settings after a session and keeps local reports. |

### Choose how you play

| Mode | Purpose |
| :--- | :--- |
| **Standard** | Use selected reversible gaming-session adjustments. |
| **Smart Background** | Adapt background priority according to the activity of approved processes. |
| **Maximum** | Apply a reviewed selection of more aggressive background and overlay actions. Save your work first. |

## Screenshots

<div align="center">

| Smart Background | FPS analysis |
| :---: | :---: |
| <a href="docs/screenshots/smart.png"><img src="docs/screenshots/smart.png" alt="Per-process performance monitoring" width="420"></a> | <a href="docs/screenshots/auto.png"><img src="docs/screenshots/auto.png" alt="Automatic FPS mode comparison controls" width="420"></a> |
| **Background process selection** | **FPS &amp; CPU cores** |
| <a href="docs/screenshots/components.png"><img src="docs/screenshots/components.png" alt="Background applications and overlay controls" width="420"></a> | <a href="docs/screenshots/fps.png"><img src="docs/screenshots/fps.png" alt="Frame-time comparison and CPU core settings" width="420"></a> |

</div>

Click any screenshot to view it at full size.

## Download

| Package | Platform | Link |
| :--- | :--- | :--- |
| Portable `Pulse.exe` | Windows x64 | [**Version 1.9.0**](https://github.com/Shishiga001/Pulse/releases/tag/v1.9.0) |
| Release history | Windows x64 | [All releases](https://github.com/Shishiga001/Pulse/releases) |

### Getting started

1. Download `Pulse.exe` from the release's **Assets** section.
2. Launch Pulse and choose the game you want to play.
3. Review the background process list, choose a mode and confirm the actions.
4. End the session and allow Pulse to restore settings before exiting or updating.

**Requirements:** Windows x64 with .NET Framework 4.8. A compatible PresentMon installation is optional for frame-time measurements.

> [!WARNING]
> The preview executable is not digitally signed. Maximum mode can close selected applications and unsaved data may be lost. Save your work and review the process list before starting a session.

## Build

The application is written in C# and WPF. A Windows x64 PC with .NET Framework 4.8 and PowerShell 7 is needed to compile it. No NuGet dependencies are required.

```powershell
.\build.ps1
```

The resulting executable is saved as `dist/Pulse.exe`.

<details>
<summary><strong>Testing and known limitations</strong></summary>

- The development roadmap records 218 automated checks, including tests with synthetic frame data and isolated test processes.
- Real-world FPS improvement and elevated PresentMon capture have not yet been verified.
- Earlier test-process crashes were observed; their cause remains unconfirmed.
- Run `.\tests\run.ps1` on an idle Windows PC, not during an active gaming session.

</details>

## Documentation

- [Russian README](README.ru.md)
- [Detailed user guide (Russian)](docs/Guide.ru.txt)
- [Changelog](CHANGELOG.md)
- [Releases](https://github.com/Shishiga001/Pulse/releases)

## Feedback

Found a bug or have an idea? Open an [issue](https://github.com/Shishiga001/Pulse/issues). Include your Pulse and Windows versions, the steps to reproduce the problem, and expected versus actual behavior. Do not share private paths, credentials or sensitive logs.

---

<div align="center">

  <strong>PULSE</strong><br>
  <sub>Monitor · Manage · Restore</sub><br><br>
  <a href="https://github.com/Shishiga001/Pulse">Repository</a> ·
  <a href="https://github.com/Shishiga001/Pulse/releases">Releases</a> ·
  <a href="https://github.com/Shishiga001/Pulse/issues">Issues</a>

  <sub>If Pulse is useful to you, consider leaving a star.</sub>
</div>

