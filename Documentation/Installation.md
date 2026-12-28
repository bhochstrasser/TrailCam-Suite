# Installing TrailCam Suite 2.0.0

[Home](../README.md) · [Organizer](TCO-User-Guide.md) · [Editor](TCE-User-Guide.md) · [Dependencies](../DEPENDENCIES.md)

The unified installer installs either or both applications on Windows x64. Published applications are self-contained; there is no separate .NET runtime setup. Windows 10 22H2 (build 19045) or Windows 11 x64 is required.

## 1. Download and verify

From [GitHub Releases](https://github.com/bhochstrasser/TrailCam-Suite/releases), download the v2.0.0 installer and its matching `.sha256.txt` file. The standard installer is `TrailCamSuite-2.0.0-Online-x64.exe`; selected FFmpeg and VLC archives are downloaded during setup. An offline variant, if provided, embeds those pinned archives.

In PowerShell from your download folder:

```powershell
Get-FileHash .\TrailCamSuite-2.0.0-Online-x64.exe -Algorithm SHA256
Get-Content .\TrailCamSuite-2.0.0-Online-x64.exe.sha256.txt
```

Compare the hash exactly (case-insensitive). If it differs, do not run the file. Use the release's matching filename if you downloaded a different variant. Keep enough space for the apps, media tools and extraction.

## 2. Install

Run the verified EXE and approve Windows elevation for the installation. Review the project license.

![License agreement](Screenshots/Setup-01-License.png)

Choose the installation location; the default is `C:\Program Files\TrailCam Suite`. Reinstalling shows the previous location by default; keep that location when upgrading.

![Select destination location](Screenshots/Setup-08-Destination.png)

**Important for 1.x users:** Setup does not install over an unmarked nonempty directory. If the default directory contains the original C++ suite, uninstall 1.x first or choose a separate empty folder to keep the old and new versions side by side. Back up your sessions, original media and user data first. Close both apps before installing.

![Protection against overwriting a legacy installation](Screenshots/Setup-13-LegacyProtection.png)

Select both applications, Organizer only, Editor only, or a custom selection. FFmpeg/FFprobe is shared; VLC is for Editor playback; Tesseract with English data is for Organizer OCR. Deselect a dependency only if you plan to configure a compatible external copy.

![Select applications and shared tools](Screenshots/Setup-02-Components.png)

Under Additional Tasks, optionally create desktop shortcuts. When Editor is selected, tick **Register TrailCam Editor for .tce session files** to add the 2.x association.

![Additional Tasks and optional .tce file association](Screenshots/Setup-03-Tasks.png)

The registration adds an Open With choice and sets the default only if no machine default exists. If Windows or a legacy version already has a default, choose the new Editor using **Open with → Choose another app** and set it as your preferred default if desired. It is not necessary to register files in order to open sessions from TCE.

Review the installation summary and click Install.

![Ready to install](Screenshots/Setup-09-ReadyToInstall.png)

The online installer downloads the selected version-pinned FFmpeg and VLC archives, verifies SHA-256 checksums and extracts them into temporary storage before installing program files. Offline setup extracts and verifies embedded archives. The usual Tesseract runtime is staged in the package when built. Setup does not install separate global media players or change PATH. No separate reuse/verification confirmation is needed.

![Preparing selected media tools](Screenshots/Setup-04-Dependencies.png)

Finish the installation. The completion page offers optional launch actions for the installed applications.

![Installation complete](Screenshots/Setup-05-Complete.png)

Find installed apps and the uninstaller in the Start menu. Desktop shortcuts appear only if selected.

![TrailCam Suite Start menu entries](Screenshots/Setup-06-StartMenu.png)

Windows Installed apps displays the suite entry.

![TrailCam Suite in Installed apps](Screenshots/Setup-07-InstalledApps.png)

## 3. First launch and migration

Each application stores production 2.x settings per Windows account under:

```text
%LOCALAPPDATA%\TrailCamSuite\TCO
%LOCALAPPDATA%\TrailCamSuite\TCE
```

On first launch, the apps may offer migration when compatible 2.0 development settings or known legacy AppData history are detected. Accept to copy supported settings/history where available; decline to start fresh. The source folders are not deleted or moved. Legacy registry preferences are not imported, and unsupported legacy recovery snapshots stay in their old folders. Compatible 2.0 saved tool paths remain in use, with beta-bundled paths remapped when available.

![Organizer first-launch migration](Screenshots/Setup-10-TCOMigration.png)

![Editor first-launch migration](Screenshots/Setup-11-TCEMigration.png)

If you installed beta separately, close and uninstall beta while retaining its user data before installing production. Confirm that your intended profiles/tools/history are present; recalibrate or reselect settings as needed. TCE can reopen compatible older .tce sessions using the original recordings or verified relinked paths.

## 4. Verify tools

The default shared folder is `<installation directory>\Tools`. Each application's Settings supports **Test dependencies**, custom paths and **Use bundled tools** when complete. See [Dependencies](../DEPENDENCIES.md). Run the checks, then scan a small representative batch in Organizer and open a recording in Editor. Try double-clicking a known saved .tce file if registered.

## 5. Upgrade, repair and uninstall

Close both applications before rerunning Setup. For 2.x reinstall/upgrade use the existing directory. Use Windows **Settings → Apps → Installed apps → TrailCam Suite → Uninstall**, or the Start menu Uninstall entry. The installer owns its tracked files, does not remove separate 1.x apps or global tool installs, and retains per-user data and source media. Uninstall removes the suite's optional 2.x association without deleting another application's default; Windows may retain an existing per-user default choice.

Back up session files, settings, profiles, logs and source recordings before major changes. To clean user settings manually, first close the apps and rename/copy the relevant LocalAppData folder rather than deleting it without a backup.

For source builds, online/offline packaging and validation see [BUILD.md](../BUILD.md) and [Installer build and deployment](../Installer/README.md).
