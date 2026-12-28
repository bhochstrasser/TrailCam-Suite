# Changelog

## TrailCam Suite 2.0.0 — Production release

A complete C# / WPF rewrite of both applications, with a shared, self-contained Windows x64 installer and independent media-tool configuration. See the [2.0.0 release notes](Documentation/Release-2.0.0.md).

### Organizer
- Reusable camera profiles, interactive timestamp crop and threshold preview, six timestamp sources, strict OCR clock validation and timestamp comparison.
- Parallel scanning (1/2/4/8 workers), live progress, CSV, duplicate-name reporting, and safe copy/move/rename with operation logs.
- Automatic C# recovery of supported malformed AVI files (25/30 fps variants); verified timestamp-named MP4 copies preserve source AVIs.

### Editor
- Embedded VLC preview, second/frame navigation, retained interval editing, trim/split/gaps and non-destructive review; 100-action undo/redo, multi-select and manual ordering.
- Compatible .tce session persistence, source fingerprints and relink, recent sessions, backups and local auto-recovery.
- Individual clip export, direct H.264/HEVC/AV1 compilation with NVENC or CPU encoding, audio/fade settings, stage timing and ETA.
- Optional full decode verification with CUDA/CPU fallback, stage-specific logs, date eligibility and duration warnings.
- Grouped compilation history including known legacy history, reports, [H] sources, and MP4 provenance metadata on new encodes. Ordinary copies and full exports remain byte-preserving.
- Remove personal 35–40 minute runtime target; support opening registered .tce sessions from Explorer or the command line through the validated session loader.

### Shared and installer
- Stable 2.x identity and settings folders, optional migration of compatible development settings and known legacy history, and custom/bundled dependency paths.
- Shared FFmpeg/FFprobe, VLC and Tesseract; pinned archive verification; self-contained Release builds and SHA-256 sidecars; Inno Setup compiler detection.
- Optional desktop shortcuts and 2.x session-file registration, with previous Windows defaults preserved; display Select Destination Location on reinstall as well as clean installation.
- Shared light/dark styling, persistent window geometry, updated 2.0.0 branding, full replacement user guides and screenshots.

## 2.0 development history

The milestone notes below record the implementation history. Statements about pending work or tests in these entries describe the stage at that time, not current production behavior. Prior 1.x release history is retained through the project's [release archive](https://github.com/bhochstrasser/TrailCam-Suite/releases).

### Production consolidation (pre-publication notes)

- Production installer identity, stable install and per-user data locations.
- Consolidate the previously verified beta build fixes: ISCC version detection,
  editor settings round-trip checks, and explicit OCR clock-field validation.
- Double-click installer build launcher and SHA-256 sidecar generation.
- Optional first-launch migration of compatible 2.0-dev settings/history and
  known legacy AppData history; originals retained, no registry writes.
- Tool versions and full-path hover tips, all-dependency testing in both apps.
- TCE: remove personal 35–40 minute runtime target; live stage progress,
  elapsed time, media speed and estimated remaining time.
- TCE: optional strict full decode verification using CUDA with CPU fallback,
  separate verification logs and encode/join/verification times.
- TCE: title, creation comment and FFmpeg encoding-tool tag on new encodes;
  keep unmodified full-copy exports and ordinary TCO files byte-identical.
- Separate minor final-frame padding (50 ms or less) from duration warnings.

## TrailCam Suite 2.0.0-beta01 — Unified installer

- Installer source and Windows build script for TCO 2.0.0 and TCE beta01.
- Shared Tools directory defaults, custom paths preserved, bundled-tools reset controls.
- Pin and verify complete FFmpeg 9.1 Full and portable VLC 3.0.24 packages; online or offline build.
- Stage tested local x64 Tesseract and English data; use adjacent tessdata for OCR.
- Isolated beta install, no global tool registrations or 1.x removal, retain dev settings/history.
- Windows installer compilation, clean-machine tests and licensing audit pending.

## TCE 2.0.0-dev12a — Compilation history navigation

- All sessions shows one row per full session pathname, with last attempt, latest status, total attempts and last successful attempt. Unlinked runs stay separate.
- View attempts and double-click open a session's individual attempts in the same window. Back to all sessions restores the selected group.
- Current session shows its attempts directly; the existing full pathname and radio layout remain.
- Individual attempt columns restore Decode and Workers; view summary and other attempt actions remain available only on attempt rows.
- Existing reports and legacy history remain unchanged.

