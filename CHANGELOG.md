# Changelog

## Unreleased

- License new versions under GNU GPL v3 (GPL-3.0-only); prior releases through v2.0.0 retain MIT. Include the license and corresponding source link in future release packages.

## 2.0.0

- Open **Просадки** after a 60-second capture in **FPS и ядра** to inspect up to twelve groups of slow frames on a timeline.
- Compare CPU load outside the game, GPU activity, available memory and page reads near a spike. Supported NVIDIA GPUs also report thermal limits.
- Compare FPS, 1% low and P99 at the beginning and end of longer captures. CSV imports stay separate from live sensor readings.
- Review the [Russian guide](https://github.com/Shishiga001/Pulse/blob/main/docs/Guide.ru.txt) for measurement steps and limitations.

Windows x64 and .NET Framework 4.8 are required. The portable application has a Russian interface. Live frame capture uses compatible NVIDIA FrameView PresentMon and may request Windows approval. Close the previous session before updating and save your work before using Maximum mode.

## 1.9.0
- Added Smart Background monitoring with per-process CPU load, GPU and memory indicators.
- Added selective background throttling and per-game candidate rules.
- Retained separate FPS comparison, process protection and reversible session changes.
- Compare FPS and frame times in the same game scene to evaluate the effect of your selected profile.
