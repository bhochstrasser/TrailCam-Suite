# TrailCam Suite 2.0.0 — Complete C# / WPF Rewrite

TrailCam Suite 2.0.0 is the new production generation of TrailCam Organizer and TrailCam Editor. Both applications were rebuilt from the ground up in C# and WPF using .NET 11 while preserving the established trail camera workflow. The two applications now share a unified Windows x64 installer and common media tools.

## What's new

### TrailCam Organizer 2.0.0

- Configurable OCR calibration, reusable camera profiles and interactive first-frame crop adjustment.
- Six timestamp-source choices, including OCR, embedded metadata, file timestamps and ordered fallbacks.
- Timestamp comparison, better dependency diagnostics and reviewable scan CSV results.
- Parallel scans, progress and time estimates; safe copy, move and rename with no-overwrite protection.
- Independent built-in automatic recovery of supported malformed camera AVI recordings, including observed 25 and 30 fps variants. Recovered MP4 copies leave originals untouched.

![Organizer settings and camera calibration](Screenshots/TCO-04-Settings.png)

### TrailCam Editor 2.0.0

- Embedded VLC preview, live scrubbing and FFmpeg-assisted frame navigation.
- Non-destructive arrival/departure edits, multi-gap trimming/splitting, review decisions, undo/redo and queue ordering.
- Compatible .tce session persistence, source verification/relinking, backup and recovery; optional Windows .tce file association.
- Individual clip export or direct MP4 compilation; full unedited exports remain byte-identical.
- H.264, HEVC and AV1 compilation using compatible NVIDIA NVENC or CPU software encoding.
- Configurable bitrate, workers, fades, mono/stereo audio and optional CUDA decoding with CPU decode fallback.
- Live encoding, joining and full decode verification progress, optional CUDA verification with CPU fallback, duration diagnostics, MP4 provenance metadata, and grouped compilation history.
- No fixed 35–40 minute target; compile the approved footage at the runtime you choose.

![Editor 2.0.0](Screenshots/TCE-12-DarkMain.png)

### Unified installer and shared tools

- Select Organizer, Editor or both, with shared FFmpeg/FFprobe 9.1, VLC 3.0.24 and a tested Tesseract OCR runtime with English data.
- Online installation verifies selected media archive checksums; offline builds can embed the same pinned archives.
- Self-contained x64 applications, stable production settings paths, and optional first-launch migration of compatible development settings and known legacy history.
- Select installation location, optional shortcuts and .tce association. Protection against overwriting the legacy 1.x installation.
- Light/dark themes, persisted window placement and per-application settings.

![Production installer component selection](Screenshots/Setup-02-Components.png)

## Upgrade guidance

- Windows 10 22H2 (build 19045) or Windows 11 x64.
- Back up original recordings, session files and settings before upgrading.
- Uninstall a separate beta before installing production, retaining its user data. If 1.x occupies the default directory, uninstall it or install 2.0 into a separate empty directory. Setup will not overwrite an unrelated nonempty folder.
- On first launch, accept or decline the offered migration. Legacy registry preferences are not automatically imported, and original data remains in its prior location.
- Open existing sessions from TCE, or register the new .tce association through setup. Older session formats are read with compatible saves and backups when needed.
- Confirm tool paths with Settings → Test dependencies. Review a small batch before using the new release on irreplaceable media.

## Downloads and documentation

Use the [GitHub Releases](https://github.com/bhochstrasser/TrailCam-Suite/releases) page for the installer and matching SHA-256 checksum.

- [Installation and upgrade guide](Installation.md)
- [TrailCam Organizer user guide](TCO-User-Guide.md)
- [TrailCam Editor user guide](TCE-User-Guide.md)
- [Dependencies](../DEPENDENCIES.md)
- [Full changelog](../CHANGELOG.md)

TrailCam Suite is free and open-source software, designed and developed by **Bryan Hochstrasser in collaboration with ChatGPT** and licensed under the [MIT License](../LICENSE). Third-party media tools and runtime components retain their respective licenses.
