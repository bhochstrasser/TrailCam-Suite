# Changelog

[Home](README.md)

## 1.0.1 — Maintenance update

Suite installer version: `1.0.1` (file/product version `1.0.1.0`). TrailCam Editor: `1.0.1.0`. TrailCam Organizer remains `1.0.0.0`.

### TrailCam Editor

- Correct the editing timeline when FFprobe confirms that a matching container duration extends more than 250 ms beyond the actual video stream, where stream metadata permits a safe correction.
- Preserve full-recording approvals and safely constrain compatible existing plans, including at compilation preflight. Explicit markers beyond available video still require manual review.
- Cache source timing probes during review and log automatic duration adjustments. Compilation rechecks source metadata and recalculates frame and audio sample counts after corrections.
- Retain the existing short-tail padding tolerance and original-file protection. Session format 2 remains unchanged; existing version 1 and 2 sessions remain supported.
- Individual full-clip finalization continues to copy original files unchanged.

### Installer

- Increment the suite version without changing the installer AppId or installed executable names. TCO is unchanged.

## 1.0.0 — Initial production release (2026-12-08)

Application file and product version: `1.0.0.0`. This is the initial published release.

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
