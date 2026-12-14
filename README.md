# TrailCam Suite

**Organize, review and compile trail camera recordings on Windows.**

[![TrailCam Editor in Dark Mode showing a doe and spotted fawn at the birdbath, two retained segments and a manually arranged queue](Documentation/Screenshots/TCE-24-DarkMain-1.0.5.png)](https://www.spryguy.com/public/TCE-Demonstration.mp4)

[▶ Watch TrailCam Editor in action (2:12, MP4)](https://www.spryguy.com/public/TCE-Demonstration.mp4)

To keep this page open, Ctrl+click the demo or use the middle mouse button. On macOS, use Command+click.

TrailCam Suite is a pair of lightweight, native C++23 Windows applications developed by Bryan Hochstrasser in collaboration with ChatGPT. It began with a practical problem: wireless transfers can rename trail camera videos or obscure their original recording order, even when the camera has burned the date and time into the picture.
TrailCam Organizer reads that visible timestamp using optical character recognition (OCR). TrailCam Editor then helps you review the resulting chronological clips, remove unwanted footage without modifying the originals, and produce a single wildlife video.

[Downloads and releases](https://github.com/bhochstrasser/TrailCam-Suite/releases) · [Installation](Documentation/Installation.md) · [Build from source](BUILD.md) · [MIT license](LICENSE)

## Two applications, one workflow

| TrailCam Organizer (TCO) | TrailCam Editor (TCE) |
| --- | --- |
| Read burned-in timestamps from MP4 recordings | Arrange MP4s by filename, by date or manually |
| Configure reusable camera-specific OCR crop profiles | Mark arrival, departure and multiple inactive gaps |
| Scan in parallel, review and export results as CSV | Approve, exclude, trim and split non-destructively |
| Copy or rename to timestamp-based filenames | Save sessions, recover unsaved edits and track history |
| Skip existing destination names instead of overwriting | Finalize individual clips or compile one MP4 directly |

### 1. Organize recordings (optional)

![TCO scan results with timestamp-based filenames](Documentation/Screenshots/TCO-03-ScanComplete.png)

TCO extracts the first video frame with FFmpeg, crops the timestamp region and recognizes the date and time with Tesseract. The filename format is `YYYY-MM-DD_HH-MM-SS.mp4`. You can review the results before writing anything. Copy mode keeps the source recordings intact; rename-in-place mode intentionally changes their filenames.

![TCO enhanced OCR preview and adjustable crop](Documentation/Screenshots/TCO-05-OCRPreview.png)

### 2. Review and edit

[Undo and redo edits](Documentation/TCE-User-Guide.md#undo-and-redo) · [Arrange the batch queue](Documentation/TCE-User-Guide.md#sort-the-batch-queue)

You mark **Departure** when a doe leaves the frame. Twenty seconds later, she returns with her fawns. Choose **Edit > Undo Mark Departure** (**Ctrl+Z**), then mark **Gap start** (**I**) where she left and **Gap end** (**O**) where she returned. You keep both visits and trim the quiet stretch in between.

![Edit menu showing Undo Mark Departure and Redo Manual Order](Documentation/Screenshots/TCE-19-UndoRedo-1.0.5.png)

Sort by filename or date, or switch to **Manual** and drag a group of recordings into place. Save the session to keep that order. **Compile video** follows the queue from top to bottom and skips excluded recordings.

![Manual order with grips on the left and rows 4, 6 and 9 selected](Documentation/Screenshots/TCE-22-ManualOrdering-1.0.5.png)

TCE stores edits separately from your footage. Review clips with embedded VLC playback, step through frames, adjust the activity buffer or switch to [Dark Mode](Documentation/TCE-User-Guide.md#dark-mode).

[Illustrated TCO guide](Documentation/TCO-User-Guide.md) · [Illustrated TCE guide](Documentation/TCE-User-Guide.md)

### 3. Compile a finished video

**New in 1.0.6** — Combine supported MP4s with any filename in one video. For example, you can put `Garden visit.mp4` next to `2026-07-15_11-00-00.mp4` without renaming either clip. [How queue order affects date fades](Documentation/TCE-User-Guide.md#fades-between-recording-dates)

![AV1 compilation settings with three workers and CUDA decoding](Documentation/Screenshots/TCE-13-DarkCompile-1.0.4.png)

Compile approved footage directly from the originals, without first exporting individual edited clips. Choose H.264, HEVC or AV1 via NVIDIA NVENC; select a video bitrate, parallel worker count, P5 (Balanced) or P7 (Maximum Quality) preset, and optional CUDA hardware decoding with automatic CPU decoding fallback. Configure opening, closing and between-date fades, with optional matching audio fades. Output is normalized to 1920 × 1080, 29.97 fps with continuous mono or stereo AAC audio (48 kHz, 192 kbps). Encoding preferences are remembered.

Direct compilation **requires a compatible NVIDIA GPU** and FFmpeg build for NVENC encoding. CUDA fallback applies to decoding only; it does not replace NVENC encoding with CPU encoding. Individual clip finalization supports CPU H.264 encoding or NVENC with CPU fallback.

### 4. Review compilation history

![All sessions with attempt counts and the last successful compilation](Documentation/Screenshots/TCE-14-DarkHistory-1.0.4.png)

Open **Reports > Compilation history...** to review successful, canceled and failed compilation attempts. **All sessions** is available even without a loaded editing session and groups recorded attempts by saved session path. Sort by session, latest attempt, latest status, attempt count or last successful compilation. Double-click a session or select **View attempts...** to inspect any attempt and access its logs, summary, output folder and completed video when available. Switch to **Current session** to see only the loaded session's attempts. Window placement, column widths and scope preferences are remembered. Older logs without a reliable session association appear as separate unlinked entries when sufficient records exist; missing details are not guessed. Human-readable log folders and separate segment diagnostics make troubleshooting easier.

![Individual compilation attempts and selected-attempt details](Documentation/Screenshots/TCE-10-CompileHistory-1.0.3.png)

## Requirements

| Requirement | TCO | TCE |
| --- | :---: | :---: |
| Windows 10/11 x64 | Yes | Yes |
| FFmpeg | Yes | Yes |
| FFprobe (beside FFmpeg) | — | Yes |
| Tesseract OCR with English data | Yes | — |
| VLC 3.x (64-bit) | — | Yes |
| NVIDIA GPU with selected NVENC codec | — | Direct compilation only |

External tools are installed separately. See [dependencies and setup](DEPENDENCIES.md) for download links and checks. No cloud account, subscription or internet connection is required for normal local operation. No Python, .NET or Electron framework is required by the applications.

## Quick start

1. Download the Windows x64 installer from the [latest GitHub release](https://github.com/bhochstrasser/TrailCam-Suite/releases/latest). Alternatively, build it from source.
2. Install either application or both; install the required external tools separately.
3. **Optional** — To organize recordings by the timestamp on the footage, open **Settings** in TCO, test dependencies and calibrate the timestamp crop on a representative recording. Select a source folder and a separate destination folder, then **Scan Files**. Review results before **Process Files**.
4. In TCE, locate VLC and FFmpeg if needed, load the MP4 files and arrange the queue. Approve or exclude each recording. Save a `.tce` session.
5. Choose **Finalize batch** for individual output clips or **Compile video** for one MP4.

## Lightweight by design

The initial release build has approximately 1.8 MiB of combined application executables and an installation footprint of about 8.5 MB, excluding separately installed tools, temporary processing files, recordings and user data.

Example workstation results from the illustrated guides: 93 recordings scanned successfully in 10.5 seconds; with TCE 1.0.2, 78 retained segments compiled into a 27:22.975 video in 2:39.359 using AV1 NVENC at 5 Mbps, P5, CUDA decoding and three workers. The compilation ran at 10.31× real time on an Intel Core i7-10700K / NVIDIA GeForce RTX 4070 SUPER workstation. These are examples, not performance guarantees.

## Current scope and limitations

- TCO supports MP4 footage with a readable timestamp in the `YYYY/MM/DD HH:MM:SS` format. Crop settings are configurable, but other timestamp formats are not yet supported.
- TCE can review, edit and compile supported MP4s with any filename. Recordings from different folders can share a filename or timestamp. **Compile video** follows the batch queue and skips excluded recordings.
- [Fades between recording dates](Documentation/TCE-User-Guide.md#fades-between-recording-dates) depend on the queue order. Calendar uses MP4 creation times or file modification times. Filename order requires a valid `YYYY-MM-DD_HH-MM-SS.mp4` name on every approved clip for these fades. Manual order disables them.
- Direct compilation uses NVIDIA NVENC for video encoding. Optional CUDA hardware decoding falls back to CPU decoding if needed; there is no automatic CPU video encoding or codec fallback for direct compilation. AV1 requires hardware that supports AV1 encoding.
- Editing is manual; automatic animal detection is not included in 1.0.
- Sessions refer to the original files rather than embedding footage. Retain your originals and backups.
- Installer and application startup have been tested on two Windows computers; end-to-end processing on a second computer and a fresh OS installation have not been fully validated.

## Documentation

- [Installation, upgrades and uninstallation](Documentation/Installation.md)
- [TrailCam Organizer user guide](Documentation/TCO-User-Guide.md)
- [TrailCam Editor user guide](Documentation/TCE-User-Guide.md)
- [Dependencies and third-party licenses](DEPENDENCIES.md)
- [Build instructions](BUILD.md)
- [Changelog](CHANGELOG.md)

## TrailCam Suite in Action

TrailCam Suite was developed to solve real-world challenges
encountered while organizing and editing backyard wildlife
recordings.

Visit [Backyard Trail Cam](https://www.youtube.com/@BackyardTrailCam-NC)
on YouTube to see wildlife video compilations and the
practical use case behind these applications.

## License and feedback

TrailCam Suite's original software is distributed under the [MIT License](LICENSE). Third-party tools retain their own licenses. See [DEPENDENCIES.md](DEPENDENCIES.md).

Questions, reproducible bugs and ideas are welcome via [GitHub Issues](https://github.com/bhochstrasser/TrailCam-Suite/issues). Please omit personal paths and recordings from reports unless you intend to share them. Contributions are welcome; support is provided on a best-effort basis.