## TCE 2.0.0-dev12 — History parity and workflow polish

- Compilation history: radio-button scope, full current pathname, per-session total Attempts column, count/status breakdown and latest success in selected attempt details. Keep individual attempt rows and existing actions; no extra drill-down.
- Discover v1.x and v2.x compile logs and history snapshots in known local roots without moving or rewriting them.
- Historical [H] source match indicators, including exclusions; confirmation when selecting/adding matching sources. Filename + size + last-write identity, not a content hash.
- Fixed-height shared batch-summary/progress row prevents preview resizing during compilation/export.
- Stationary scrub settles to a paused frame; motion seeks again and release restores prior playback state.
- Bounded staging cleanup retry extended to ten seconds for transient locks. Old retained staging is not automatically removed.
- New regression fixtures for legacy logs, attempt counts, source history and staged cancellation; Windows acceptance pending.

## TCE 2.0.0-dev11 — Individual export and compilation history

- Restore individual clip export/finalization: byte-identical full copies, native-size H.264 VFR trimmed/split encodes, optional NVENC with CPU retry, source/fixed/custom bitrate, 1/2/4 workers, optional source audio preserved as AAC 64 kbps. Legacy suffixes, queue order, collision preflight, source identity checks, staged verification and no-overwrite publication/rollback.
- Last finalization report and historical runtime/output-size statistics stored in the existing compatible .tce render fields. Successful exports create editing history snapshots and ExportLogs; direct compilation does not change legacy finalization state.
- Reports > Compilation history reads existing dev10 and newer attempts, scopes to current/all/selected sessions, displays summary and provides log/output/play/snapshot-folder navigation. Missing outputs disable applicable actions.
- Explicit theme-aware TCE queue template preserves the background while disabled. Bounded cleanup retry on cancellation avoids premature deletion during Windows file-handle release; unexpected files/links or persistent locks are retained and reported.
- Fix test project variable shadowing (CS0136). Preserve the Windows-accepted dev10 encoding/verification pipeline and TCO 2.0.0.

## TCE 2.0.0-dev10 — Direct video compilation

- Enable Compile video after all recordings have been reviewed and at least one is approved. Preserve queue order, buffered intervals and multiple retained segments; skip exclusions.
- Theme-aware output and encoding options: H.264 / HEVC / AV1, NVENC or CPU, per-codec bitrate, P5/P7, 1–8 workers, CUDA decode with CPU decode retry, mono/stereo AAC, boundary fades and optional full decode verification.
- Normalize segments to 1920×1080, 30000/1001 fps, YUV420P and 48 kHz PCM, adding silence where source audio is absent. Enforce exact frame/sample totals, validate staged streams, compare HEVC/AV1 decoder configuration, then stream-copy video and encode audio once to AAC.
- Use unique staging, verify all source fingerprints before/after, never overwrite output, preserve failure staging and logs, and clean known temporary files after success or cancellation.
- Save compile preferences independently of the legacy session format, produce a report and logs, and retain a session snapshot after success. Do not modify reviewed plans when omitting a validated non-video tail, nor update legacy finalization statistics.
- Preserve dev09b playback, editing and session workflow. TCO and shared UI unchanged. Individual exports and full compilation history UI remain separate milestones.

## TCE 2.0.0-dev09b — Recent sessions polish

- Recent sessions displays the numbered full pathname directly rather than a filename/folder pair separated by a pipe. Remove duplicate pathname tooltip and allow horizontal scrolling for exceptionally long paths.
- Preserve all dev09a session, backup, per-recording playhead, VLC and editing behavior. TCO remains 2.0.0.

## TCE 2.0.0-dev09a — Session workflow polish

- Restore a themed, automatically expanding Recent sessions submenu with up to ten filename/directory entries.
- Remember each recording's last displayed scrubber position across clip navigation and queue reorder within a session; unfinished-gap blue preview follows the restored playhead. Explicit session and history resume targets take precedence. New/open resets the in-memory positions.
- Place new upgrade/overwrite backups in a sibling Backups subfolder, created only when needed. Preserve unique names, atomic replacement and existing backups; refuse a save if the required backup cannot be made.
- No wire-format or media-engine changes; dev09 cross-version session reopening confirmed in Windows TCE 1.0.6.0. TCO remains 2.0.0.

## TCE 2.0.0-dev09 — Session persistence

