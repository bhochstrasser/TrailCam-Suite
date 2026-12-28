# TrailCam Suite 2.0.0 — release acceptance checklist

Build from the solution folder:

```powershell
dotnet build TrailCamSuite.slnx -c Release
dotnet run --project TrailCam.Tests -c Release
dotnet run --project TrailCam.Tests -c Release -- --compile-fixture "C:\Program Files\TrailCam Suite\Tools\FFmpeg\bin\ffmpeg.exe" "C:\Program Files\TrailCam Suite\Tools\FFmpeg\bin\ffprobe.exe"
.\Installer\Build-Installer.ps1
```

For a normal online installer build, double-click `Installer\Build-Installer.cmd`.
Use the actual FFmpeg paths for the integration test (before installation,
use existing standalone tools). See Installer/README.md for build switches.
Do not mark a redistribution review completed unless it actually has been.

- Close beta; uninstall it, retaining AppData. If 1.x occupies the default
  production folder, uninstall it first or choose an empty alternative.
- Install both applications, launch as normal user, accept migration on each
  first launch. Confirm settings, history, profile and tool paths. Confirm
  old folders remain. On a separate Windows test account, decline migration
  and confirm a fresh configuration; reinstall without another prompt.
- Verify both apps show 2.0.0, dependency path tooltips, tool versions and
  Tesseract English availability. Check bundled and custom paths, dark/light.
- TCO: scan and copy normal clips; compare SHA-256 before/after. Test known
  malformed AVI recovery separately.
- TCE: reopen known older session; compile same settings to a new filename.
  Confirm runtime, frame count and expected output size, and review playback
  through date transitions. Check no hardcoded 35–40 minute target.
- Enable full decode verification and NVIDIA CUDA. Watch progress, elapsed
  time and decode speed; inspect compilation report and decode-verify-cuda
  log. Repeat with CUDA unchecked to measure CPU speed. Test on a machine
  without CUDA to confirm fallback and retained error log.
- Cancel during encoding, joining and verification. No final MP4 may be
  published after a failed/canceled verification. Verify original files
  remain unchanged. Confirm duration adjustments and warnings are distinct.
- Check MP4 title, comment and encoder via FFprobe and Windows Properties.
  Compare original and full individual-export SHA-256 values; verify
  trimmed-export metadata. Confirm playback and finalization history.
- Test clean Windows machine without external media components; then
  review exact third-party distribution obligations and capture updated
  2.0.0 screenshots before publishing the GitHub release.

## Installer regression checks added for final production build

- Select Destination Location appears on interactive fresh install and reinstall; the previous folder is selected on reinstall. Keep the existing path when upgrading.
- Optional .tce association is shown only with Editor selected. Verify a valid session with spaces in its path opens via Explorer, including queue, selected recording and playhead. Verify existing Windows defaults are respected and normal File → Open remains unchanged.
- Test Organizer-only setup, uninstall behavior for the optional association, and reinstall.
- Match the EXE and generated SHA-256 sidecar from the final build; review actual third-party notices in the packaged files.
- The attached final screenshots establish that both restored installer pages appear and both applications show 2.0.0; screenshots alone do not certify every runtime/redistribution acceptance check.

## Validation performed in source-preparation environment

The source was reviewed statically. A local FFmpeg synthetic silent-video
fixture confirmed native MP4 title/comment/encoding_tool tags, strict CPU
audio/video decode and progress output; requesting CUDA without a CUDA
device returned a nonzero status. Actual .NET 11/WPF builds, Inno Setup,
CUDA success path and application-level tests require Windows.
