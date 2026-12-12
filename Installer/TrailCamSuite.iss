; TrailCam Suite 1.0.3 - Inno Setup 7, native x64 installer.
; Save in Source\Installer. Build both Visual Studio x64 Release projects first.
; Keep this AppId unchanged in all subsequent versions.
#define SuiteName "TrailCam Suite"
#define SuiteVersion "1.0.3"
#define FileVersion "1.0.3.0"
#define Publisher "Bryan Hochstrasser"
#define RepoURL "https://github.com/bhochstrasser/TrailCam-Suite"
#define TceProgID "TrailCamSuite.Editor.Session"

[Setup]
AppId={{9B311D63-1B05-4DE4-83E6-AD046E91BC71}
AppName={#SuiteName}
AppVersion={#SuiteVersion}
AppVerName={#SuiteName} {#SuiteVersion}
AppPublisher={#Publisher}
AppPublisherURL={#RepoURL}
AppSupportURL={#RepoURL}/issues
AppUpdatesURL={#RepoURL}/releases
DefaultDirName={autopf}\{#SuiteName}
DefaultGroupName={#SuiteName}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
SetupArchitecture=x64
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0
ChangesAssociations=yes
Uninstallable=yes
UninstallDisplayIcon={app}\TrailCamSuite.ico
UninstallLogging=yes
CloseApplications=yes
RestartApplications=no
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
OutputDir=Output
OutputBaseFilename=TrailCamSuite-{#SuiteVersion}-x64-Setup
SetupIconFile=..\TrailCamOrganizer\TCO.ico
VersionInfoVersion={#FileVersion}
VersionInfoProductVersion={#FileVersion}
VersionInfoCompany={#Publisher}
VersionInfoDescription=TrailCam Suite Setup
VersionInfoProductName={#SuiteName}
VersionInfoCopyright=Copyright (c) 2026 Bryan Hochstrasser

[Types]
Name: "full"; Description: "Both applications"
Name: "organizer"; Description: "TrailCam Organizer only"
Name: "editor"; Description: "TrailCam Editor only"
Name: "custom"; Description: "Custom installation"; Flags: iscustom

[Components]
Name: "tco"; Description: "TrailCam Organizer (TCO)"; Types: full organizer custom
Name: "tce"; Description: "TrailCam Editor (TCE)"; Types: full editor custom

[Tasks]
Name: "tcoDesktop"; Description: "TrailCam Organizer"; GroupDescription: "Desktop shortcuts:"; Components: tco; Flags: unchecked
Name: "tceDesktop"; Description: "TrailCam Editor"; GroupDescription: "Desktop shortcuts:"; Components: tce; Flags: unchecked
Name: "tceAssoc"; Description: "Register TrailCam Editor for .tce session files"; GroupDescription: "Windows file associations:"; Components: tce

[Files]
Source: "..\TrailCamOrganizer\x64\Release\TrailCamOrganizer.exe"; DestDir: "{app}"; DestName: "TCO.exe"; Components: tco
Source: "..\TrailCamEditor\x64\Release\TrailCamEditor.exe"; DestDir: "{app}"; DestName: "TCE.exe"; Components: tce
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\TrailCamOrganizer\TCO.ico"; DestDir: "{app}"; DestName: "TrailCamSuite.ico"; Flags: ignoreversion

[Icons]
Name: "{group}\TrailCam Organizer"; Filename: "{app}\TCO.exe"; WorkingDir: "{app}"; Components: tco
Name: "{group}\TrailCam Editor"; Filename: "{app}\TCE.exe"; WorkingDir: "{app}"; Components: tce
Name: "{group}\Uninstall TrailCam Suite"; Filename: "{uninstallexe}"
Name: "{autodesktop}\TrailCam Organizer"; Filename: "{app}\TCO.exe"; WorkingDir: "{app}"; Components: tco; Tasks: tcoDesktop
Name: "{autodesktop}\TrailCam Editor"; Filename: "{app}\TCE.exe"; WorkingDir: "{app}"; Components: tce; Tasks: tceDesktop

[Registry]
; Register as an available handler; never override UserChoice or another default.
; Remove only our own entries. Do not remove the shared .tce extension key.
Root: HKLM; Subkey: "Software\Classes\.tce\OpenWithProgids"; ValueType: string; ValueName: "{#TceProgID}"; ValueData: ""; Flags: uninsdeletevalue; Components: tce; Tasks: tceAssoc
Root: HKLM; Subkey: "Software\Classes\{#TceProgID}"; ValueType: string; ValueData: "TrailCam Editor Session"; Flags: uninsdeletekey; Components: tce; Tasks: tceAssoc
Root: HKLM; Subkey: "Software\Classes\{#TceProgID}\DefaultIcon"; ValueType: string; ValueData: """{app}\TCE.exe"",0"; Components: tce; Tasks: tceAssoc
Root: HKLM; Subkey: "Software\Classes\{#TceProgID}\shell\open\command"; ValueType: string; ValueData: """{app}\TCE.exe"" ""%1"""; Components: tce; Tasks: tceAssoc
Root: HKLM; Subkey: "Software\TrailCamSuite\Editor\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "TrailCam Editor"; Flags: uninsdeletekey; Components: tce; Tasks: tceAssoc
Root: HKLM; Subkey: "Software\TrailCamSuite\Editor\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Review, trim and compile trail camera recordings."; Components: tce; Tasks: tceAssoc
Root: HKLM; Subkey: "Software\TrailCamSuite\Editor\Capabilities"; ValueType: string; ValueName: "ApplicationIcon"; ValueData: "{app}\TCE.exe,0"; Components: tce; Tasks: tceAssoc
Root: HKLM; Subkey: "Software\TrailCamSuite\Editor\Capabilities\FileAssociations"; ValueType: string; ValueName: ".tce"; ValueData: "{#TceProgID}"; Components: tce; Tasks: tceAssoc
Root: HKLM; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "TrailCam Editor"; ValueData: "Software\TrailCamSuite\Editor\Capabilities"; Flags: uninsdeletevalue; Components: tce; Tasks: tceAssoc

[Run]
Filename: "{app}\TCO.exe"; Description: "Launch TrailCam Organizer"; WorkingDir: "{app}"; Flags: postinstall nowait skipifsilent unchecked runasoriginaluser; Components: tco
Filename: "{app}\TCE.exe"; Description: "Launch TrailCam Editor"; WorkingDir: "{app}"; Flags: postinstall nowait skipifsilent unchecked runasoriginaluser; Components: tce

[Code]
// Advisory checks only. Never execute or download a third-party tool while elevated.
// PATH here is Setup's environment, which may differ from the interactive user's.
// A missing result does not prove a tool is absent; custom paths are supported in the apps.
function NextButtonClick(CurPageID: Integer): Boolean;
var
  FF, Tess, Vlc, Missing: String;
begin
  Result := True;
  if (CurPageID <> wpReady) or WizardSilent then
    Exit;

  if not (WizardIsComponentSelected('tco') or WizardIsComponentSelected('tce')) then
  begin
    MsgBox('Select at least one TrailCam application.', mbInformation, MB_OK);
    Result := False;
    Exit;
  end;

  Missing := '';
  FF := FileSearch('ffmpeg.exe', GetEnv('PATH'));
  if FF = '' then
    Missing := Missing + #13#10 + '- FFmpeg (not found on Setup PATH)';

  if WizardIsComponentSelected('tco') then
  begin
    Tess := FileSearch('tesseract.exe', GetEnv('PATH'));
    if Tess = '' then
      Tess := ExpandConstant('{commonpf64}\Tesseract-OCR\tesseract.exe');
    if not FileExists(Tess) then
      Missing := Missing + #13#10 + '- Tesseract OCR (not found on PATH or in the standard folder)';
  end;

  if WizardIsComponentSelected('tce') then
  begin
    if FF = '' then
      Missing := Missing + #13#10 + '- FFprobe (FFmpeg folder not detected)'
    else if not FileExists(AddBackslash(ExtractFileDir(FF)) + 'ffprobe.exe') then
      Missing := Missing + #13#10 + '- FFprobe (not found beside FFmpeg)';

    Vlc := ExpandConstant('{commonpf64}\VideoLAN\VLC');
    if not (FileExists(AddBackslash(Vlc) + 'libvlc.dll') and
            FileExists(AddBackslash(Vlc) + 'libvlccore.dll') and
            DirExists(AddBackslash(Vlc) + 'plugins')) then
      Missing := Missing + #13#10 + '- VLC (standard 64-bit installation not detected)';
  end;

  if Missing <> '' then
    MsgBox('Some required external-tool locations could not be detected:' + #13#10 +
      Missing + #13#10#13#10 +
      'You can continue. Existing custom paths and preferences are preserved. ' +
      'If needed, install the tools separately and select their locations in the applications.' + #13#10#13#10 +
      'TrailCam Organizer requires English Tesseract data. TrailCam Editor requires 64-bit VLC 3.x; ' +
      'direct compilation requires an NVIDIA GPU supporting the selected NVENC codec.' + #13#10#13#10 +
      'Setup does not verify tool versions, architecture, codec support or runtime operation.',
      mbInformation, MB_OK);
end;

// No [UninstallDelete] rules: never remove user settings, sessions, recordings,
// history, recovery snapshots, logs, or unrelated files in the installation folder.