- File menu and shortcuts: New, Open, Save, Save As, Recent sessions. Title displays filename and unsaved asterisk; destructive navigation prompts Save/Discard/Cancel.
- UTF-8 v1–v4 legacy .tce reader and compatible v2–v4 writer. Preserve source paths, size/FILETIME fingerprints, queue and selected recording, playhead, raw marks, buffers, unfinished gaps, review decisions, output folder, mute and historical render options/statistics.
- Atomic flushed session writes with external-change checks; preserve an upgrade/overwrite backup. Verify all sources on open/save; relink matching source files by folder, never silently rebind changed footage.
- Local crash recovery every ten seconds while dirty, single-instance recovery lock; recover as untitled or discard/leave untouched. Original video files and manually saved sessions are not overwritten by recovery.
- Undo/redo remains session-local (cleared when opening); restored sessions preserve saved edit plans. No compiler or individual export yet. dev08d frame-preview logic and shared UI remain intact.

## TCE 2.0.0-dev08d — FFmpeg-assisted frame preview

- Replace the unsuccessful paused VLC reverse-seek experiment with FFprobe presentation timestamps and FFmpeg ordinal-based decoding.
- Display decoded stills in a dedicated WPF surface; the clock, timeline and edit positions follow the displayed still.
- Cache up to 12 frames in memory, cancel pending work on navigation or seek, and retain the last image/position on failure. Forward stepping remains native until reverse preview is entered; both buttons then step on the decoded index until play or scrub.
- Play hands off at the decoded timestamp to VLC using its existing live seek mechanism. Initial anchoring uses the prior VLC estimate and is not guaranteed frame-exact; VLC handoff remains approximate.
- FFmpeg and FFprobe must be configured; no new third-party dependency. TCO and shared UI unchanged.

## TCE 2.0.0-dev08c — Paused previous-frame seek experiment

- Reverse frame button/Comma uses one direct seek after pause acknowledgement; no live playback or second seek during reverse stepping.
- Preserve fractional requested position and hold the clock/scrubber while the seek settles. Queue bounded subsequent reverse requests and wait for acknowledgement before dispatch.
- If VLC does not confirm its clock near the target, warn and cancel queued requests; never fall back to the old bouncing playback path automatically. A clock acknowledgement does not prove that the video surface refreshed.
- Keep the validated native forward path, normal live scrub, one-second transports and review logic. TCO 2.0.0 and shared UI unchanged.

## TCE 2.0.0-dev08b — Native step position synchronization

- Maintain a fractional-millisecond estimate during native forward frame stepping, even when VLC reports a stale paused media time.
- Update the centered clock, scrubber and editing marker position together; backward/relative seeking bases its target on the same estimate.
- A newer VLC clock may advance the estimate, but stale reports cannot rewind it; reset on explicit seek, play, clip change, EOF or playback failure.
- The clock is a nominal-rate estimate, not exact decoded PTS. Forward visual stepping stays native; backward stepping is still approximate.
- TCO, shared themes, accepted dev08a layout and review behavior remain unchanged.

## TCE 2.0.0-dev08a — Review workflow polish

- Timeline stretches across the preview; elapsed/total clock is centered below ticks on a fixed-height 20-DIP row.
- TCE-only tooltip style with dynamic background and readable text, and actionable tooltips for controls (including disabled buttons).
- Undo/Redo menus show the next action, matching button tooltips.
- Manual order shows a dedicated grab handle at the left of each row without changing row height; other sort modes hide it.
- Forward frame stepping (button/Period) uses VLC native next-frame after pause acknowledgement, separate from live scrubbing. Rapid requests are bounded and paced. Backward stepping (Comma) remains a seek approximation; clock continues to show reported VLC time. Older DLLs without the next-frame export use the previous approximate approach.
- TCO and shared theme files are unchanged. No new session or render functionality.

## TCE 2.0.0-dev08 — Review workflow and queue management

- Accept full, trimmed or split recordings; exclude recordings without deleting the media; reopen decisions and preserve draft markers.
- Review marks and live accepted runtime, reviewed/pending counts and the 35–40 minute target.
- Sort filenames and MP4 creation dates ascending/descending, or manually move selected recordings. Add/remove from queue; retain review state by source path.
- Shared 100-action undo/redo for review, edit and queue operations.
- Batch statistics and CSV export. Duration totals are based on playback-discovered durations, not an eager probe of every file.
- Session persistence and compiling/exporting media remain disabled. TCO 2.0.0 and shared theme files are unchanged.

