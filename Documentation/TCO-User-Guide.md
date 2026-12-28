# TrailCam Organizer (TCO) — 2.0 user guide

[Home](../README.md) · [Installation](Installation.md) · [Dependencies](../DEPENDENCIES.md) · [Editor guide](TCE-User-Guide.md)

TCO gives recordings chronological filenames using the chosen timestamp source. You can review the proposed changes before copying, moving or renaming files. Use a backed-up source and Copy mode for your first batch.

![Organizer main window](Screenshots/TCO-01-Main.png)

## 1. Set up your camera and media tools

Open **Settings...**. Confirm FFmpeg, FFprobe and Tesseract paths. **Use bundled tools** selects the suite's installed tools when complete; **Test dependencies** checks the actual tools and English OCR support. Browse to custom tools if needed, then save.

![Dependency test results](Screenshots/TCO-14-DependencyTest.png)

The main-window status tooltip also exposes dependency details and versions.

![Tool version and path tooltip](Screenshots/TCO-13-DependencyTooltip.png)

### Create or select a camera profile

Select a saved profile in Settings to load its calibration. Give a new profile a descriptive name and use **Save profile** to retain its crop, format and other calibration settings. Select **Save** to apply configuration to the main window. Cancel discards unapplied settings; use **Reload profile** to restore the saved calibration.

![Camera profiles, timestamp source, tool paths and test-video crop](Screenshots/TCO-04-Settings.png)

**Load test video...** displays the first frame of a representative clip. Drag the crop rectangle to isolate the timestamp. Resize with its eight handles, draw a new region, or move the region one pixel with the arrow keys (Shift moves ten). X, Y, Width and Height refer to source-frame pixels. Adjust threshold (0–255) and choose **Preview / Test OCR**.

![Processed timestamp and OCR result](Screenshots/TCO-05-OCRPreview.png)

The default Misstech 1080p calibration is a starting point, not a universal template. Test day/night samples, other resolutions and timestamp formats. Exclude temperature or unrelated text when practical. Reset OCR restores the defaults. Save camera-specific profiles after confirming the recognized date/time.

### Select a timestamp source

| Source | Behavior |
| --- | --- |
| On-screen timestamp (OCR) | Interpret the first-frame timestamp using the selected crop, threshold and format |
| Embedded creation_time | Read available container, then video/audio stream timestamps |
| File modification time | Use filesystem last-write time in Windows local time |
| File creation time | Use filesystem creation time in Windows local time |
| Embedded, then OCR | Try embedded first; use OCR if unavailable or invalid |
| OCR, then embedded | Try OCR first; use embedded if unsuccessful |

For OCR choose or enter the format that matches the camera's actual timestamp, such as `yyyy/MM/dd HH:mm:ss`, `MM/dd/yyyy hh:mm:ss tt` or `yyyy-MM-ddTHH:mm:ss`. Use distinct fields for month and minute; separate variable-width fields and include AM/PM for 12-hour time. Invalid dates and out-of-range clock fields are reported, not guessed.

For embedded dates select Windows local time (historical daylight saving), UTC, fixed UTC offset (minutes), or **As stored (no conversion)**. Local/UTC/fixed-offset conversion requires a source timestamp with explicit timezone information; do not assume an unknown camera offset. Filesystem times may reflect copying rather than recording.

Choose **Compare timestamps** to inspect available OCR, embedded and filesystem results side by side. The comparison doesn't change the originals; inspect disagreements rather than assuming any source is correct.

![Timestamp comparison report](Screenshots/TCO-11-CompareTimestamps.png)

## 2. Select the batch and scan

1. Choose **Source folder**. Enable **Include subfolders** if needed.
2. For copy/move, choose a separate existing **Destination folder** outside the source. Optionally create a source-named destination subfolder. Nested source folders are not individually reproduced.
3. Select 1, 2, 4 or 8 workers. Begin with a modest count and tune for your CPU, NAS and disk.
4. Click **Scan recordings**. Auto-scroll follows incoming results; turn it off to inspect earlier rows. Cancel stops further work.

