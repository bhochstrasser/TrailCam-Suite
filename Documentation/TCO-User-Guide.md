# TrailCam Organizer (TCO) — user guide

[Home](../README.md) · [Installation](Installation.md) · [Dependencies](../DEPENDENCIES.md) · [Next: TrailCam Editor](TCE-User-Guide.md)

TCO recovers chronological filenames from the timestamp printed in your video. It does not infer the time from filesystem metadata or upload timestamps. Version 1.0 supports `.mp4` recordings with a first-frame timestamp of the form `YYYY/MM/DD HH:MM:SS`.

## 1. Configure the camera and tools

Open **Settings...**. Browse to `ffmpeg.exe` and `tesseract.exe` if necessary and click **Test dependencies**. Tesseract must have the English OCR data installed.

Click **Load test video...** to display the first frame of a representative recording. Drag the yellow rectangle to cover the timestamp only. Resize using its eight handles, move it one pixel with the arrow keys (Shift moves 10 pixels), or enter X, Y, Width and Height directly. Coordinates refer to the source frame, not the scaled preview.

![Camera profile and crop configuration](Screenshots/TCO-04-Settings.png)

Adjust Threshold (0–255) to improve recognition. Choose **Preview / Test OCR** to see the enhanced region and the detected date/time and proposed filename. Repeat with daylight and nighttime clips; verify the result visually. **Restore OCR defaults** restores the default crop and threshold, not a universal camera calibration.

![Successful OCR preview](Screenshots/TCO-05-OCRPreview.png)

The supplied `Misstech 1080p` profile starts at X=980, Y=1000, width=720, height=75, threshold=180. Other cameras or resolutions require their own calibration. Enter a descriptive profile name in the profile field and **Save**; use the profile dropdown on the main window to switch. Existing profiles can be loaded, updated or deleted (at least one must remain). Save changes to apply them.

## 2. Select a batch

![TCO main window](Screenshots/TCO-01-Main.png)

- Select the **Source folder** containing recordings. Enable **Include subfolders** if needed.
- Choose a separate **Destination** for copy mode. The destination must already exist and cannot be inside the selected source tree.
- Choose **Copy to destination** (recommended; original files remain unchanged) or **Rename in place** (changes original filenames, which may break existing projects).
- Enable **Create source-named destination subfolder** to organize a copy batch into a folder named for the selected source folder. Nested source folders are not reproduced individually.
- Select 1, 2, 4 or 8 worker threads. Begin with four and increase if useful.

## 3. Scan and verify

Click **Scan Files**. The table fills as recordings are processed, with progress, elapsed time and estimated time remaining. Cancel if needed; a canceled or failed scan cannot be processed as a completed batch.

![OCR scanning progress](Screenshots/TCO-02-Scanning.png)

Review timestamps, proposed filenames and status. Sort by clicking column headers. Double-click a row to open its original video in the Windows default player. Example: a timestamp `2026/06/01 19:16:07` becomes `2026-06-01_19-16-07.mp4`.

![Completed scan: 93 successes](Screenshots/TCO-03-ScanComplete.png)

The example shows 93 successes in 10.5 seconds on the development workstation. OCR is not infallible: check suspicious dates and times. For failed rows, adjust the crop or threshold and rescan; the application does not invent a timestamp. Changing the active profile or OCR settings invalidates the scan. **Export CSV** saves the scan results independently of later file operations.

## 4. Process files

After review, choose **Process Files...**, read the confirmation and proceed only if the operation and destination are correct. TCO skips OCR failures and existing target names rather than overwriting them. Identical proposed timestamps may represent distinct recordings; inspect any collision before discarding a file. Copy mode uses a temporary file and publishes it without replacing existing outputs.

![Completed copy operation](Screenshots/TCO-06-ProcessComplete.png)

Use **Open destination** to inspect the output and **Open operation log** to review copies, renames, skips or failures. Operation logs live in `%LOCALAPPDATA%\TrailCamOrganizer`; the export CSV is a separate scan report. Cancellation stops further work; it does not undo completed operations. Keep a backup, particularly before using rename-in-place mode.

## 5. Continue to editing

Select the newly named MP4 files in [TrailCam Editor](TCE-User-Guide.md). The sortable filename format puts recordings in chronological order without relying on the transfer timestamps.

## Troubleshooting

| Problem | What to check |
| --- | --- |
| Executable not found | Browse to the actual FFmpeg/Tesseract executables and test dependencies. |
| English OCR data missing | Install `eng` training data in the Tesseract distribution. |
| Unrecognized timestamp | Correct crop/threshold; confirm the first frame has the supported date/time format. |
| Name exists | Inspect the collision; use a different destination or resolve duplicate timestamps manually. |
| Destination error | Select an accessible existing folder outside the source tree. |

![TCO About dialog](Screenshots/TCO-07-About.png)
