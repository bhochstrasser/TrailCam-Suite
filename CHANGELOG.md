# Changelog

[Home](README.md)

## 1.0.6 — Compile MP4s with any filename

TrailCam Suite 1.0.6 includes TrailCam Editor 1.0.6.0. TrailCam Organizer remains at 1.0.0.0.

- Combine supported MP4s in batch queue order. Different files can share a recording timestamp or have identical names in separate folders.
- Use Calendar order for [date fades](Documentation/TCE-User-Guide.md#fades-between-recording-dates) with mixed filenames. Filename order supports date fades when every approved recording has a valid timestamp name. Manual order disables date fades for the current compile and preserves your preference.
- Reuse dates from the calendar sort while the session stays open. The compile dialog explains the date source or why the option is unavailable.
- Suggest an output name from the recording dates when available. Otherwise use the session name or `TrailCamCompilation.mp4` for an untitled session.

## 1.0.5 — Undo, Redo and batch queue ordering

TrailCam Suite 1.0.5 includes TrailCam Editor 1.0.5.0 and the unchanged TrailCam Organizer 1.0.0.0.

- Undo or redo up to 100 actions across recordings, including marks, gap edits, review decisions and queue changes. The Edit menu and button tooltips name the next action. **Ctrl+Z** now undoes the last action. **Undo approval** still reopens the active recording.
- Sort by filename or MP4 creation date in either direction. Reverse the date order without rescanning files. Use Manual mode to move selected recordings with grips, arrow buttons or **Alt+Up** and **Alt+Down**.
- Hover over any queue entry to see its full filename and review status.
- Save the exact order and sorting method in the session. Direct compilation follows the queue and skips excluded recordings. Approved recordings still need unique timestamp filenames.
- Open older sessions and save in place with automatic backups before upgrades to formats 3 and 4. See [session compatibility](Documentation/TCE-User-Guide.md#session-compatibility) for sharing with 1.0.4.

## 1.0.4 — Dark Mode and multi-select for TrailCam Editor

TrailCam Suite 1.0.4 includes TrailCam Editor 1.0.4.0 and the unchanged TrailCam Organizer 1.0.0.0.

- Select several recordings in the batch queue by dragging, Ctrl+clicking individual rows or Shift+clicking a range. With the queue focused, Ctrl+A selects all. Choose **−** to remove the selection from the session with one confirmation. Original files and output videos stay on disk.
- Switch between Light and Dark with **Edit > Dark Mode**. Light is the default. The editor remembers your choice across restarts.
- Review footage with a charcoal interface, color-coded queue entries and the familiar green and red timeline. The theme does not affect video colors.
- Use the same theme in compilation options, progress indicators, compilation history, statistics, reports and confirmation dialogs.
- Continue using existing sessions, activity buffer preferences, recovery files and compilation history. No conversion or additional runtime dependency is required.

## 1.0.3 — Persistent activity buffer and global compilation history

Suite installer version: `1.0.3` (file/product version `1.0.3.0`). TrailCam Editor: `1.0.3.0`. TrailCam Organizer remains `1.0.0.0`.

### TrailCam Editor

- Remember the last selected activity buffer (0–5 seconds) across clips, sessions and restarts. A fresh profile defaults to two seconds. Previously edited, approved or excluded clips retain their saved buffer; existing approved intervals are not retroactively changed.
- Add global compilation history under Reports > Compilation history, available even with no session loaded. Retain the current-session view.
- Group attempts by recorded full session path; show sortable attempt counts, latest attempt status and last successful compilation separately. Drill down into any session and select individual attempts, then return to the global list without changing the editing session.
- Preserve existing attempt statistics and log, summary, output-folder and video actions. Remember history scope, window placement and per-view column widths.
- Include older or untitled records as separate unlinked entries when the logs contain usable information; do not infer session identity or missing statuses from folder names.
- Preserve session format compatibility, original-file protection and existing direct compilation behavior. No new dependencies or AVI recovery integration.

### Build and installer

- Correct the Debug x64 static C++ runtime to `/MTd`; Release x64 retains `/MT`.
- Update TCE and suite installer version information. Preserve the installer AppId, executable names, file associations and production settings/data locations. TCO is unchanged.

### Validation

- Development tests confirmed grouped history, drill-down, existing session compatibility and buffer inheritance. A 13-recording smoke test compiled 12 retained segments into a 3:18.632 video in 20.938 seconds with AV1 / 5 Mbps / P5, three workers and CUDA decoding (zero retries or CPU fallbacks); the new attempt appeared in history. Performance varies by hardware and footage.

## 1.0.2 — CUDA hardware decoding and enhanced compilation history (2026-12-10)

Suite installer version: `1.0.2` (file/product version `1.0.2.0`). TrailCam Editor: `1.0.2.0`. TrailCam Organizer remains `1.0.0.0`.

### TrailCam Editor

- Add optional CUDA/NVDEC hardware decoding for direct compilation with automatic CPU decoding fallback. Video encoding continues to use the selected NVIDIA NVENC codec.
- Add mono/stereo audio output selection at 48 kHz / 192 kbps AAC, including normalization of source audio and silence for recordings without audio.
- Add NVENC P5 (Balanced) and P7 (Maximum Quality) presets; P5 remains the factory default.
- Remember audio channel, preset and CUDA decoding selections alongside the existing encoding preferences.
- Use human-readable compilation log folder names with session names, timestamps and unique identifiers; move individual segment diagnostics into a `Segments` subfolder.
- Associate compilation attempts with saved sessions and use shared compilation identifiers for logs and successful history snapshots.
- Add a sortable, resizable session compilation history table with persistent window placement and column widths, selected-attempt details, and direct access to log folders, summaries, output folders and completed videos.
- Record successful, canceled and failed attempts, with encoding settings, transitions, decoding statistics and phase timings in reports.
- Add an encoding progress watchdog and more granular diagnostic timings.
- Preserve the existing session file format, original-file protection, output collision protection and direct-from-original compilation workflow. Existing session formats 1 and 2 remain supported.

### Installer

- Update the suite installer and TCE file/product versions without changing the installer AppId, installed executable names or session file association identifiers. TCO is unchanged.

### Validation

- Verify byte-for-byte identical output (SHA-256) for CPU and CUDA decoding on a matched short test, and for one- versus three-worker CUDA compilation across development revisions on a matched 112-segment, 37:35 test.
- Verify stereo AAC output with FFprobe, P7 compilation, cancellation history, preference persistence, history sorting and video playback on the development workstation.
- Complete production compilations using the installed TCE executable: a 27:22.975 video in 2:39.359 (78 CUDA segments), and a 16:29.322 video in 1:36.515 (52 CUDA segments), both at AV1 / 5 Mbps / P5 with three workers and zero CUDA retries or CPU fallbacks. Performance depends on hardware and footage. True stereo source separation and other GPU models have not been validated in these tests.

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
