# TrailCam Editor (TCE) — user guide

[Home](../README.md) · [Installation](Installation.md) · [Dependencies](../DEPENDENCIES.md) · [Organizer guide](TCO-User-Guide.md)

TCE is a manual, non-destructive editor for reviewing trail camera footage. Edit plans and session files reference originals; TCE never intentionally writes edited video data into the original files. Keep the originals available and backed up.

[Watch the TrailCam Editor demonstration (2:12, MP4)](https://www.spryguy.com/public/TCE-Demonstration.mp4)

## Dark Mode

Choose **Edit > Dark Mode** to switch immediately. Select it again to return to Light Mode. The editor remembers the setting for your Windows account. Opening a different session leaves the theme unchanged.

The queue uses green for full approvals, amber for edited approvals, red for exclusions and neutral text for pending recordings. The selected row keeps a colored stripe. Green timeline sections are retained and red sections are omitted. Changing themes leaves the preview colors, edit points and exported video unchanged.

Windows high contrast takes priority. File and folder pickers may follow Windows appearance settings.

![TrailCam Editor in Dark Mode showing a deer at a birdbath and the reviewed queue](Screenshots/TCE-12-DarkMain-1.0.4.png)

## 1. Configure dependencies and load recordings

A green check beside **VLC folder...** means VLC initialized. A green check beside **FFmpeg folder...** means both executables were found; runtime capabilities are checked later. If either is missing, browse to its installation folder. See [Dependencies](../DEPENDENCIES.md).

Click **Select files...** and choose MP4 recordings (Shift-click for a range, Ctrl-click for individual files). Files are sorted by filename, so organize them first with TCO for chronological playback. Choose a separate **Output folder...** for individual clip exports.

![Editor main window with video and queue](Screenshots/TCE-01-Main.png)

Use **+** to add recordings while keeping existing editing plans. Duplicate paths are skipped.

### Select and remove recordings

| Gesture in the batch queue | Result |
| --- | --- |
| Click a row | Load that recording for editing |
| Drag across rows | Select a continuous range |
| Ctrl+click | Add or remove an individual row from the selection |
| Shift+click | Extend the selection from the anchor to the clicked row |
| Ctrl+A | Select all recordings while the queue has focus |

Click row 7, then hold **Ctrl** and click rows 1, 2 and 4. The heading shows **4 selected**. The `>` marker on row 7 identifies the active recording. Editing buttons and shortcuts affect only that recording.

![Batch queue with rows 1, 2, 4 and 7 selected and row 7 active](Screenshots/TCE-17-MultiSelect-1.0.4.png)

Press **−** to review the selection. The dialog counts the edited clip (row 2) and the full clip (row 7) as **Approved**. Row 4 is **Excluded** and row 1 is **Pending**.

![Remove recordings dialog showing two approved, one excluded and one pending, with No focused](Screenshots/TCE-18-BulkRemove-1.0.4.png)

**No** is the default and keeps the queue unchanged. **Yes** removes the selected recordings and their editing plans from the session. Originals and exported videos stay on disk. To keep a recording in the queue but omit it from output, use **Exclude** instead.

If the active recording is removed, the editor opens the next remaining recording or the last remaining one. Removing every recording starts an empty untitled session and discards unsaved edits. Save a copy first if you want to preserve those edits. The previously saved session file remains on disk.

Starting with TCE 1.0.1, FFprobe checks for recordings whose container duration extends more than 250 ms beyond available video. When metadata supports a safe correction, the timeline ends at the actual video endpoint; compatible approvals are preserved. Explicit editing markers beyond that endpoint require review. Automatic changes made during review are logged in `%LOCALAPPDATA%\TrailCamEditor\DurationAdjustments.log`. Save the session to retain corrections.

## 2. Trim and split

Set the activity **Buffer** (0–5 seconds, factory default 2). Starting in TCE 1.0.3, the last successfully selected value becomes the default for new and untouched pending clips and is remembered across sessions and restarts. Previously edited, approved or excluded clips keep their own saved buffer; revisiting them does not change the global preference. Visiting an untouched clip can update its saved plan to the current default and mark the session as changed. Save the session as usual. Navigate with the timeline, the one-second seek buttons or approximate frame-step controls. Pause to inspect the frame before marking.

- **Arrival (A):** set where activity begins; keep the selected buffer before it.
- **Departure (D):** set where activity ends; retain the selected buffer after it.
- **Gap start (I)** and **Gap end (O):** mark an unwanted interval between activity. The buffer is kept on either side; very short gaps may not remove any footage.
- **New gap (G):** begin another gap; select an existing gap to change its boundaries or use **Remove gap**. **Reset changes** restores the full recording.

![Nighttime deer recording with a trimmed timeline](Screenshots/TCE-02-Trim.png)

Green timeline regions are retained; the darker regions are omitted. The colored markers identify boundaries. Multiple gaps allow one source clip to yield several retained intervals.

![Split recording with an internal omitted interval](Screenshots/TCE-03-Split.png)

## 3. Review the queue

Use **Accept & next** to approve the current plan, or **Exclude & next** to omit the recording from output. Both advance to the next recording when available. Exclusion never deletes the source. **Undo approval** returns the selected recording to pending while preserving its draft plan.

![Reviewed queue with mixed decisions](Screenshots/TCE-04-ReviewedQueue.png)

| Queue marker | Meaning |
| --- | --- |
| `o` | Pending |
| `+` | Approved full recording |
| `~` | Approved edited recording |
| `X` | Excluded |
| `[H]` | Filename, size and last-write time match prior history (not a content hash) |

Review all files before finalizing or compiling. **Batch statistics** reports approvals, retained runtime, omitted footage, review time and historical finalization figures. The 35–40-minute target is a reference, not an enforced output limit.

![Batch statistics example](Screenshots/TCE-05-Statistics.png)

## 4. Save and resume sessions

Use **Save session** (Ctrl+S) to store a `.tce` file. **File > Save session as** saves a separate copy. Open via **Open session**, recent sessions, or double-click a registered `.tce` file. The session format stores paths, source fingerprints, edit plans and relevant settings, not the footage itself. It checks source file size and last-write timestamps; when files move, relink to matching originals. Sessions with missing or changed originals cannot be resumed until verified.

Version 1 and 2 session formats are supported; new saves use format 2.

Unsaved changes are periodically snapshotted for recovery while a session is active. If TCE detects a recovery snapshot at startup, it can offer recovery or discard; recovery does not overwrite the named project. Save manually as well. Only one instance can own the recovery lock. Local successful-run history warns about previously reviewed sources without automatically skipping them.

## Choosing an export method

| What you want | Command | Filename requirement |
| --- | --- | --- |
| Trim a screen recording or export individual clips | **Finalize batch** | The MP4 can keep its original name. |
| Combine approved segments into one chronological video with optional fades | **Compile video** | Each approved MP4 needs a unique `YYYY-MM-DD_HH-MM-SS.mp4` timestamp name. |

For example, the demonstration above was trimmed in TrailCam Editor. To remove a recording overlay at either end, set **Buffer** to **0 s**, mark the first and last moments to keep with **A** and **D**, then press **Enter** to approve the clip. Choose a separate output folder and select **Finalize batch**. Restore your usual buffer afterward because the editor remembers it.

## 5. Finalize individual clips (optional)

Choose an output folder separate from the sources. Select **NVENC + CPU fallback** or **CPU only**, worker count (1, 2 or 4) and match-source, fixed or custom bitrate. Click **Finalize batch** after reviewing all recordings.

Full approved recordings are copied unchanged. Trimmed or split segments are encoded as H.264 using the selected encoder; existing output names are never overwritten. Excluded recordings produce no files. Edited clips get descriptive suffixes. Finalization is useful for sharing individual recordings or using a separate video editor. It is **not** required before direct compilation.

## 6. Compile one finished video

After approving or excluding each recording, choose **Compile video...**. Direct compilation reads original recordings according to the approved editing plans. Approved filenames must match `YYYY-MM-DD_HH-MM-SS.mp4` and be unique. Select a new `.mp4` file in an existing folder separate from original recordings.

![AV1 compilation settings with three workers and CUDA decoding](Screenshots/TCE-13-DarkCompile-1.0.4.png)

| Option | Behavior |
| --- | --- |
| H.264 / HEVC / AV1 | Selected NVIDIA NVENC encoder; requires compatible GPU and driver |
| Default video bitrate | 6 / 4 / 3 Mbps respectively (average targets, not exact output sizes) |
| Workers | 1–8, default 4; lower counts may improve efficiency or leave more CPU resources available |
| Audio channels | Mono (1 channel) or Stereo (2 channels); mono is the factory default |
| NVENC preset | P5 (Balanced, factory default) or P7 (Maximum Quality); actual quality and speed depend on footage and hardware |
| CUDA hardware decoding (CPU fallback) | Optional NVIDIA hardware decoding; retries with CPU decoding if the CUDA attempt fails. Initially disabled. NVENC video encoding remains required. |
| Opening / closing fades | Optional fade from / to black |
| Between-date transitions | Optional fade through black between consecutive recording dates |
| Matching audio fades | Apply audio fades to selected video transitions |
| Fade duration | 0.5, 1, 1.5, 2, 3 or 5 seconds per side; shortened for very short segments |

Compilation preferences are remembered, including CUDA decoding, audio channels and the NVENC preset. Output is 1920 × 1080, 29.97 fps, 8-bit YUV 4:2:0, with mono or stereo AAC at 48 kHz / 192 kbps. Clips are scaled and padded to fit without stretching. Audio is normalized to the selected channel layout, and missing audio is replaced by silence. Stereo output does not create genuine stereo information from a mono source. Temporary normalized segments are joined by video stream copy, with a continuous AAC audio encode. No separately finalized clips are needed.

CUDA decoding can reduce CPU load. More workers do not necessarily improve performance; start with a modest count and benchmark on your system. On the development workstation (Intel Core i7-10700K and NVIDIA GeForce RTX 4070 SUPER), three CUDA workers gave the fastest tested short-session compilation, while one worker used less CPU in observed snapshots and was suitable for background processing. This is not a universal recommendation for all hardware.

![Active compilation with a blue progress bar](Screenshots/TCE-15-DarkCompiling-1.0.4.png)

The application checks source fingerprints, stream metadata and output frame counts before publishing. Small discrepancies between the VLC/container duration and actual video duration may be handled with a short last-frame hold (up to approximately 250 ms before frame rounding) and logged. Since TCE 1.0.1, compatible older plans can also be shortened automatically during compilation preflight; corrections are logged in `duration-warnings.txt` and applied to the live session after successful compilation.

Explicit markers beyond the available footage or ambiguous metadata still require manual review. Save the corrected session. Direct compilation requires an NVENC-capable FFmpeg build and supported hardware. CUDA fallback is for decoding only; there is no automatic CPU video encoding or codec fallback for direct compilation.

![Successful TCE 1.0.2 compilation report](Screenshots/TCE-08-CompileComplete.png)

Production example: 78 retained segments, five excluded recordings, AV1 at 5 Mbps, P5, three workers, CUDA decoding and mono audio. The 27:22.975 video compiled in 2:39.359, with a reported output size of 1.106849 GB (10.31× real time) and zero CUDA retries or CPU fallbacks. Actual speed and size depend on the inputs and hardware.

## 7. Cancellation, logs and storage

Compilation and individual finalization use temporary staging folders in the destination location. Allow extra free disk space for temporary files and the final output. Cancel before publication; temporary files from canceled jobs are removed when possible. Failures can retain staging files for diagnosis. If individual finalization fails during publication, some new clips may already have been published; consult the report. Existing files are not overwritten by normal output publication.

Use the Reports menu to inspect compilation/finalization reports, export batch statistics or open log/history folders as appropriate. Logs and history are local under `%LOCALAPPDATA%\TrailCamEditor` and can include personal source/output paths. Review before sharing.

### Compilation history (TCE 1.0.3 and later)

Select **Reports > Compilation history...**. Choose **All sessions** to browse the catalog, even without a loaded session, or **Current session** to see only attempts for the loaded saved session. The global view displays one row per recorded session path, including the latest attempt, its status, the total number of attempts (including canceled and failed runs), and the last successful compilation. A canceled latest attempt does not hide an earlier success.

![All sessions with attempt counts and the last successful compilation](Screenshots/TCE-14-DarkHistory-1.0.4.png)

Double-click a session row or choose **View attempts...** to drill down. Select any attempt to inspect its output path, encoding settings, audio format, fades, runtime, frame count, decoding statistics, phase timings and recorded summary, as available. **Back to all sessions** returns to the group list without opening another editing session. Double-clicking an individual attempt opens its log folder. Click column headings to sort; the dialog remembers its window placement, per-view column widths and selected scope.

![Current-session compilation attempts, with selected attempt details and log actions](Screenshots/TCE-10-CompileHistory-1.0.3.png)

The catalog uses recorded full session paths (case-insensitive); moving or renaming a session may separate its earlier attempts. Older or untitled logs without a reliable association are displayed individually as **Unlinked** where a recognizable settings or summary file exists. Unknown dates or statuses are not invented. Logs without those files remain accessible using the compilation logs folder command.

| Action | Behavior |
| --- | --- |
| Open log folder | Open the selected attempt's diagnostic folder |
| View summary | Open its recorded summary report |
| Open output folder | Open the destination folder when available |
| Play video | Open the completed output using the registered video player when available |

New compilation logs are organized under `%LOCALAPPDATA%\TrailCamEditor\CompileLogs` in uniquely named folders containing the session name and compilation start timestamp. Each run has its own folder; successful runs also have a corresponding session snapshot under `CompileHistory`.

Compilation-level diagnostics include `settings.txt`, `plan.tsv`, `summary.txt` and, when applicable, `duration-warnings.txt`. Individual segment commands, encoder logs and validation diagnostics are placed in the `Segments` subfolder. The encoding progress watchdog helps stop stalled encoding processes; consult the summary and segment logs if a run fails.

## Keyboard shortcuts

| Action | Shortcut |
| --- | --- |
| Select all rows with queue focus | Ctrl+A |
| Play / pause | Space |
| Mute | M |
| Seek one second | Left / Right |
| Approximate previous / next frame | Comma / Period |
| Previous / next recording | Ctrl+Left / Ctrl+Right |
| Arrival / departure | A / D |
| Gap start / end / new gap | I / O / G |
| Reset edits | R |
| Accept / exclude | Enter / X |
| Undo approval | Ctrl+Z |
| New / open / save session | Ctrl+N / Ctrl+O / Ctrl+S |
| Save session as | Ctrl+Shift+S |

## Troubleshooting

- **VLC missing or incompatible:** choose the installation folder of 64-bit VLC 3.x; restart when changing an active installation.
- **FFmpeg missing:** select the folder containing both executable files.
- **NVENC fails:** check GPU and driver, encoder support, worker limits and FFmpeg build. Choose a supported codec or fewer workers. CPU-only individual finalization is available; direct compilation is NVENC only.
- **CUDA decoding fails or retries:** inspect the selected compilation's logs. TCE can retry with CPU decoding; disable CUDA or reduce workers if necessary. A compatible NVENC encoder is still required.
- **Source duration mismatch:** confirm FFprobe is available and reopen the clip. TCE 1.0.1 and later can automatically omit a confirmed non-video tail in compatible plans. If a warning remains, inspect and adjust explicit markers or retained boundaries to actual video as necessary.
- **Output already exists:** choose a new filename or folder; never assume it will overwrite a previous output.

![TrailCam Editor 1.0.4.0 version and detected media tools](Screenshots/TCE-16-DarkAbout-1.0.4.png)
