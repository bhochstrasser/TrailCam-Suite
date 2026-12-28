# Building TrailCam Suite 2.0.0

[Home](README.md) · [Dependencies](DEPENDENCIES.md) · [Installer build guide](Installer/README.md)

The 2.x codebase is C# / WPF, not the legacy C++ codebase. Use Windows x64, Visual Studio 2026 with the .NET desktop development workload and .NET 11 SDK, or the appropriate .NET SDK and Windows build environment from the command line. For installer builds also install a compatible Inno Setup compiler (6.5+ required; the production build script prefers 7.x) and the tested x64 Tesseract runtime with English OCR data.

## Solution

Open `TrailCamSuite.slnx`.

| Project | Purpose |
| --- | --- |
| TrailCamOrganizer | Organizer (TCO.exe) |
| TrailCamEditor | Editor (TCE.exe) |
| TrailCam.Shared | Shared settings, dependency discovery, processing and session/compilation logic |
| TrailCam.UI | Shared WPF themes, window persistence and dialogs |
| TrailCam.Tests | Regression and optional fixture checks |

Set either application as the Visual Studio startup project, select x64/Release for production testing, then Build → Rebuild Solution. The executables can run independently.

From the solution folder:

```powershell
dotnet build TrailCamSuite.slnx -c Release
dotnet run --project TrailCam.Tests/TrailCam.Tests.csproj -c Release --no-build
```

`Build-Dev.cmd` provides a Debug build and checks for development. Optional integration checks require local FFmpeg/FFprobe and authorized sample recordings; see [release acceptance](Documentation/Release-2.0.0-Acceptance.md) for the fixture commands.

## Build the installer

Place the current `Installer/TrailCamSuite.iss`, `Build-Installer.ps1`, `Build-Installer.cmd`, `TCS.ico` and notices in the Installer folder. Close running apps. Double-click `Installer\Build-Installer.cmd` for a local online validation build. Or use PowerShell:

```powershell
.\Installer\Build-Installer.ps1
```

The script performs the Release solution build and regression checks, publishes TCO/TCE self-contained for win-x64, stages Tesseract, validates staged OCR support, compiles with ISCC and creates an installer and SHA-256 sidecar. It prefers Inno Setup 7 if installed and checks the reported compiler version via `--version`.

Default output paths:

```text
Installer\output\TrailCamSuite-2.0.0-Online-x64.exe
Installer\output\TrailCamSuite-2.0.0-Online-x64.exe.sha256.txt
```

Common switches:

```powershell
.\Installer\Build-Installer.ps1 -TesseractRoot 'E:\Tesseract-OCR'
.\Installer\Build-Installer.ps1 -OfflineMedia
```

`-OfflineMedia` downloads pinned archives at build time, verifies them and embeds them; the end user's setup no longer needs the media downloads. `-ExternalTesseract` is an external-tool test build, not the standard fully equipped Organizer installer. For an explicit compiler path supply `-InnoCompiler`.

### Distribution build

For a public release, complete the release audit, compile with reviewed supplementary notices/source materials, and test the actual resulting installer. The explicit public-release switches acknowledge that review; they are not proof of compliance:

```powershell
.\Installer\Build-Installer.ps1 -PublicRelease -RedistributionReviewed -NoticesDirectory 'D:\TCS-ThirdParty-Reviewed'
```

Use the correct local reviewed-materials directory and only supply the switches after the review. Do not publish a stale binary if the build fails. Always publish the checksum generated from the exact final installer; rerun verification after copying it.

Keep generated build, cache, output, local settings, logs and test media out of the source repository. Never commit private recordings or personal log paths.

See [installer build and deployment](Installer/README.md) for complete options and [release acceptance](Documentation/Release-2.0.0-Acceptance.md) for Windows testing.