## TCE 2.0.0-dev07b — Settings theme and stable layout

- Explicitly apply the shared window style and dynamic background/foreground resources to the derived Editor Settings window.
- TCE-local button style keeps a constant border thickness on focus; color still indicates focus. Screen recording comparison showed a 2-pixel timeline shift and 1-pixel video shift when moving focus between an editing button and scrubber.
- Retain dev07a pending-gap visualization, menu bar and enlarged scrubber. No changes to TCO or shared UI resources.

## TCE 2.0.0-dev07a — timeline and menu polish

- Preview the unfinished raw gap in light blue during scrubbing/playback; confirmed omitted footage stays red.
- Enlarge the scrubber rectangle by 2 DIP in both directions, with matching timeline geometry.
- Restore theme-aware File/Edit/Reports/Help menus, working Undo/Redo, Dark mode, keyboard shortcuts, About and Exit. Session/report features remain disabled until implemented.
- TCO remains 2.0.0.

## TCE 2.0.0-dev07 — Editing foundation

- Restored v1.x buffered Arrival/Departure and multiple internal gap edits.
- Color-coded timeline and live retained/omitted durations, gap selector, reset, 100-step undo/redo.
- In-memory draft protection; TCO stays at 2.0.0.

## TCE 2.0.0-dev06a — live scrubbing and centered queue

- Ported the v1.x muted live seek, pause acknowledgement and final seek correction workflow to WPF.
- Coalesced live requests at a 50 ms interval; centered recording selection using logical item scrolling.
- TCO remains 2.0.0.

## TCE 2.0.0-dev06 — playback foundation

- New shared-theme WPF editor layout with compact, resizable queue and native VLC 3.x playback.
- MP4 queue, transport, timeline, dependency preferences and About.
- Editing/compilation controls reserved for subsequent builds; TCO remains 2.0.0.


## TCO 2.0.0 — 2026-12-26
- Selecting a saved camera profile now loads its settings immediately in the Settings dialog; Save commits the choice and title, Cancel leaves the previous settings intact. Preserve custom crops and profile names during programmatic list refresh and startup.
- Show the active camera profile (or Custom settings) in the main window title, updated on startup and after saved settings changes.
- Add a theme-aware About TCO footer link and dialog with version, project credits, MIT license and dependency acknowledgements before publication.
- Promote the accepted dev05c Organizer to 2.0.0; update TCO version metadata and window labels. TCE and shared suite development version remain dev05c.
- Windows dev05c acceptance: 73/73 AVI scans in 9 seconds; 73/73 recovered MP4 copies in 20 seconds, no skips or failures, with a widened user-configured OCR crop.
- No processing or settings behavior changes. Existing settings location and camera profiles are retained; triple-digit temperature calibration remains to be checked with a real sample.
- Release build and smoke test are to be completed on Windows.

## 2.0.0-dev05c
- Make supported malformed AVI recovery automatic for Settings calibration, scans and copy. Remove the recovery checkbox and camera-profile flag; ignore legacy JSON properties.
- Bypass AVI inspection for MP4. For ordinary AVI, inspect only the header; allocate recovery scratch and check FFmpeg/FFprobe only on positive signature match.
- Keep existing recovery verification, 25/30 fps handling, source protection and no-overwrite behavior. OCR-only normal scans no longer require FFprobe globally.
- Add compatibility, bypass and automatic-recovery fixture checks.
- User-validated dev05b on Windows: 73/73 successful scans in 9 seconds and 73/73 recovered MP4 copies in 20 seconds. dev05c subsequently passed the 73-file AVI acceptance test on Windows.

## 2.0.0-dev05b

- Recognize the observed 25 fps camera variant as well as 30 fps; use declared frame rate and verify FFprobe nominal rate.
- Automatically reload selected AVI when recovery checkbox is clicked or loaded profile changes recovery preference; retry last attempted file, clear stale images.
- Seven supplied AVI fixtures independently remuxed, fully decoded and OCR-tested; five newly supported at 25 fps.
- Full-decode optional fixture check; Windows build/runtime validation pending.

## 2.0.0-dev05a

- Fix Settings first-frame preview reading stale recovery preference and FFprobe path. Use current controls before Save.
- Label successfully recovered calibration frames; show disabled/unsupported AVI diagnostics on failures.
- Preserve recovery recognition and non-overwrite safeguards.
- Windows dev05: 68/73 recovery + OCR successes; add fixture checks and inspect the five unmatched files separately.

