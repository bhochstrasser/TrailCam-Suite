# TrailCam Editor (TCE)

Part of [TrailCam Suite](../README.md).

TrailCam Editor is a lightweight, native C++23 Windows application for reviewing, editing and compiling trail camera recordings. Editing decisions are stored separately from the source footage; original recordings are never modified.

![TrailCam Editor editing timeline](../Documentation/Screenshots/TCE-02-Trim.png)

## Features

- Embedded VLC playback, timeline scrubbing and approximate frame stepping.
- Non-destructive trimming, splitting, activity buffers and recording exclusion.
- Saved `.tce` sessions, recovery of unsaved edits, editing history and batch statistics.
- Individual clip finalization or direct compilation from approved original recordings.
- H.264, HEVC and AV1 compilation using NVIDIA NVENC, with selectable bitrate, worker count and P5/P7 presets.
- Optional CUDA hardware decoding with automatic CPU decoding fallback.
- Normalized 1920 × 1080, 29.97 fps compilation with mono or stereo AAC audio (48 kHz, 192 kbps) and optional video/audio fades.
- Remembered activity buffer for new and untouched clips; previously edited or reviewed clips retain their saved buffer.
- Persistent encoding preferences, global and current-session compilation history, and diagnostic logs.
- Sortable per-session attempt counts, drill-down into individual attempts, and separate latest-attempt status and last-successful timestamps.

![Global compilation history with sortable attempt counts](../Documentation/Screenshots/TCE-11-AllSessions-1.0.3.png)

## Requirements

- Windows 10 or 11 (x64).
- 64-bit VLC 3.x for embedded playback.
- FFmpeg and FFprobe for media processing and validation.
- A compatible NVIDIA GPU and NVENC-capable FFmpeg build for direct compilation. The selected codec must be supported by the GPU.

CUDA fallback applies to decoding only during direct compilation; NVENC video encoding is still required. Individual clip finalization supports CPU H.264 encoding or NVENC with CPU fallback.

Direct compilation expects chronologically named recordings in the `YYYY-MM-DD_HH-MM-SS.mp4` format with unique approved recording timestamps. Keep the original recordings available when reopening saved sessions.

## Getting started

Install TrailCam Editor using the [latest TrailCam Suite release](https://github.com/bhochstrasser/TrailCam-Suite/releases/latest), or build from source using the instructions below. Open your organized MP4 recordings, review and approve the desired footage, save your session, and select **Compile video** to produce a finished MP4.

## Documentation

- [Illustrated TrailCam Editor user guide](../Documentation/TCE-User-Guide.md)
- [Installation and upgrades](../Documentation/Installation.md)
- [External dependencies](../DEPENDENCIES.md)
- [Build instructions](../BUILD.md)
- [Changelog](../CHANGELOG.md)
- [All releases](https://github.com/bhochstrasser/TrailCam-Suite/releases)

## License and credits

Released under the [MIT License](../LICENSE).

Copyright © 2026 Bryan Hochstrasser. Designed and developed by Bryan Hochstrasser in collaboration with ChatGPT.
