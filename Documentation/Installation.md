# Installation and maintenance

[Home](../README.md) · [Dependencies](../DEPENDENCIES.md)

## Install

Suite release 1.0.6 includes TrailCam Organizer 1.0.0.0 and TrailCam Editor 1.0.6.0. Download `TrailCamSuite-1.0.6-x64-Setup.exe` and its matching `SHA256SUMS-1.0.6.txt` from the release page when available. The setup screenshots below illustrate the installation workflow; version labels in older examples may differ.

1. Obtain the x64 installer from [GitHub Releases](https://github.com/bhochstrasser/TrailCam-Suite/releases) when published, or [build it](../BUILD.md). Verify the published SHA-256 checksum if available. The initial installer is not assumed to be code-signed; if Windows warns about an unfamiliar publisher, verify its origin and checksum before deciding whether to proceed. Do not disable security protections.
2. Close any running TrailCam applications. Run the installer and approve the administrator prompt for installation into Program Files. Normal application use does not require elevation.
3. Choose an installation directory (default `C:\Program Files\TrailCam Suite`). Select both applications or either one independently.

![Setup component selection](Screenshots/Setup-02-Components.png)

4. Choose optional desktop shortcuts. If installing TCE, leave file association selected to register it as a handler for `.tce` sessions.

![Additional tasks](Screenshots/Setup-03-Tasks.png)

5. Setup checks locations of external tools relevant to the selected applications. A missing-location advisory does not block installation. Install required tools separately or configure existing custom paths inside the applications. Setup does not test versions, architecture, language data, codecs or GPU compatibility.

![Missing dependency location advisory](Screenshots/Setup-04-Dependencies.png)

6. Complete installation; optionally launch the installed applications. The [MIT license](../LICENSE) is installed alongside the executables.

![Completion page](Screenshots/Setup-05-Complete.png)

![MIT license text](Screenshots/Setup-01-License.png)

## Launch and configure

Find **TrailCam Suite** in the Start menu. TCO and TCE have their own shortcuts and executables (`TCO.exe` and `TCE.exe`).

![Start menu application group](Screenshots/Setup-06-StartMenu.png)

Use the [TCO guide](TCO-User-Guide.md) and [TCE guide](TCE-User-Guide.md) to configure dependencies and begin using the applications. If `.tce` files do not open in TCE automatically, right-click a session, choose **Open with**, select TrailCam Editor and make it the default if desired. Setup registers the handler but does not override an existing Windows default.

## Upgrade and uninstall

Close both applications before upgrades or uninstall. To upgrade, run the newer installer over the existing installation. Keep the same installation directory and select the components you want. Changing selections in an existing installation may leave previously installed components; uninstall and reinstall if switching to only one application.

To uninstall, use **Settings > Apps > Installed apps > TrailCam Suite > Uninstall** or the Start menu uninstall shortcut.

![TrailCam Suite in Installed Apps](Screenshots/Setup-07-InstalledApps.png)

The installer removes its recorded application files, shortcuts and association registrations; it does not intentionally delete personal data. Do not store recordings or sessions in the program installation folder. Back up your user data before upgrades and uninstallation.

| Data | Location |
| --- | --- |
| TCO settings, profiles, operation logs | `%LOCALAPPDATA%\TrailCamOrganizer` |
| TCE preferences, recent sessions | `HKCU\Software\TrailCamEditor` |
| TCE history and recovery | `%LOCALAPPDATA%\TrailCamEditor\History`, `CompileHistory`, `Recovery` |
| TCE logs | `%LOCALAPPDATA%\TrailCamEditor\RenderLogs`, `CompileLogs`, `Playback.log` |
| Recordings, named sessions, outputs and CSV exports | User-selected folders |

TCE starts in Light Mode when no theme preference exists. Choose **Edit > Dark Mode** to switch immediately. The setting is saved for your Windows account.

Upgrading to TCE 1.0.6 leaves existing saved sessions, preferences and compilation history in place. TCE opens older sessions. When a save upgrades a session to format 3 or 4, TCE first creates a backup beside it. To share a session with TCE 1.0.4, choose filename order A to Z and save a new copy. See [session compatibility](TCE-User-Guide.md#session-compatibility).

**Reports > Compilation history... > All sessions** reads existing local compilation logs; older records without reliable session information may appear as **Unlinked**. The activity buffer preference defaults to two seconds until changed, and existing edited or reviewed clips retain their stored buffer. See the [TCE user guide](TCE-User-Guide.md) for details.

## Troubleshooting

- **Setup cannot detect a tool:** check the tool is installed and configure its real location in the application. Setup PATH may differ from your own, and the check does not inspect saved custom paths.
- **Uninstall leaves files behind:** close both apps, inspect the remaining folder, and remove only confirmed leftover installer files if safe. Never recursively delete a folder containing personal data. A previous incomplete uninstall may leave an untracked executable. If needed inspect the uninstall log; the script enables uninstall logging.
- **Application fails to launch:** confirm Windows x64, install the correct build and check the runtime/build configuration. The intended Release builds use static MSVC runtime linking, but a fully fresh OS test has not been completed.
- **File association missing:** choose TCE through Open with or reinstall with the association task selected.

For issues, provide the application version, Windows version, selected components and sanitized logs. See [GitHub Issues](https://github.com/bhochstrasser/TrailCam-Suite/issues).
