# Pulse

**Windows gaming-session manager and performance monitoring tool.**

Pulse helps manage background activity while gaming, with per-game profiles and reversible changes to supported Windows settings. It is not a guaranteed FPS booster: results depend on the game, hardware and workload.

## Features

- Per-game profiles, process inventory and explicit exclusions.
- Smart background monitoring with CPU, GPU and memory indicators.
- Optional CPU Sets, process priority and EcoQoS management.
- FPS and frame-time comparison using compatible PresentMon captures.
- Session cleanup and restoration, local reports, and a system tray interface.

## Download

Download the Windows x64 executable from the repository's Releases section once a release is published. Pulse changes selected system/process settings only as requested through its interface; review your choices before activating gaming or maximum mode. Close the active session before updating.

## Requirements

- Windows x64, .NET Framework 4.8.
- Optional: compatible PresentMon for frame-time measurements.
- PowerShell 7 for building from source.

## Build

```powershell
.\build.ps1
```

The executable is created at `dist/Pulse.exe`. No NuGet dependencies are required.

## Test status

The development roadmap records 218 automated checks; synthetic frame tests do not establish real-world FPS improvement. An elevated PresentMon capture and game-scene FPS improvement have not yet been verified. Test-process crashes were observed in earlier runs, with cause unconfirmed.

Tests can be run with `.\tests\run.ps1` on an idle Windows PC. Do not run while a gaming session is active.

[Русская документация](docs/Guide.ru.txt)

## Feedback

Use GitHub Issues to report bugs or suggest improvements. Do not include personal data or private system logs in reports.
