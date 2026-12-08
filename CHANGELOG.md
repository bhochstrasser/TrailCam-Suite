# Changelog

[Home](README.md)

## 1.0.0 — Initial production baseline (2026-12-08)

Application file and product version: `1.0.0.0`. This records the initial validated baseline, not a claim that the GitHub release has already been published.

### TrailCam Organizer

- Parallel MP4 timestamp OCR with 1, 2, 4 or 8 workers, live progress and time estimates.
- Configurable crop rectangle, threshold, OCR preview and reusable camera profiles.
- Recursive scanning, sortable results, CSV export and operation logs.
- Timestamp-based copying or renaming, optional source-named output subfolder and collision protection.
- Persistent preferences and portable first-run defaults.

### TrailCam Editor

- Embedded 64-bit VLC 3.x playback, timeline scrubbing, approximate frame stepping and keyboard shortcuts.
- Non-destructive arrival/departure trimming, multiple gaps, configurable buffers and approval/exclusion queue.
- `.tce` session persistence, recent sessions, recovery, source fingerprint checks and relinking.
- Batch statistics, CSV reporting and local editing/compilation history.
- Individual clip finalization with H.264 CPU or NVIDIA NVENC encoding (CPU fallback), plus unchanged copies for full clips.
- Direct compilation using H.264, HEVC or AV1 NVENC; one to eight workers; selectable fades and bitrate.
- Output verification, collision protection, cancellation and diagnostic logs; bounded short video-tail padding with warnings.

### Installer and distribution

- Native x64 Inno Setup 7 installer for either application or both.
- Optional desktop shortcuts and `.tce` file association registration.
- Start menu and Installed Apps registration, dependency location advisories and standard uninstall.
- User preferences and history remain outside the application directory.
- MIT license for original project software; separately installed third-party dependencies.

### Validation and limitations

- Full install, upgrade, uninstall, reinstall, file association and preference preservation verified on the development workstation.
- Independent TCO-only and TCE-only installs and missing-dependency behavior verified on a second Windows computer.
- Direct compilation currently requires NVIDIA NVENC; automatic animal detection is not included.
- Full processing on the second computer and a fresh OS validation remain outstanding.
