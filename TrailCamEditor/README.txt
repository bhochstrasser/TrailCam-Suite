TrailCam Editor 0.6 - final refinements

Install:
1. Archive your working 0.5.1 project.
2. Replace TrailCamEditor.cpp in your existing Visual Studio project. Keep the existing .ico files and resource IDs (main icon 107).
3. For Explorer version details, copy TCE-Version.rc2 next to TrailCamEditor.rc. Open TrailCamEditor.rc as text (right-click > View Code or Open With > Source Code/Text Editor). If there is no VERSIONINFO block, append this line outside all conditional blocks:
   #include "TCE-Version.rc2"
   If there is already a VERSIONINFO block, replace the existing block with this file's version block instead (do not add a second version resource). The source still works without this metadata step.
4. Rebuild Release x64 using C++23. No new external runtime dependencies.

Acceptance test:
- Resize and reposition the window; close normally, reopen. Test maximized, restored and minimized-close cases. Disconnect a secondary monitor if practical and confirm window remains reachable.
- Verify Open output and Help > Keyboard shortcuts, About, and Explorer Properties > Details.
- Test < Frame / Frame > and comma/period on paused clips; these are approximate source-FPS seeks, not guaranteed exact decoded-frame stepping. Playback and trimming use existing seek logic.
- Test Save / Discard / Cancel. On Windows without Task Dialog support, Yes / No / Cancel remains available.
- Use a disposable batch of test copies. Change a few plans, wait at least 3 seconds, then end the TCE process in Task Manager (only while editing, NOT while rendering). Restart and choose Recover. Check decisions, playhead and settings. Save as a new .tce file. Confirm normal startup remains empty. Recovery does not automatically reopen a saved project or resume rendering.
- Recovery is stored at %LOCALAPPDATA%\TrailCamEditor\Recovery\Unsaved.tce; only one instance can manage recovery at a time. A second instance can save named projects normally. Choosing Cancel at recovery startup preserves the snapshot and disables autosnapshot for that run. If custom bitrate is temporarily invalid, recovery uses the last valid saved preference or 6 Mbps. Recovery uses a 2-second snapshot interval and may lose recent changes on abrupt termination. Logs and outputs from interrupted rendering are not automatically recovered.
- Start the executable with a quoted absolute .tce path argument; sources are verified as usual. If a recovery snapshot is restored, that takes precedence over the command-line project. Windows file association will be created by the future installer, not this build.
- Regression: existing 0.4/0.5 sessions, quick scrub, approval, rendering, history and cancellation.

Validation: portable C++23 tests passed session round-trip, pending gaps, corrupt snapshot rejection, and frame increment arithmetic. Source comparisons confirmed unchanged editing model, versioned project codec, rendering worker and core seek logic. Complete Win32 build, dialog appearance, recovery I/O, and real video behavior require Windows validation.
