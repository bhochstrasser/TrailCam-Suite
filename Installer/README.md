# Unified installer — TrailCam Suite 2.0.0 (Windows x64)

TCO 2.0.0 and TCE 2.0.0.
The production package uses a stable 2.x AppId distinct from the beta and 1.x.
It guards the default directory against installation over existing 1.x files. It does not remove 1.x, change PATH, install global VLC or touch source recordings.
The optional Editor task registers .tce via a 2.x-specific ProgID. An existing
Windows default is preserved; choose the preferred application via Open with.
Select Destination Location is displayed on interactive reinstalls as well as
fresh installs, with the previous directory selected by default.

## Build on the Windows development workstation

Prerequisites: .NET 11 SDK / VS, Inno Setup 6.5 or newer
(https://jrsoftware.org/isinfo.php), your working x64 Tesseract installation
with English data, and internet for NuGet/runtime packs if not cached.

Close running TCE/TCO before building/installing. Double-click
`Installer\Build-Installer.cmd` in Windows Explorer for the default online build.
Alternatively, from the solution directory in PowerShell:

```powershell
.\Installer\Build-Installer.ps1
```

The default OCR source is `C:\Program Files\Tesseract-OCR`. Override if your
tested Tesseract is installed elsewhere:

```powershell
.\Installer\Build-Installer.ps1 -TesseractRoot 'E:\Tesseract-OCR'
```

For a full offline installer (downloads verified pinned archives at build time,
then embeds them; no media download at end-user install):

```powershell
.\Installer\Build-Installer.ps1 -OfflineMedia
```

Other options:
- `-InnoCompiler 'C:\Program Files (x86)\Inno Setup 6\ISCC.exe'` if auto-discovery fails.
- `-ExternalTesseract` omits the OCR bundle for an external-tool test build.
  Organizer can use a separate Tesseract installation in Settings; this variant
  is not suitable for a self-sufficient fresh Organizer installation.
- `-NoticesDirectory 'D:\TCS-ThirdParty-Reviewed'` adds supplementary notices/source materials.
- `-PublicRelease -RedistributionReviewed -NoticesDirectory ...` is an explicit
  packaging acknowledgment after completing the exact redistributions review.
  The guard does not certify legal compliance;
  don't distribute it publicly until the release audit and testing are complete.

The script builds the solution, runs the shared regression suite, publishes both
WPF applications self-contained with `win-x64`, stages Tesseract and validates
that staging includes `eng`, then calls ISCC. No separate .NET runtime
installation is required by the published apps. The resulting installer is in
`Installer\output\TrailCamSuite-2.0.0-Online-x64.exe` (or
`...-Offline-x64.exe`). Build output/cache are generated locally and not in the
source ZIP. The wrapper keeps the console open, uses the compiler's
`--version` response, and generates a SHA-256 sidecar for each successful build.

## Installation

For the illustrated end-user workflow see [Installation](../Documentation/Installation.md).

Default:
```
C:\Program Files\TrailCam Suite\
  TrailCam Organizer\TCO.exe
  TrailCam Editor\TCE.exe
  Tools\
    FFmpeg\bin\ffmpeg.exe
    FFmpeg\bin\ffprobe.exe
    Tesseract\tesseract.exe
    Tesseract\tessdata\eng.traineddata
    VLC\libvlc.dll
    VLC\libvlccore.dll
    VLC\plugins\...
    VLC\vlc.exe
  THIRD-PARTY-NOTICES.txt
```

Select Both, Organizer, Editor or Custom. FFmpeg is shared and selected by default
for either app. VLC is default for Editor; Tesseract is default for Organizer
when packaged. Deselect any tools you prefer to supply yourself. An installation
with omitted tools may not support all tasks until configured in Settings.

Online: download official version-pinned 7z archives before any program file is
installed, verify both SHA-256 hashes, extract into Inno Setup's temporary folder
and validate required paths. Install the complete archives' contents (normalized
top folder) via Inno's tracked file entries. Offline: the same archives are
embedded, then extracted and verified at installation. Neither mode runs
FFmpeg/VLC/Tesseract installers, changes PATH, registers VLC, or installs a
global player. HTTPS certificates are not bypassed. No automatic provider
substitution or latest-release refresh.

Tesseract: the build stages the locally approved installed engine EXE, colocated
DLLs, English trained data (plus OSD/configs if present), available notices and
a manifest of exact binary hashes. Its uninstaller and unrelated tools are
not copied or run. The build tests execution with the staged English data and
isolated PATH. This is not a full clean-VM dependency proof; verify on the
second PC. Runtime dependencies and corresponding source/notice obligations
for the actual Windows build must be reviewed. Tesseract is not downloaded in
this package by default.

