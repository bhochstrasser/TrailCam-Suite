# TrailCam Organizer (TCO)

Part of [TrailCam Suite](../README.md).

TrailCam Organizer is a lightweight, native C++23 Windows application that restores the chronological order of trail camera recordings by reading the date and time burned into the video image using optical character recognition (OCR).

![TrailCam Organizer scan results](../Documentation/Screenshots/TCO-03-ScanComplete.png)

## Features

- Parallel timestamp recognition using FFmpeg and Tesseract OCR.
- Adjustable timestamp crop region, threshold and OCR preview.
- Reusable camera profiles for different timestamp locations.
- Review scan results before processing, with progress and CSV reports.
- Copy or rename MP4 recordings to `YYYY-MM-DD_HH-MM-SS.mp4` for chronological sorting.
- Overwrite protection for existing destination filenames.
- Local processing without cloud services or subscriptions.

Copy mode preserves the source files and filenames. Rename-in-place mode intentionally changes source filenames without re-encoding video.

## Requirements

- Windows 10 or 11 (x64).
- FFmpeg for frame extraction.
- Tesseract OCR with English language data.

The current implementation expects a readable on-screen timestamp in the `YYYY/MM/DD HH:MM:SS` format. Timestamp crop settings are configurable. See the changelog and user guide for supported capabilities.

## Getting started

Install TrailCam Organizer using the [latest TrailCam Suite release](https://github.com/bhochstrasser/TrailCam-Suite/releases/latest), or build from source using the instructions below. Open **Settings**, configure and test the external tools, and calibrate the timestamp region on a representative recording. Select the source and destination folders, scan the recordings, review the results and process the files.

The organized recordings can then be reviewed and compiled using [TrailCam Editor](../TrailCamEditor/README.md).

## Documentation

- [Illustrated TrailCam Organizer user guide](../Documentation/TCO-User-Guide.md)
- [Installation and upgrades](../Documentation/Installation.md)
- [External dependencies](../DEPENDENCIES.md)
- [Build instructions](../BUILD.md)
- [Changelog](../CHANGELOG.md)
- [All releases](https://github.com/bhochstrasser/TrailCam-Suite/releases)

## License and credits

Released under the [MIT License](../LICENSE).

Copyright © 2026 Bryan Hochstrasser. Designed and developed by Bryan Hochstrasser in collaboration with ChatGPT.
