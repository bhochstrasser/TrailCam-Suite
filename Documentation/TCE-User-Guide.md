# TrailCam Editor (TCE) — 2.0 user guide

[Home](../README.md) · [Installation](Installation.md) · [Dependencies](../DEPENDENCIES.md) · [Organizer guide](TCO-User-Guide.md)

TCE is a manual, non-destructive video editor designed for reviewing trail camera recordings. It stores edit decisions separately and never intentionally writes edited video data into the originals. Keep originals and session files backed up.

## 1. Configure tools and select recordings

Open **Settings...**. Use the installed 64-bit VLC 3.x library, FFmpeg and FFprobe, or browse to compatible custom paths. **Test dependencies** confirms tools and their details; **Use bundled tools** resets the fields to the available suite tools. Save settings.

![Editor settings](Screenshots/TCE-25-Settings.png)

![Dependency test](Screenshots/TCE-26-DependencyTest.png)

Click **Select recordings...** to select MP4 files. Organizer's timestamp filenames work especially well for the chronological workflow. Choose **Output folder...** for later exports. Preview footage in the embedded VLC player; click/drag the timeline to scrub.

![Main Editor window with embedded preview and queue](Screenshots/TCE-01-Main.png)

Use one-second seek controls, Play/Pause and frame-step buttons. Previous-frame preview uses FFmpeg/FFprobe; forward uses VLC unless the indexed preview is active. Playing or scrubbing hands control back to VLC. The initial preview anchor and VLC clock handoff may be approximate.

## 2. Trim and split with edit markers

Select a buffer between 0 and 5 seconds. TCE retains that margin around activity and either side of gaps.

- **Arrival (A):** mark the start of activity, retaining the preceding buffer.
- **Departure (D):** mark the end of activity, retaining the following buffer.
- **Gap start (I)** / **Gap end (O):** mark an uninteresting interval inside the kept footage.
- **New gap (G):** begin another gap or discard an unfinished gap start. Select an existing gap in the selector to adjust its marks; **Remove gap** removes it.
- **Reset changes (R):** clear the current recording's edit marks.

![Trimmed recording and retained timeline](Screenshots/TCE-02-Trim.png)

Green timeline segments are kept; red segments are omitted; light blue shows an unfinished gap. Cyan/amber markers identify raw boundaries. Short gaps may not remove anything once the buffer is applied. Multiple gaps split one recording into multiple retained intervals.

![Recording split into retained intervals](Screenshots/TCE-03-Split.png)

Use **Undo** / **Redo** (up to 100 actions) for review, edit and queue changes. The button/menu tooltip identifies the next operation. History is session-local, not stored in the saved `.tce` file.

![Undo and redo controls](Screenshots/TCE-19-UndoRedo.png)

![Descriptive undo tooltip](Screenshots/TCE-20-UndoTooltip.png)

## 3. Review and organize the queue

Click **Accept & next (Enter)** to approve the currently retained segments or **Exclude & next (X)** to omit the current recording without deleting it. **Reopen recording** returns the decision to pending while preserving its draft marks. Complete the review of all recordings, with at least one approved, before exporting or compiling.

![Reviewed queue](Screenshots/TCE-04-ReviewedQueue.png)

Queue sorting supports name A–Z/Z–A, date oldest/newest and manual order. Date sort uses embedded MP4 creation time when available, falling back to file modification time. Manual order is stored in the session and used for compilation.

![Queue sorting choices](Screenshots/TCE-21-QueueSorting.png)

Use Ctrl/Shift-click for multi-selection, **+** to add unique files, **−** to remove selected queue entries (not source files) and Undo to restore the removal.

![Multi-selection](Screenshots/TCE-17-MultiSelect.png)

![Bulk queue removal confirmation](Screenshots/TCE-18-BulkRemove.png)

With **Manual order** selected, move selected rows with the drag grip, arrow buttons or Alt+Up/Down. In other sort modes the manual drag controls are unavailable.

![Manual ordering](Screenshots/TCE-22-ManualOrdering.png)

Hover over a queue row for the full path and decision/history details. A historical `[H]` marker identifies a prior source match based on filename, size and last-write time (not a content hash). This is a review aid, not an instruction to automatically exclude it.