## 2.0.0-dev05

- Independent opt-in malformed-AVI recovery: C# RIFF parsing, H.264/PCM stream extraction, FFmpeg remux and FFprobe verification.
- Temporary recovery for OCR and preview, timestamp-named MP4 copy with no overwrite, originals retained; recovered rows skipped for rename/move.
- Per-camera profile setting, recovery notes and operation log results.
- Independent sample extraction/remux validated by decoded stream hashes; Windows C# build and fixture tests pending.

## 2.0.0-dev04a

- Confirmed dev04: December 333 copies, November 753/753 OCR and 753 existing-target skips, scan cancellation.
- Shared green slim scrollbars, themed application confirmation windows and best-effort native title bars.
- Live elapsed/ETA for scan and operations; removed redundant home-screen dependency button, keep validation and tool-version tooltip.
- Batch UI progress, use cached enumeration snapshots, optimize ordinary copy buffering/writeback while retaining move verification and non-overwrite protections.
- Windows build and performance testing pending.

## 2.0.0-dev04

- Standard AVI discovery and extension-preserving proposed filenames.
- Destination and source-named subfolder preferences; explicit copy, rename and move confirmation.
- Staged non-overwriting copies; SHA-256 verification before source removal for moves; collision and stale-source guards.
- Per-row operation and target, cancel support, separate flushed CSV operation logs, Explorer/log shortcuts.
- Additional disposable-file regression tests; Windows compile and runtime validation pending.

## 2.0.0-dev03b

- Restore all six legacy timestamp sources, accurate source/raw/notes, combined dependency testing and cancellation-aware fallback.
- Align embedded metadata priority, As stored conversion and explicit timezone requirements with private 1.x; preserve existing UTC mode and enum values.
- Restore variable-width custom format tokens and literal T while preserving the default OCR parser.
- Add copyable, resizable four-source comparison report and mark all duplicate proposed names; export legacy private 1.x CSV schema.
- No AVI recovery, renaming or copying.

## 2.0.0-dev03a (R1)

- Correct duplicate local variable name in the test project; no application code changes.

- Persist Settings window size, position and maximized state independently of the main TCO window.
- Save dialog geometry on normal close, Save or Cancel without committing cancelled profile/camera changes.
- No timestamp processing changes.

## 2.0.0-dev03

- Dedicated TCO Settings window with camera profiles, paths and editable OCR format.
- Load a test frame, drag/move/resize crop, preview enhanced OCR image and compare metadata timestamps.
- Add selected timestamp source (overlay OCR or FFprobe creation_time) and local/UTC/fixed-offset conversion.
- Preserve dev02a default OCR behavior, settings, and scan-only safety.
- Add metadata, format, crop geometry and profile checks.

## 2.0.0-dev02a

- Theme the Workers dropdown face and popup with shared WPF controls, including disabled and keyboard focus states.
- Restore interactive, persistent Auto-scroll (on by default); throttle live scrolling and follow the final sorted results when enabled.
- Keep OCR processing unchanged. Confirmed dev02 scan: 753/753 recognized, zero failures in 71 seconds on the user’s system.

## 2.0.0-dev02

- Port TCO first-frame FFmpeg crop/threshold and Tesseract OCR with strict date/time parsing.
- Add bounded 1/2/4/8-worker scanning, recursive case-insensitive MP4 discovery, progress and cancellation.
- Add editable source, executable locations, crop parameters and threshold; persist in 2.x settings.
- Test tool versions and English language data, review scan results, export legacy-compatible UTF-8 CSV.
- Keep source recordings untouched. TCE remains the dev01a foundation.
- Add parser, process, batch, settings and CSV regression checks.

## 2.0.0-dev01a

- Persist independent window size, position and maximized state for TCO and TCE.
- Keep existing dev01 theme settings; no Ctrl+close trick required.
- Validate saved geometry and fall back to centered placement if the title area is outside the virtual desktop.
- Add regression checks for geometry and compatibility.

## 2.0.0-dev01

- Establish the separate C# / WPF development solution and five projects.
- Preserve original application icons and separate executable names.
- Share dependency discovery and light/dark styles across both applications.
- Persist theme choices in isolated version 2 development settings.
- Add console regression checks for settings and advisory discovery.
- No OCR, playback, compilation, migration or public installer yet.

