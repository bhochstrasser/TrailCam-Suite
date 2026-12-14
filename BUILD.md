# Building TrailCam Suite

[Home](README.md) · [Dependencies](DEPENDENCIES.md) · [Installation](Documentation/Installation.md)

## Build environment

- Windows x64, Visual Studio 2026 with **Desktop development with C++**, MSVC v145 toolset and a Windows SDK (10.0).
- C++23 for x64 configurations; Unicode Windows applications.
- Inno Setup 7 x64 (7.1.1 used for initial installer validation).
- Git for obtaining the source and tracking changes.

No FFmpeg, Tesseract or VLC SDK is needed to compile the applications: FFmpeg/FFprobe and Tesseract are invoked as external programs; TCE resolves LibVLC 3.x exports at runtime. The tools are needed for functional testing. See [DEPENDENCIES.md](DEPENDENCIES.md).

## Build the applications

Clone the repository with Git.

```powershell
git clone https://github.com/bhochstrasser/TrailCam-Suite.git
```

Open `TrailCamOrganizer/TrailCamOrganizer.slnx` in Visual Studio. Set **Release** and **x64**, then select **Build > Rebuild Solution**. Repeat with `TrailCamEditor/TrailCamEditor.slnx`.

Check **Project Properties > C/C++ > Code Generation > Runtime Library** for both Release x64 builds: the intended production setting is **Multi-threaded (/MT)**. For TCE Debug x64, use **Multi-threaded Debug (/MTd)**. Do not mix debug and release runtime libraries within one executable. After changing the runtime setting, clean and rebuild the solution. Debug builds are not intended for distribution.

Expected output paths, relative to repository root:

```text
TrailCamOrganizer/x64/Release/TrailCamOrganizer.exe
TrailCamEditor/x64/Release/TrailCamEditor.exe
```

For suite release 1.0.6, verify file/product version `1.0.0.0` for TCO and `1.0.6.0` for TCE in Explorer Properties > Details. An unchanged application may retain its previous version. The production installer renames them to `TCO.exe` and `TCE.exe`.

Before packaging, launch the Release editor and confirm **TrailCam Editor 1.0.6.0** in the title bar and **Help > About**. Toggle **Edit > Dark Mode**, restart, then return to Light and check all menu labels and recent sessions. Package only the public Organizer 1.0.0.0 build.

## Build the installer

1. Ensure both Release x64 executables exist and are current.
2. Open `Installer/TrailCamSuite.iss` in Inno Setup 7.
3. Confirm the root `LICENSE` file exists and the TCO icon is present at `TrailCamOrganizer/TCO.ico`.
4. Select **Build > Compile** (Ctrl+F9).
5. Review the compiler log, including the versions of both packaged executables.

Expected artifact:

```text
Installer/Output/TrailCamSuite-1.0.6-x64-Setup.exe
```

The script uses relative paths, includes the license and suite icon, and supports component selection. Keep its existing `AppId` unchanged across upgrades. The installer does not bundle or download external runtime tools.

## Verify and release

Test full and single-component installations, startup, dependency detection, OCR, playback, individual finalization, direct compilation, file association, in-place upgrade, uninstall and data preservation. Test a fresh Windows environment when possible. See [Installation](Documentation/Installation.md) for upgrade behavior.

For TCE 1.0.6, use a copy of a saved session and check the following before publishing.

1. Mark a departure, then undo and redo it. Undo again and mark a gap at the same point. Check the **Edit** menu, both tooltips and the cleared Redo history.
2. Sort both ways by name and date. Move several rows with a grip in Manual mode. Undo and redo the move. Hover over an unselected long name to check the full name and status.
3. Save a format 2 session in Manual mode over the existing test copy and verify the compatibility backup. Reopen the session and check its order, direction, decisions and empty Undo history.
4. Compile a mixed queue of timestamped and descriptively named MP4s. Include two different files with the same name in separate folders. Verify playback order, retained segments, excluded clips and output filename suggestions.
5. Verify date fades in both Calendar directions across two days. In filename order, exclude the descriptively named clips and check that date fades become available. In Manual order, verify that date fades are disabled. Compile, switch back to Calendar and check that your saved preference returns.

For a new release, synchronize each changed application's display version and version resources, and update the suite installer version definitions. Unchanged applications may retain their previous versions. Keep the `.tce` format version independent of the application version. Commit and push the exact source used to build the installer, then tag the tested revision (for example `v1.0.6`). Do not reuse a published version tag for different content.

Run this PowerShell command from the repository root to generate the SHA-256 checksum.

```powershell
$f = 'Installer\Output\TrailCamSuite-1.0.6-x64-Setup.exe'
'{0}  {1}' -f (Get-FileHash -LiteralPath $f -Algorithm SHA256).Hash.ToLowerInvariant(), (Split-Path $f -Leaf) | Set-Content -Encoding ascii 'Installer\Output\SHA256SUMS-1.0.6.txt'
```

Attach the installer and checksum to the matching GitHub Release. GitHub provides source archives automatically. Do not commit build binaries, personal sessions or test recordings. The `.gitignore` already excludes build outputs and `Installer/Output/`.

Before publishing, review staged files, screenshots and Git history for private information. Document any unsigned installer warnings and check third-party license obligations, including those of the installer engine. Inno Setup's own terms are separate from this project's MIT license.
