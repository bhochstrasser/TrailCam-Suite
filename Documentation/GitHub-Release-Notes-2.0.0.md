# TrailCam Suite 2.0.0 — Complete C# / WPF Rewrite

Version 2.0 is a complete rewrite of TrailCam Organizer and TrailCam Editor in C# and WPF on .NET 11. Both applications are now part of one Windows x64 production suite with a unified installer, shared media tools and the familiar trail camera workflow.

### TrailCam Organizer
- Reusable camera profiles, interactive OCR calibration and timestamp comparison.
- OCR, embedded metadata, filesystem dates and ordered fallback timestamp sources.
- Parallel scanning, CSV reports and safe copy, move and rename operations.
- Automatic recovery of supported malformed trail camera AVI recordings using an independent C# implementation. Verified recovered MP4 copies retain the original AVIs.

### TrailCam Editor
- Embedded VLC preview, live scrubbing and second/frame navigation.
- Non-destructive trim, split and gap editing with activity buffers, undo/redo, multi-select and manual ordering.
- Compatible .tce editing sessions, source validation, recent sessions, backup and crash recovery.
- Individual clip exports or direct H.264, HEVC and AV1 compilation with compatible NVIDIA NVENC or CPU encoding.
- Configurable bitrate, worker count, fades and audio channels; optional CUDA decode with CPU fallback.
- Stage progress, elapsed time and remaining estimates for encoding, joining and verification.
- Optional full decode verification with CUDA/CPU fallback; compilation history and detailed diagnostics.
- Provenance metadata on newly encoded MP4s; unedited full-copy exports remain byte-preserving.

### Installation and usability
- Install either or both applications, with shared FFmpeg/FFprobe 9.1, VLC 3.0.24 and tested Tesseract OCR with English data.
- Self-contained applications; no separate .NET runtime or Python installation needed.
- Online installer verifies the selected media archive checksums; offline packaging also supported.
- Select destination, optional desktop shortcuts and .tce file registration.
- Light and dark themes, persistent preferences, tool tests and optional first-launch migration of compatible development settings and known legacy history.

### Upgrading from earlier versions
- Windows 10 22H2 (build 19045) or Windows 11 x64 is required.
- Back up recordings, .tce sessions and settings first.
- Uninstall a separate beta while retaining its user data. If 1.x occupies the default install folder, uninstall 1.x or choose an empty separate directory. Setup protects existing legacy folders.
- On first launch, choose whether to migrate compatible data; legacy registry settings are not imported.
- Open both applications and verify media tools and session/source paths. Use Windows Open with if another application remains your preferred .tce default.

Download the Windows x64 installer and its matching SHA-256 checksum from the release assets. Check the hash before running setup.

Installation instructions, illustrated user guides, dependencies and build instructions are available in the [TrailCam Suite repository](https://github.com/bhochstrasser/TrailCam-Suite).

Designed and developed by **Bryan Hochstrasser in collaboration with ChatGPT**.

TrailCam Suite source is licensed under the MIT License. Third-party media tools and runtime components retain their own licenses.
