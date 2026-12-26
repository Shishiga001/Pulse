<div align="center">

  <img src="docs/brand/pulse-banner.png" alt="Pulse — focus on the game" width="100%">

  <h1>Pulse</h1>
  <p><strong>A smarter way to manage your Windows gaming sessions.</strong></p>

  <a href="https://github.com/Shishiga001/Pulse/releases"><img alt="Download Pulse" src="https://img.shields.io/badge/DOWNLOAD-PULSE-BCFA67?style=for-the-badge&logo=github&logoColor=101312"></a>
  <a href="https://github.com/Shishiga001/Pulse/releases"><img alt="Stable release" src="https://img.shields.io/badge/STATUS-STABLE-334155?style=for-the-badge"></a>

  <p>
    <img alt="Windows x64" src="https://img.shields.io/badge/Windows-x64-2675BF?style=flat-square&logo=windows&logoColor=white">
    <img alt="C sharp and WPF" src="https://img.shields.io/badge/C%23-WPF-6842B9?style=flat-square">
    <img alt=".NET Framework 4.8" src="https://img.shields.io/badge/.NET%20Framework-4.8-512BD4?style=flat-square">
    <a href="LICENSE"><img alt="GPL-3.0 license" src="https://img.shields.io/badge/License-GPL--3.0-BCFA67?style=flat-square"></a>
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

Pulse is a portable Windows utility for optimizing FPS in games. It reduces load from selected background apps, frees resources for your game, and restores supported settings after the session.

<div align="center">
  <img src="docs/screenshots/pulse.png" alt="Pulse dashboard with gaming modes and hardware telemetry" width="860">
  <br>
  <sub>Pulse 2.0.0 · Dashboard and standard-mode controls</sub>
</div>

> [!NOTE]
> Compare average FPS and 1% lows in the same game scene before and after optimization. The interface is in Russian.

## Features

| Capability | What it does |
| :--- | :--- |
| **Smart Background** | Monitors process activity and selectively limits approved background tasks under sustained load. |
| **Hardware monitoring** | Displays CPU, GPU, RAM and VRAM metrics in one window. |
| **Game profiles** | Remembers per-game settings and exceptions for applications that must remain active. |
| **CPU scheduling** | Provides optional process priority, EcoQoS and supported CPU Sets controls. |
| **FPS comparison** | Measures frame-time differences with compatible PresentMon captures; compare the same scene under different settings. |
| **FPS drops** | Inspect frame-time spikes alongside CPU, GPU and memory readings from the same interval. |
| **Session management** | Tracks supported changes, restores settings after a session and keeps local reports. |

### Choose how you play

| Mode | Purpose |
| :--- | :--- |
| **Standard** | Use selected reversible gaming-session adjustments. |
| **Smart Background** | Adapt background priority according to the activity of approved processes. |
| **Maximum** | Apply a reviewed selection of more aggressive background and overlay actions. Save your work first. |

### Frame-time analysis

Record a 60-second run in **FPS и ядра**, then select **Просадки**. Pick a spike to see its frame time, GPU activity and CPU load outside the game. Imported CSV files use only the recorded data. Events that coincide may have different causes.

<div align="center">
  <a href="docs/screenshots/drops.png"><img src="docs/screenshots/drops.png" alt="Pulse frame-time analysis using synthetic data" width="860"></a>
  <br>
  <sub>FPS drop analysis with sample data.</sub>
</div>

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
| Portable `Pulse.exe` | Windows x64 | [**Download from Releases**](https://github.com/Shishiga001/Pulse/releases) |
| Release history | Windows x64 | [All releases](https://github.com/Shishiga001/Pulse/releases) |

### Getting started

1. Open the newest published release and download `Pulse.exe` from **Assets**. When `SHA256SUMS.txt` is available, compare its checksum with `Get-FileHash .\Pulse.exe -Algorithm SHA256`.
2. Launch Pulse and choose the game you want to play.
3. Review the background process list, choose a mode and confirm the actions.
4. End the session and allow Pulse to restore settings before exiting or updating.

**Requirements:** Windows x64 with .NET Framework 4.8. A compatible PresentMon installation is optional for frame-time measurements.

> [!WARNING]
> The executable is not digitally signed. Maximum mode can close selected applications and unsaved data may be lost. Save your work and review the process list before starting a session.

## Build

The application is written in C# and WPF. A Windows x64 PC with .NET Framework 4.8 and PowerShell 7 is needed to compile it. No NuGet dependencies are required.

```powershell
.\build.ps1
```

The resulting executable is saved as `dist/Pulse.exe`.

### Measure the difference

Use the FPS & CPU cores panel to compare two captures of the same game scene: first without Pulse, then with your selected gaming mode. Keep resolution and graphics settings identical. Compare frame times and FPS to learn which configuration works best on your PC.

Run `.\scripts\Verify.ps1` to check the build and calculations with synthetic data. The separate `.\tests\run.ps1` suite launches processes and interacts with windows. Run it only with explicit permission.

## Documentation

- [Russian README](README.ru.md)
- [Detailed user guide (Russian)](docs/Guide.ru.txt)
- [Changelog](CHANGELOG.md)
- [Releases](https://github.com/Shishiga001/Pulse/releases)

## License

Copyright © 2026 Shishiga001. Current source code is licensed under the [GNU General Public License, version 3 only](LICENSE) (GPL-3.0-only). Previously published releases through v2.0.0 retain their original MIT license. Optional external tools such as PresentMon are not bundled and retain their own licenses.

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