![Queue tooltip](Screenshots/TCE-23-QueueTooltip.png)

Click **Batch statistics...** for reviewed counts, approved runtime, omitted footage, review time and historical finalization data; **Reports → Export batch CSV...** exports statistics. Version 2.0 has no imposed 35–40 minute runtime target.

![Batch statistics](Screenshots/TCE-05-Statistics.png)

## 4. Save or resume a session

Choose **File → Save session** (Ctrl+S) to create a `.tce` file; **Save session as...** creates a separate copy. Reopen with **File → Open session...**, **Recent sessions**, or double-click a registered `.tce` file.

A session stores source paths and fingerprints (size and last-write time), exact queue order, edit marks, review decisions, selected recording, playhead and relevant settings. It does not embed source video. Versions 1–4 can be read; the compatible writer uses formats 2–4 as needed. Upgraded/overwritten session backups are retained in a sibling `Backups` folder when required. Older clients may not understand newer format features; keep originals and backups.

If files have moved, relink to a directory with matching original files. Changed or missing originals are not silently accepted. When a saved source's video endpoint differs from container duration, validated compatible plans can be adjusted; inspect the report and any conflicting explicit markers.

TCE prompts before discarding dirty changes. A periodic local crash-recovery snapshot is available while editing if the instance holds the recovery lock. Recover as an untitled session, discard, or leave the snapshot untouched. Save manually as well.

## 5. Export individual clips (optional)

After completing review, choose **Export individual clips...**. Pick a separate existing output folder, encoder, worker count (1/2/4) and source/preset/custom video bitrate.

![Individual clip export options](Screenshots/TCE-31-ExportIndividualClips.png)

- Full approved recordings are copied byte-for-byte.
- Trimmed/split retained intervals are encoded separately as H.264, retaining source dimensions and frame timing; existing audio is encoded as AAC 64 kbps.
- Choose **NVENC + CPU fallback** or **CPU only**. Excluded clips produce no output.
- Existing output names are never overwritten. Verify sufficient staging space.

Individual export is useful when sharing clips or passing them to a separate editor. It is not necessary before direct compilation.

## 6. Compile a finished video

After review choose **Compile video...**. Select a new MP4 filename separate from the originals. Direct compilation uses approved source intervals in the chosen queue order.

![Compilation settings with codec, encoder, decode and verification controls](Screenshots/TCE-06-CompileOptions.png)

| Setting | Choices and purpose |
| --- | --- |
| Video codec | H.264/AVC, H.265/HEVC or AV1 |
| Encoder | NVIDIA NVENC with compatible hardware/driver or CPU software encoding |
| Target bitrate | Mbps; per-codec targets determine estimated output size, not an exact byte count |
| Parallel workers | 1–8; more workers can increase resource usage or contention |
| NVENC preset | P5 Balanced or P7 Quality |
| Audio channels | Mono or stereo AAC 192 kbps |
| Decode mode | For NVENC: CPU or CUDA with CPU decode fallback |
| Opening/closing fades | Optional transitions from/to black |
| Fade between dates | Available for date-based sorting or timestamp-named files in filename order; disabled in Manual order and filename sorting with unmatched names |
| Fade audio with video | Applies matching audio fades to selected video transitions |
| Fade duration | 0.5, 1, 1.5, 2, 3 or 5 seconds (shortened where necessary) |
| Full decode verification | Optional full output audio/video decoding before publication |
| NVIDIA CUDA verification | Optional GPU-backed verification; retries with CPU if CUDA fails |

NVENC requires an encoder that supports the chosen codec; CUDA decode/verification fallback does not guarantee that an unavailable NVENC encoder will work. Select CPU encoding or a supported codec if necessary. Start with a modest worker count and benchmark your hardware.

Output is normalized to 1920×1080, 29.97 fps (30000/1001), YUV 4:2:0, and 48 kHz AAC audio. Aspect ratio is preserved via scaling/padding; silence is inserted where audio is absent. Stereo output cannot create true stereo from a mono recording. Staged normalized segments are joined by video stream copy and continuous AAC encoding.

![Encoding progress and live timing](Screenshots/TCE-07-Compiling.png)

![Joining stage](Screenshots/TCE-27-Joining.png)