![Parallel scan with progress and elapsed/remaining time](Screenshots/TCO-02-Scanning.png)

Inspect successful and failed rows, original filename, proposed timestamp name, actual source, raw value, status and notes. Sort using column headers. A timestamp such as `2026/06/01 19:16:07` becomes `2026-06-01_19-16-07.mp4` for an MP4 source. Duplicate planned names are flagged even when the timestamp parses successfully. Correct settings and rescan if results look suspect; changing scan inputs invalidates the prior scan. **Export CSV** retains the scan report.

![Completed scan and review table](Screenshots/TCO-03-ScanComplete.png)

## 3. Process files safely

| Operation | Behavior |
| --- | --- |
| Copy to destination (recommended) | Copy ordinary files without changing original bytes; retain originals |
| Rename in place | Change original filenames, which may break projects referring to the old paths |
| Move to destination | Copy, verify SHA-256, publish without overwrite, then attempt original removal |

Choose the operation and click **Process files...**. Review the confirmation and destination. Only completed, reviewed scan results can be processed. Unexpected changes to source files, collisions and unresolved timestamps are skipped or reported.

![Existing target protection](Screenshots/TCO-12-OverwriteProtection.png)

TCO does not overwrite existing files or invent suffixes to resolve conflicting timestamp names. Test with disposable copies before using Move or Rename. If move deletion fails or cancellation intervenes, both copies may remain. Cancel is not a rollback. Copies preserve ordinary video bytes and timestamps, not necessarily every NTFS alternate stream or access control.

![Completed processing with operation summary](Screenshots/TCO-06-ProcessComplete.png)

Use **Open destination** and **Open operation log** to check final outcomes. The scan CSV and the operation log are separate audit records. If a log has an incomplete START entry, inspect both source and destination before retrying.

## 4. Automatic recovery of supported malformed AVI

Version 2.0 includes a built-in, independently developed recovery path for a specific malformed camera AVI signature (observed 1920×1080 H.264 at 25/30 fps, mono 16 kHz PCM, malformed auxiliary stream descriptors). It is not a general AVI repair tool.

Load a representative AVI in Settings or scan it with your regular profile. TCO automatically detects and extracts supported primary streams into a temporary playable MP4. FFmpeg remuxes and FFprobe validates the recovered media. Unsupported/damaged files may still fail; ordinary AVI/MP4 follow their normal path.

![Supported AVI calibration/recovery](Screenshots/TCO-09-AVIRecovery.png)

For these recovered rows choose **Copy to destination**; TCO produces verified, timestamp-named MP4 copies rather than writing into the AVI. Recovered rows are skipped by Move/Rename. The original AVI is retained, original timestamps remain the source of metadata, and auxiliary streams are not included in the recovered output. Inspect the Note and operation log.

![AVI recovery and copy completion](Screenshots/TCO-10-AVIRecoveryComplete.png)

## 5. Preferences, troubleshooting and next steps

TCO supports light/dark themes and persists windows, paths, profiles and preferences per Windows user. See [installation and migration](Installation.md).

![Organizer light mode](Screenshots/TCO-08-LightMode.png)

| Symptom | Check |
| --- | --- |
| Tool missing or OCR data unavailable | Settings → Test dependencies; select valid tool paths and English tessdata |
| OCR fails or values are wrong | Crop, threshold, first-frame overlay and format; compare timestamps |
| Timestamp conflicts | Review source dates and collisions before rescan; select a new destination if appropriate |
| Destination not allowed | Use an existing accessible folder outside the source tree |
| AVI rejected | Verify FFmpeg/FFprobe and recognized signature; preserve the source for separate recovery |
| Copy/scan slower than expected | Compare worker counts; check disk/NAS load, tool paths and representative files |

Local settings live under `%LOCALAPPDATA%\TrailCamSuite\TCO`; backups of recordings and scan/operation records are your responsibility. Local logs can contain personal paths; inspect before sharing.

![About TCO 2.0.0](Screenshots/TCO-07-About.png)

Once files are organized, load the MP4s into [TrailCam Editor](TCE-User-Guide.md) for chronological review.
