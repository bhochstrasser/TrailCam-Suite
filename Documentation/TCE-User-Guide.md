# TrailCam Editor (TCE) — user guide

[Home](../README.md) · [Installation](Installation.md) · [Dependencies](../DEPENDENCIES.md) · [Organizer guide](TCO-User-Guide.md)

TCE is a manual, non-destructive editor for reviewing trail camera footage. Edit plans and session files reference originals; TCE never intentionally writes edited video data into the original files. Keep the originals available and backed up.

[Watch the TrailCam Editor demonstration (2:12, MP4)](https://www.spryguy.com/public/TCE-Demonstration.mp4)

To keep this page open, Ctrl+click the demo or use the middle mouse button. On macOS, use Command+click.

## Dark Mode

Choose **Edit > Dark Mode** to switch immediately. Select it again to return to Light Mode. The editor remembers the setting for your Windows account. Opening a different session leaves the theme unchanged.

The queue uses green for full approvals, amber for edited approvals, red for exclusions and neutral text for pending recordings. The selected row keeps a colored stripe. Green timeline sections are retained and red sections are omitted. Changing themes leaves the preview colors, edit points and exported video unchanged.

Windows high contrast takes priority. File and folder pickers may follow Windows appearance settings.

![TrailCam Editor in Dark Mode showing a doe and spotted fawn at the birdbath, two retained segments and a manually arranged queue](Screenshots/TCE-24-DarkMain-1.0.5.png)

## 1. Configure dependencies and load recordings

A green check beside **VLC folder...** means VLC initialized. A green check beside **FFmpeg folder...** means both executables were found; runtime capabilities are checked later. If either is missing, browse to its installation folder. See [Dependencies](../DEPENDENCIES.md).

Click **Select files...** and choose supported MP4 recordings. You can mix camera filenames, descriptive names and timestamped filenames in the same session. Use Shift+click for a range or Ctrl+click for individual files. Choose a separate **Output folder...** for individual clip exports.

### Sort the batch queue

Use the buttons above the queue. The highlighted button shows the active mode. A triangle points up for ascending order and down for descending order.

| Button | When switching to this mode | Click again |
| --- | --- | --- |
| **A** | Filename, A to Z | Toggle between Z to A and A to Z |
| **Calendar** | Oldest first | Toggle between newest first and oldest first |
| **Manual** (circle with a slash) | Keep the current order and show drag grips | Stay in Manual mode |

A new queue starts in **A to Z** order, so clicking **A** immediately switches to **Z to A**. For recordings named by TrailCam Organizer, **A to Z** follows the timestamp printed on the footage.

The calendar uses the MP4 creation time and falls back to the file’s last modified time. Filenames break ties. Processing a file can make these dates differ from the camera timestamp. Click the active calendar again to reverse the queue without rescanning the files.

![Calendar selected with a down arrow and the tooltip “Newest first. Click for oldest first.”](Screenshots/TCE-21-QueueSorting-1.0.5.png)

Use **+** to add recordings. TCE skips duplicate paths and keeps existing edits. Added recordings follow the active sort direction or go to the end in Manual mode.

### Move recordings manually

1. Click the **circle with a slash** to switch to Manual mode.
2. Select one or more rows. Drag across **filenames** to select a range, or use Ctrl+click to select separate rows.
3. Drag a selected row by the **grip on its left edge** to move the group. Press **Esc** during the drag to cancel. For smaller moves, use the up and down buttons or press **Alt+Up** or **Alt+Down** with the queue focused.

![Manual order with grips on the left and rows 4, 6 and 9 selected](Screenshots/TCE-22-ManualOrdering-1.0.5.png)

The example shows rows 4, 6 and 9 selected. Dragging a selected grip moves the three recordings together in their existing relative order. The active recording, selection and review decisions follow the files when the queue changes. Use **Ctrl+Z** to undo a move or sort.

### Read a long filename

Hover over a filename to see its full name, extension and review status without changing the active recording. Here, row 4 stays selected while the tooltip shows the pending recording on row 10.

![Row 10 tooltip wrapping the full MP4 filename above the Pending status](Screenshots/TCE-23-QueueTooltip-1.0.5.png)

Hover over a grip for dragging instructions or the empty space below the last recording for selection help.

### Select and remove recordings

| Gesture in the batch queue | Result |
| --- | --- |
| Click a row | Load that recording for editing |
| Drag across filenames | Select a continuous range |
| Ctrl+click | Add or remove an individual row from the selection |
| Shift+click | Extend the selection from the anchor to the clicked row |
| Ctrl+A | Select all recordings while the queue has focus |

Click row 7, then hold **Ctrl** and click rows 1, 2 and 4. The heading shows **4 selected**. The `>` marker on row 7 identifies the active recording. Editing buttons and shortcuts affect only that recording.

![Batch queue with rows 1, 2, 4 and 7 selected and row 7 active](Screenshots/TCE-17-MultiSelect-1.0.4.png)

Press **−** to review the selection. The dialog counts the edited clip (row 2) and the full clip (row 7) as **Approved**. Row 4 is **Excluded** and row 1 is **Pending**.

![Remove recordings dialog showing two approved, one excluded and one pending, with No focused](Screenshots/TCE-18-BulkRemove-1.0.4.png)

**No** is the default and keeps the queue unchanged. **Yes** removes the selected recordings and their editing plans from the session. **Undo cannot restore removed recordings.** Originals and exported videos stay on disk. To keep a recording in the queue but omit it from output, use **Exclude** instead.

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

### Undo and redo

Press **Ctrl+Z** to undo the last action, even if you have moved to another recording. Press **Ctrl+Y** or **Ctrl+Shift+Z** to redo it. The **Edit** menu names both actions. In the screenshot, **Undo Mark Departure** removes the last departure mark. **Redo Manual Order** would switch the queue back to Manual mode.

![Edit menu showing Undo Mark Departure and Redo Manual Order](Screenshots/TCE-19-UndoRedo-1.0.5.png)

Hover over **Undo** or **Redo** beside **Remove gap** to see the action and shortcut.

![Undo button beside Remove gap with the tooltip Undo Mark Departure (Ctrl+Z)](Screenshots/TCE-20-UndoTooltip-1.0.5.png)

#### Turn a departure into a gap

Suppose you press **D** when a doe leaves the frame. A little later, she returns with her fawns. You want to keep both visits.

1. Check that **Edit** shows **Undo Mark Departure** and press **Ctrl+Z** to remove the departure mark.
2. Return to the moment the doe left. If you already have a gap selected, press **G** for **New gap** so you keep the existing one.
3. Press **I** for **Gap start**. Move to the moment the doe returns and press **O** for **Gap end**.
4. Check the timeline. Both visits should be green. The buffer keeps a little footage on each side of the gap. If the pause is short, reduce the buffer to trim more of it.

Starting the new gap clears Redo. If you only need to move a departure, go to the new position and press **D** again.

TCE keeps up to **100 actions** across the open session. These include arrival and departure marks, gap changes, resets, buffer adjustments, approvals, exclusions, reopening a recording, sorts and manual moves.

- Saving keeps the current history available. Starting, opening or recovering a session clears it. The saved file contains your edits and queue order.
- Adding or removing recordings clears Redo and prior queue-order changes from the history. You can still undo edits to remaining clips. Adding and removing files cannot be undone.

## 3. Review the queue

Use **Accept & next** to approve the current plan, or **Exclude & next** to omit the recording from output. Both advance to the next recording when available. Exclusion never deletes the source. **Undo approval** reopens the active recording as pending and preserves its draft plan. Use it when you want to revisit that recording regardless of which action came last.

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

Press **Ctrl+S** or choose **File > Save session** to update the current `.tce` file. Untitled and recovered sessions need a filename. **File > Save session as...** (**Ctrl+Shift+S**) lets you save a separate copy. An asterisk in the title bar indicates unsaved changes.

Use **Open session**, recent sessions or a registered `.tce` file to resume. TCE restores the exact queue order, sort mode and direction, editing decisions and relevant settings. Keep the original footage available. TCE checks file sizes and last-write times. If files move, relink them to matching originals before resuming.

### Session compatibility

TCE 1.0.6 uses the same session formats as 1.0.5 and reads formats 1 through 4. A new file uses the lowest format that can store your queue order.

| Queue order | New file format | Opens in TCE 1.0.4 |
| --- | --- | --- |
| Filename A to Z | 2 | Yes |
| Oldest first or Manual | 3 | No |
| Filename Z to A or newest first | 4 | No |

When an in-place save upgrades a session to format 3 or 4, TCE first backs up the last saved version beside the original. For example, upgrading a format 2 file named `June.tce` creates `June-v2-backup.tce`. If that name already exists, TCE adds a number. Your work continues in `June.tce`. Later saves keep the upgraded format even if you change the sort back.

If TCE cannot create the backup or detects an external change to the session, it stops the save. Use **Save session as...** with a fresh name. To make a copy for 1.0.4, switch to **Filename A to Z** first and save under a new name.

Unsaved changes are periodically snapshotted for recovery while a session is active. If TCE detects a recovery snapshot at startup, it can offer recovery or discard; recovery does not overwrite the named project. Save manually as well. Only one instance can own the recovery lock. Local successful-run history warns about previously reviewed sources without automatically skipping them.

## Choosing an export method

| What you want | Command | Filename requirement |
| --- | --- | --- |
| Trim a screen recording or export individual clips | **Finalize batch** | The MP4 can keep its original name. |
| Combine approved segments in queue order with optional fades | **Compile video** | Any supported MP4 filename works. Different folders can contain clips with the same name. |

For example, the demonstration above was trimmed in TrailCam Editor. To remove a recording overlay at either end, set **Buffer** to **0 s**, mark the first and last moments to keep with **A** and **D**, then press **Enter** to approve the clip. Choose a separate output folder and select **Finalize batch**. Restore your usual buffer afterward because the editor remembers it.

## 5. Finalize individual clips (optional)

Choose an output folder separate from the sources. Select **NVENC + CPU fallback** or **CPU only**, worker count (1, 2 or 4) and match-source, fixed or custom bitrate. Click **Finalize batch** after reviewing all recordings.

Full approved recordings are copied unchanged. Trimmed or split segments are encoded as H.264 using the selected encoder; existing output names are never overwritten. Excluded recordings produce no files. Edited clips get descriptive suffixes. Finalization is useful for sharing individual recordings or using a separate video editor. It is **not** required before direct compilation.

## 6. Compile one finished video

After approving or excluding each recording, choose **Compile video...**. TCE works down the visible queue, skips excluded recordings and keeps each recording’s retained segments in playback order. You can mix timestamped recordings with files such as `Garden visit.mp4` and `Fawn's return (trimmed).mp4`. Different source files may share a timestamp or filename. Each source path can appear only once.

Choose a new `.mp4` file in an existing folder separate from the original recordings. When all approved recordings have known dates, TCE suggests a single date or the earliest and latest dates. Calendar order uses local calendar days. Filename and Manual order use dates from valid timestamped names. If any approved date is unknown, a saved session such as `Summer Highlights.tce` suggests `Summer Highlights.mp4`. An untitled session suggests `TrailCamCompilation.mp4`. You can edit the suggestion.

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
| [Between-date transitions](#fades-between-recording-dates) | Fade through black when adjacent approved recordings have different dates |
| Matching audio fades | Apply audio fades to selected video transitions |
| Fade duration | 0.5, 1, 1.5, 2, 3 or 5 seconds per side; shortened for very short segments |

### Fades between recording dates

**Fade through black between recording dates** applies only when the day changes from one approved recording to the next. Excluded recordings do not affect this decision. Gaps within one recording never trigger a date fade.

| Queue order | When date fades are available |
| --- | --- |
| Calendar, oldest or newest first | TCE uses the MP4 creation time for each approved clip, falling back to the file’s last modified time. It groups the timestamps by day in your local time zone. Each approved clip needs a usable date. |
| Filename, A to Z or Z to A | Every approved filename must contain a valid date and time in the exact format `YYYY-MM-DD_HH-MM-SS.mp4`. Matching timestamps are allowed. |
| Manual | Date fades are off, even when the filenames contain dates. |

For example, if two July 15 clips are followed by a July 16 clip, only the second join fades. Reversing the queue moves that fade to the first join. If a camera’s visible timestamp differs from the file metadata, use filename order with recordings named by TrailCam Organizer to follow the camera date.

When date fades are unavailable, TCE clears and disables the checkbox for that compile. The note in the dialog explains why. Opening, closing and matching audio fades remain available. TCE restores your date-fade preference the next time the queue qualifies.

### Encoding and output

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
| Undo the last action | Ctrl+Z |
| Redo | Ctrl+Y or Ctrl+Shift+Z |
| Move selected rows in Manual mode with queue focus | Alt+Up / Alt+Down |
| Cancel a manual drag | Esc |
| New / open / save session | Ctrl+N / Ctrl+O / Ctrl+S |
| Save session as | Ctrl+Shift+S |

## Troubleshooting

- **Date order looks wrong** — The calendar reads file metadata. For footage named from the camera timestamp by TCO, use filename order.
- **Date fades are grayed out** — For mixed filenames, switch to Calendar order. In filename order, check only the approved clips for valid timestamp names. You can [compile in any order](#fades-between-recording-dates) with date fades off.
- **VLC missing or incompatible:** choose the installation folder of 64-bit VLC 3.x; restart when changing an active installation.
- **FFmpeg missing:** select the folder containing both executable files.
- **NVENC fails:** check GPU and driver, encoder support, worker limits and FFmpeg build. Choose a supported codec or fewer workers. CPU-only individual finalization is available; direct compilation is NVENC only.
- **CUDA decoding fails or retries:** inspect the selected compilation's logs. TCE can retry with CPU decoding; disable CUDA or reduce workers if necessary. A compatible NVENC encoder is still required.
- **Source duration mismatch:** confirm FFprobe is available and reopen the clip. TCE 1.0.1 and later can automatically omit a confirmed non-video tail in compatible plans. If a warning remains, inspect and adjust explicit markers or retained boundaries to actual video as necessary.
- **Output already exists:** choose a new filename or folder; never assume it will overwrite a previous output.

![TrailCam Editor 1.0.4.0 version and detected media tools](Screenshots/TCE-16-DarkAbout-1.0.4.png)