Keep adequate additional space for staging. TCE reports stage progress, elapsed time, media speed and estimated remaining time where available. Click Cancel to stop work; failed/canceled verification does not publish a final MP4. Diagnostic staging may remain following a failure; review the reports before deleting it.

### Full decode verification and final output

The application validates source fingerprints, output streams, frame counts and timing. Full decode verification additionally reads the actual compiled audio/video streams. The separate CUDA verification option can retry with CPU. Full decode success is not a guarantee of visual quality; review your finished video.

![CUDA verification progress](Screenshots/TCE-28-CUDAVerification.png)

![Verification completion summary](Screenshots/TCE-29-VerificationComplete.png)

![Completed compilation report](Screenshots/TCE-08-CompileComplete.png)

Reports separate encoding, joining and verification time, small duration adjustments and larger duration warnings. Review warnings and original edit markers where appropriate. Output cannot overwrite existing files. Newly encoded MP4s include suite provenance (title, creation comment and encoding tool metadata); full copies do not alter source bytes or metadata.

![MP4 output metadata in Windows](Screenshots/TCE-30-OutputMetadata.png)

## 7. Compilation history and reports

Use **Reports → Compilation history...** to browse successful, canceled and failed attempts. Choose **All sessions** to view grouped sessions, then **View attempts** (or double-click) to drill into a selected group. **Back to all sessions** returns to that list. **Current session** filters by the open session's full pathname.

![Compilation history attempt detail](Screenshots/TCE-10-CompileHistory.png)

![Grouped all-sessions history](Screenshots/TCE-11-AllSessions.png)

Select an attempt to view the summary, encoding options, decode mode, workers, output and timings as available. Open logs/output, view the summary, play a completed output or open the snapshot location as applicable. Moving/renaming a session may prevent an exact pathname match. Known legacy logs and snapshots can be read without rewriting them.

Reports also include batch statistics, CSV, last compilation report, last finalization report and folder shortcuts. Logs and history live under `%LOCALAPPDATA%\TrailCamSuite\TCE` plus discoverable older data roots. Logs may contain personal paths; inspect before sharing.

## 8. Light and dark themes

Theme, window placement and preferences persist per user.

![Dark Editor main window](Screenshots/TCE-12-DarkMain.png)

![Dark compilation settings](Screenshots/TCE-13-DarkCompile.png)

![Dark compilation progress](Screenshots/TCE-15-DarkCompiling.png)

![Dark history window](Screenshots/TCE-14-DarkHistory.png)

## Keyboard shortcuts

| Action | Shortcut |
| --- | --- |
| Play/pause (when not focused on a button); mute | Space; M |
| Seek back/forward one second | Left / Right |
| Previous/next frame | Comma / Period |
| Previous/next recording | Ctrl+Left / Ctrl+Right |
| Arrival/departure | A / D |
| Gap start/end/new gap | I / O / G |
| Reset changes | R |
| Accept/exclude and advance | Enter / X |
| Undo/redo | Ctrl+Z / Ctrl+Y (or Ctrl+Shift+Z) |
| Select multiple queue rows | Ctrl/Shift+click |
| Move selection in manual order | Alt+Up / Alt+Down |
| New/open/save/save as session | Ctrl+N / Ctrl+O / Ctrl+S / Ctrl+Shift+S |

See **Help → Keyboard shortcuts...** in the app.

## Troubleshooting

| Symptom | Action |
| --- | --- |
| VLC or FFmpeg not ready | Settings → Test dependencies; select 64-bit VLC 3.x and FFmpeg/FFprobe paths |
| Session won't open | Confirm matching source fingerprints; relink originals. Check Windows default app for double-click |
| NVENC reports unsupported codec | Check GPU and driver; use supported codec, fewer workers or CPU encoding |
| CUDA decode/verification failed | Review the attempt logs and CPU fallback; try CPU mode or fewer workers |
| Date fade unavailable | Check date eligibility and queue order; choose opening/closing fades when not eligible |
| Duration discrepancy | Read the report; inspect explicit marks against actual video endpoint; save corrected session |
| Output name already exists | Choose a new filename or destination; inspect rather than overwrite |
| Compile/export ran out of space or was canceled | Check remaining staging and diagnostic logs before retrying |

![About TCE 2.0.0](Screenshots/TCE-09-About.png)
