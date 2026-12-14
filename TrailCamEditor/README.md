# TrailCam Editor (TCE)

Part of [TrailCam Suite](../README.md).

TrailCam Editor is a lightweight, native C++23 Windows application for reviewing, editing and compiling trail camera recordings. Editing decisions are stored separately from the source footage; original recordings are never modified.

[![TrailCam Editor in Dark Mode showing a doe and spotted fawn at the birdbath, two retained segments and a manually arranged queue](../Documentation/Screenshots/TCE-24-DarkMain-1.0.5.png)](https://www.spryguy.com/public/TCE-Demonstration.mp4)

[▶ Watch TrailCam Editor in action (2:12, MP4)](https://www.spryguy.com/public/TCE-Demonstration.mp4)

To keep this page open, Ctrl+click the demo or use the middle mouse button. On macOS, use Command+click.

## Undo and redo

Use **Ctrl+Z** to undo and **Ctrl+Y** or **Ctrl+Shift+Z** to redo. Open **Edit** or hover over the arrow buttons beside **Remove gap** to see the next action. The last 100 actions can include both clip edits and changes to the queue.

![Edit menu showing Undo Mark Departure and Redo Manual Order](../Documentation/Screenshots/TCE-19-UndoRedo-1.0.5.png)

## Batch queue

**New in 1.0.6** — Review, edit and compile supported MP4s with any filename. You can even use two cameras’ recordings with the same name if the files are in different folders.

Click **A** for filename order or the **calendar** for date order. Click the active sort again to reverse it. Hover over a recording to read its full filename and review status.

![Calendar selected with a down arrow and the tooltip “Newest first. Click for oldest first.”](../Documentation/Screenshots/TCE-21-QueueSorting-1.0.5.png)

Choose **Manual** to keep the current order and move recordings yourself. Drag across filenames to select a range, then drag a selected row by its left grip to move the group. The session remembers the order and **Compile video** follows it, skipping excluded recordings.

![Manual order with grips on the left and rows 4, 6 and 9 selected](../Documentation/Screenshots/TCE-22-ManualOrdering-1.0.5.png)

For [fades between recording dates](../Documentation/TCE-User-Guide.md#fades-between-recording-dates), choose Calendar order or sort by filename when all approved clips have timestamp names. Manual order keeps opening and closing fades available and disables date fades.

[Queue controls and selection](../Documentation/TCE-User-Guide.md#sort-the-batch-queue) · [Undo history](../Documentation/TCE-User-Guide.md#undo-and-redo) · [Session compatibility](../Documentation/TCE-User-Guide.md#session-compatibility)

## Dark Mode

Choose **Edit > Dark Mode** to switch themes. Your choice applies to the editor, compilation options, reports and history and persists across restarts. Light Mode is the default.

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

![All sessions with attempt counts and the last successful compilation](../Documentation/Screenshots/TCE-14-DarkHistory-1.0.4.png)

## Requirements

- Windows 10 or 11 (x64).
- 64-bit VLC 3.x for embedded playback.
- FFmpeg and FFprobe for media processing and validation.
- A compatible NVIDIA GPU and NVENC-capable FFmpeg build for direct compilation. The selected codec must be supported by the GPU.

CUDA fallback applies to decoding only during direct compilation; NVENC video encoding is still required. Individual clip finalization supports CPU H.264 encoding or NVENC with CPU fallback.

Keep the original recordings available when reopening saved sessions.

## Getting started

Install TrailCam Editor using the [latest TrailCam Suite release](https://github.com/bhochstrasser/TrailCam-Suite/releases/latest), or build from source using the instructions below. Open your MP4s, arrange the queue, then approve or exclude each recording. Save your session and select **Compile video** to produce a finished MP4.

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
