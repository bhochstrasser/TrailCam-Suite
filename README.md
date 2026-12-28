![White-tailed doe and fawn](Documentation/Screenshots/TrailCam-Hero.png)

# TrailCam Suite 2.0.0

**Organize your trail camera recordings. Review the action. Compile a finished video.**

TrailCam Suite is a free, open-source Windows desktop suite for working with trail camera footage locally. Version 2.0 is a complete rewrite of both applications in C# and WPF on .NET 11, with a unified x64 installer, shared media tools and a familiar workflow.

[Download from GitHub Releases](https://github.com/bhochstrasser/TrailCam-Suite/releases) · [Installation guide](Documentation/Installation.md) · [What's new in 2.0](Documentation/Release-2.0.0.md)

## TrailCam Organizer (TCO)

Recover the actual recording date and time, give files chronological names and organize a batch for easier review.

![TrailCam Organizer 2.0.0 main window](Documentation/Screenshots/TCO-01-Main.png)

- Recognize on-screen timestamps with Tesseract OCR, or use embedded metadata or filesystem dates.
- Configure reusable camera profiles, crop regions, thresholds, date/time formats and metadata timezone.
- Preview the actual OCR region and compare available timestamp sources before scanning.
- Scan in parallel with 1, 2, 4 or 8 workers, track progress and export CSV results.
- Copy, rename or move reviewed recordings without overwriting existing files.
- Automatically recover supported malformed AVI recordings using an independent C# recovery implementation; recovered MP4 copies preserve the originals.

[Organizer user guide](Documentation/TCO-User-Guide.md)

## TrailCam Editor (TCE)

Review recordings in an embedded VLC player, keep the interesting moments and compile your selected footage in queue order.

![TrailCam Editor 2.0.0 main window](Documentation/Screenshots/TCE-01-Main.png)

- Non-destructive arrival/departure trimming, multiple gaps, edit buffers and review decisions.
- Live scrubbing, second/frame navigation, undo/redo, multi-select and manual queue ordering.
- Save and reopen compatible `.tce` sessions, with source validation, recent sessions and crash recovery.
- Export individual clips or compile a single MP4 directly from approved source intervals.
- H.264, HEVC and AV1 compilation with compatible NVIDIA NVENC or CPU encoding, optional fades and mono/stereo audio.
- Live encoding, joining and verification progress, optional full decode verification with CUDA/CPU fallback, reports and grouped compilation history.

![TrailCam Editor dark theme](Documentation/Screenshots/TCE-12-DarkMain.png)

[Editor user guide](Documentation/TCE-User-Guide.md)

## Getting started

1. Download the Windows x64 installer and matching SHA-256 text file from the release page.
2. Run Setup and choose the Organizer, Editor or both. Install the recommended media tools, or configure your own compatible tools.
3. Open Organizer and calibrate a camera profile with a representative recording; scan and copy the files into a separate folder.
4. Open Editor, select the organized MP4s and review them. Save your session; compile or export when ready.

![Select applications and shared tools](Documentation/Screenshots/Setup-02-Components.png)

Recommended: keep originals backed up and use Copy mode in TCO. TCE retains source recordings and writes output separately. No cloud account, subscription, Python runtime or separate .NET runtime install is required by the self-contained production apps. The online installer needs internet for selected media archive downloads; routine processing is local.

## Requirements

- Windows 10 22H2 (build 19045) or Windows 11, x64.
- Sufficient free disk space for the selected components, recordings and temporary compilation files.
- FFmpeg and FFprobe for media processing; Tesseract with English data for OCR; 64-bit VLC 3.x/LibVLC for Editor playback.
- Optional compatible NVIDIA GPU and driver for NVENC/CUDA acceleration; CPU compilation and verification are available.

## Documentation

| Guide | Contents |
| --- | --- |
| [Installation and upgrades](Documentation/Installation.md) | Installer screens, tool setup, migration, file association and uninstall |
| [Organizer user guide](Documentation/TCO-User-Guide.md) | Camera calibration, scanning, file operations, AVI recovery |
| [Editor user guide](Documentation/TCE-User-Guide.md) | Playback, review, sessions, compilation, exports and history |
| [Dependencies](DEPENDENCIES.md) | Shared media tools, configuration and acknowledgements |
| [Building from source](BUILD.md) | .NET solution, tests and installer builds |
| [2.0.0 release notes](Documentation/Release-2.0.0.md) | Changes, compatibility and upgrading |
| [Changelog](CHANGELOG.md) | Production and development history |

The [GitHub Releases](https://github.com/bhochstrasser/TrailCam-Suite/releases) page contains prior releases. Version 1.x was the original C++ implementation; its documentation is version-specific.

## License and credits

Designed and developed by **Bryan Hochstrasser in collaboration with ChatGPT**.

TrailCam Suite source is licensed under the [MIT License](LICENSE). FFmpeg, FFprobe, VLC/LibVLC, Tesseract and the .NET runtime are separately licensed components. See [Dependencies](DEPENDENCIES.md) and [third-party notices](Installer/THIRD-PARTY-NOTICES.txt).