## Default tools and overrides

Both apps discover the sibling `Tools` tree ahead of an app-local Tools tree,
then system/PATH locations where applicable. FFmpeg handles both flat and
`bin` layouts. TCO FFprobe defaults to the FFmpeg sibling if the field is blank.
TCE pairs auto-discovered FFprobe with the selected FFmpeg directory when no
explicit FFprobe is saved. New settings use the colocated executables by default.
On a development machine with already configured paths, explicitly saved
paths are preserved even if the installer supplies different tools.

Settings > **Use bundled tools** sets the fields to local bundled paths; Save
applies the change. Browse to use a different FFmpeg, FFprobe, Tesseract or
64-bit VLC 3.x folder. The bundle button is disabled if the applicable tool
set is incomplete; individual Browse controls remain usable.
OCR checks and recognition pass the executable's adjacent tessdata directory
when it contains English data, avoiding global TESSDATA_PREFIX interference.
TCE loads LibVLC directly; the portable VLC executable is included for the
complete upstream package, not necessary for preview. No global VLC install
required. Existing separately installed VLC remains available as a custom choice.

Production uses `%LOCALAPPDATA%\TrailCamSuite\TCO` and `...\TCE`.
Future 2.x versions share these directories. On first launch, each app offers
to copy compatible 2.0-dev settings and known legacy AppData history. This
runs in the actual user's context, not the elevated installer's. Earlier
folders, registry preferences, sessions and recordings are not removed or
modified. Legacy registry preferences are not imported; legacy recovery
snapshots remain in their original locations. Choosing No starts fresh.
Valid external tool paths are preserved; beta bundled-tool paths are remapped.
Uninstall beta before installing production. If 1.x occupies the default
Program Files directory, uninstall 1.x first or select a clean alternate
directory. Setup will never overwrite an unmarked, nonempty directory.

## Verification and redistribution before publication

Pinned versions, checksums and URLs are in TrailCamSuite.iss and
THIRD-PARTY-NOTICES.txt. Sources:
- https://github.com/GyanD/codexffmpeg/releases/expanded_assets/9.1
- https://get.videolan.org/vlc/3.0.24/win64/vlc-3.0.24-win64.7z
- https://github.com/videolan/vlc/blob/master/README.md
- https://docs.videolan.me/vlc-user/en/support/faq/legalconcerns.html
- https://github.com/tesseract-ocr/tesseract
- https://github.com/tesseract-ocr/tessdata
- https://jrsoftware.org/ishelp/topic_isxfunc_createdownloadpage.htm
- https://jrsoftware.org/ishelp/topic_isxfunc_createextractionpage.htm

Gyan Full is GPLv3; VideoLAN's engine is LGPL, portable VLC includes GPL and
other separately licensed components. Tesseract and tessdata are Apache-2.0,
but a particular Windows build's DLLs may have other licenses. Preserve
notices and provide the corresponding source/materials required for the exact
binaries before redistribution (especially offline builds). The online build
fetches untouched media archives from their providers; tool licenses still
apply. Review the .NET publish notices too. No third-party binaries are present
in the source ZIP. The user builds privately; do not upload the installer to GitHub
before these obligations and clean-system verification have been addressed.

## Production acceptance sequence

1. Build and run the online installer on the workstation in the production
   directory. Verify both apps launch and versions match.
2. On a clean Windows x64 machine/VM without preinstalled dependencies, verify
   the default paths, TCO dependency test and a real OCR video, TCE VLC playback,
   scrubbing, CPU encode, NVENC H.264/HEVC, individual export and cancellation.
3. On Ryzen 5 5600/RTX 2060 test CPU fallback, unsupported AV1 hardware encoding
   reporting, and source-copy integrity.
4. On a machine with prior standalone VLC/FFmpeg/Tesseract and 1.x, choose
   custom paths, restart, reinstall 2.0, and ensure no explicit path was changed.
   Switch to bundled tools and verify both apps use the Tools directory.
5. Test editor-only, organizer-only, offline mode, and canceled download.
   A deliberately incorrect hash must stop before program files are installed.
6. Uninstall 2.0; check old apps, tool installations, settings, sessions and
   historical reports are untouched. Reinstall; the user settings should return.
7. If retaining v1.x during comparison, use a separate production installation directory.
8. Test Explorer .tce session opening and association removal; confirm Destination opens on reinstall and retain the existing install directory.

The authoring environment could not run .NET/WPF or Inno Setup. For actual Windows build and validation, use the [production acceptance checklist](../Documentation/Release-2.0.0-Acceptance.md). Final screenshots show both applications at 2.0.0 and the destination and association pages; they do not establish every test or redistribution-review result.
