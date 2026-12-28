; TrailCam Suite 2.0.0 — Inno Setup 6.5+ x64-mode installer
; Run Build-Installer.ps1 to prepare the self-contained applications and optional offline media.
#define SuiteVersion "2.0.0"
#define FFmpegFile "ffmpeg-9.1-full_build.7z"
#define FFmpegURL "https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-full_build.7z"
#define FFmpegSHA "1a86f2c8b51b4990ae9a0b0f8bd4f345f5c79389d293ac3fda128a58ec507b16"
#define VLCFile "vlc-3.0.24-win64.7z"
#define VLCURL "https://download.videolan.org/pub/vlc/3.0.24/win64/vlc-3.0.24-win64.7z"
#define VLCSHA "1ed59c09152e78aff84663fa76efab26057716576db74332858810e5ef54ae1f"
[Setup]
; Stable 2.x AppId; do not claim legacy or beta installation ownership.
AppId={{6E7A444F-BC24-4D84-A331-589E5D7C9C06}
AppName=TrailCam Suite
AppVersion={#SuiteVersion}
ChangesAssociations=yes
AppVerName=TrailCam Suite {#SuiteVersion}
AppPublisher=Bryan Hochstrasser
AppPublisherURL=https://github.com/bhochstrasser/TrailCam-Suite
DefaultDirName={autopf}\TrailCam Suite
DisableDirPage=no
DefaultGroupName=TrailCam Suite
DisableProgramGroupPage=yes
OutputDir=output
#ifdef OfflineMedia
OutputBaseFilename=TrailCamSuite-{#SuiteVersion}-Offline-x64
#else
OutputBaseFilename=TrailCamSuite-{#SuiteVersion}-Online-x64
#endif
SetupIconFile=TCS.ico
UninstallDisplayIcon={app}\TCS.ico
LicenseFile=..\LICENSE
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.19045
PrivilegesRequired=admin
CloseApplications=yes
RestartApplications=no
ArchiveExtraction=basic
UninstallDisplayName=TrailCam Suite {#SuiteVersion}
; All selected installed files are tracked by Inno Setup. No broad uninstall deletion.
[Types]
Name: "full"; Description: "Both applications and available tools"
Name: "organizer"; Description: "TrailCam Organizer and OCR tools"
Name: "editor"; Description: "TrailCam Editor and video tools"
Name: "custom"; Description: "Custom selection"; Flags: iscustom
[Components]
Name: "tco"; Description: "TrailCam Organizer"; Types: full organizer custom
Name: "tce"; Description: "TrailCam Editor"; Types: full editor custom
Name: "ffmpeg"; Description: "FFmpeg and FFprobe 9.1 Full (shared)"; Types: full organizer editor custom; ExtraDiskSpaceRequired: 300000000
Name: "vlc"; Description: "VLC 3.0.24 x64 portable runtime"; Types: full editor custom; ExtraDiskSpaceRequired: 200000000
#ifndef ExternalTesseract
Name: "tesseract"; Description: "Tesseract OCR with English data (shared)"; Types: full organizer custom
#endif
[Tasks]
Name: "desktopicons"; Description: "Create desktop shortcuts"; GroupDescription: "Additional shortcuts:"; Flags: unchecked
Name: "tceAssoc"; Description: "Register TrailCam Editor for .tce session files"; GroupDescription: "Windows file associations:"; Components: tce; Flags: unchecked
[Files]
Source: "TCS.ico"; DestDir: "{app}"; Flags: ignoreversion
Source: "build\TCO\*"; DestDir: "{app}\TrailCam Organizer"; Components: tco; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "build\TCE\*"; DestDir: "{app}\TrailCam Editor"; Components: tce; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "build\installation-marker.txt"; DestDir: "{app}"; Flags: ignoreversion
#ifndef ExternalTesseract
Source: "build\Tesseract\*"; DestDir: "{app}\Tools\Tesseract"; Components: tesseract; Flags: ignoreversion recursesubdirs createallsubdirs
#endif
#ifdef OfflineMedia
Source: "build\archives\{#FFmpegFile}"; Flags: dontcopy
Source: "build\archives\{#VLCFile}"; Flags: dontcopy
#endif
; Extract to a private temporary directory BEFORE installing any program files.
; ExternalSize prevents the wizard from trying to enumerate yet-unextracted files at startup.
Source: "{tmp}\tcs-media\ffmpeg-9.1-full_build\*"; DestDir: "{app}\Tools\FFmpeg"; Components: ffmpeg; Flags: external ignoreversion recursesubdirs createallsubdirs; ExternalSize: 300000000
Source: "{tmp}\tcs-media\vlc-3.0.24\*"; DestDir: "{app}\Tools\VLC"; Components: vlc; Flags: external ignoreversion recursesubdirs createallsubdirs; ExternalSize: 200000000
#ifdef RedistributionNotices
Source: "build\RedistributionNotices\*"; DestDir: "{app}\ThirdParty"; Flags: ignoreversion recursesubdirs createallsubdirs
#endif
[Icons]
Name: "{group}\TrailCam Organizer"; Filename: "{app}\TrailCam Organizer\TCO.exe"; WorkingDir: "{app}\TrailCam Organizer"; Components: tco
Name: "{group}\TrailCam Editor"; Filename: "{app}\TrailCam Editor\TCE.exe"; WorkingDir: "{app}\TrailCam Editor"; Components: tce
Name: "{group}\Uninstall TrailCam Suite"; Filename: "{uninstallexe}"
Name: "{autodesktop}\TrailCam Organizer"; Filename: "{app}\TrailCam Organizer\TCO.exe"; WorkingDir: "{app}\TrailCam Organizer"; Components: tco; Tasks: desktopicons
Name: "{autodesktop}\TrailCam Editor"; Filename: "{app}\TrailCam Editor\TCE.exe"; WorkingDir: "{app}\TrailCam Editor"; Components: tce; Tasks: desktopicons
[Registry]
; Use a 2.x-specific ProgID so legacy installs can coexist. Do not change a
; user's existing default or Windows UserChoice. A fresh .tce gets TCE as its default.
Root: HKLM; Subkey: "Software\Classes\TrailCamSuite.2.TceSession"; ValueType: string; ValueName: ""; ValueData: "TrailCam Editor Session"; Components: tce; Tasks: tceAssoc; Flags: uninsdeletekey
Root: HKLM; Subkey: "Software\Classes\TrailCamSuite.2.TceSession\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\TrailCam Editor\TCE.exe,0"; Components: tce; Tasks: tceAssoc
Root: HKLM; Subkey: "Software\Classes\TrailCamSuite.2.TceSession\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\TrailCam Editor\TCE.exe"" ""%1"""; Components: tce; Tasks: tceAssoc
Root: HKLM; Subkey: "Software\Classes\.tce\OpenWithProgids"; ValueType: string; ValueName: "TrailCamSuite.2.TceSession"; ValueData: ""; Components: tce; Tasks: tceAssoc; Flags: uninsdeletevalue
Root: HKLM; Subkey: "Software\Classes\.tce"; ValueType: string; ValueName: ""; ValueData: "TrailCamSuite.2.TceSession"; Components: tce; Tasks: tceAssoc; Flags: createvalueifdoesntexist
[Run]
Filename: "{app}\TrailCam Organizer\TCO.exe"; Description: "Launch TrailCam Organizer"; Flags: nowait postinstall skipifsilent unchecked runasoriginaluser; Components: tco
Filename: "{app}\TrailCam Editor\TCE.exe"; Description: "Launch TrailCam Editor"; Flags: nowait postinstall skipifsilent unchecked runasoriginaluser; Components: tce

[Code]
var
  DownloadPage: TDownloadWizardPage;
  ExtractPage: TExtractionWizardPage;

function IsNonEmptyDirectory(const Dir: String): Boolean;
var F: TFindRec;
begin
  Result := False;
  if FindFirst(AddBackslash(Dir) + '*', F) then
  begin
    try
      repeat
        if (F.Name <> '.') and (F.Name <> '..') then
        begin
          Result := True;
          Exit;
        end;
      until not FindNext(F);
    finally
      FindClose(F);
    end;
  end;
end;

function IsProductionTarget(const Dir: String): Boolean;
var Marker: AnsiString;
begin
  Result := not IsNonEmptyDirectory(Dir);
  if not Result then
    if LoadStringFromFile(AddBackslash(Dir) + 'installation-marker.txt', Marker) then
      Result := Pos('TrailCamSuite-Production-6E7A444F', String(Marker)) = 1;
end;

procedure InitializeWizard;
begin
  DownloadPage := CreateDownloadPage('Downloading media tools',
    'Setup verifies the pinned SHA-256 checksums before installing the selected tools.', nil);
  DownloadPage.ShowBaseNameInsteadOfUrl := True;
  ExtractPage := CreateExtractionPage('Preparing media tools',
    'Extracting the verified archives to temporary storage.', nil);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if CurPageID = wpSelectDir then
    if not IsProductionTarget(WizardDirValue) then
    begin
      MsgBox('Choose an empty directory or the existing TrailCam Suite installation. Setup will not install over a 1.x or unrelated folder.', mbError, MB_OK);
      Result := False;
    end;
  if CurPageID = wpSelectComponents then
    if not (WizardIsComponentSelected('tco') or WizardIsComponentSelected('tce')) then
    begin
      MsgBox('Select at least one TrailCam application.', mbError, MB_OK);
      Result := False;
    end;
end;

procedure VerifyArchive(const Name, Expected: String);
var FileName: String;
begin
  FileName := ExpandConstant('{tmp}\') + Name;
  if not FileExists(FileName) then
    RaiseException('Missing archive: ' + Name);
  if CompareText(GetSHA256OfFile(FileName), Expected) <> 0 then
    RaiseException('SHA-256 verification failed: ' + Name);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var Stage, FfRoot, VlcRoot: String;
begin
  Result := '';
  NeedsRestart := False;
  try
    if not IsProductionTarget(WizardDirValue) then
      RaiseException('Choose an empty or existing production installation directory.');
    if not (WizardIsComponentSelected('tco') or WizardIsComponentSelected('tce')) then
      RaiseException('Select at least one TrailCam application.');
    Stage := ExpandConstant('{tmp}\tcs-media');
    if not ForceDirectories(Stage) then
      RaiseException('Could not create temporary extraction folder.');
#ifdef OfflineMedia
    if WizardIsComponentSelected('ffmpeg') then
      ExtractTemporaryFile('{#FFmpegFile}');
    if WizardIsComponentSelected('vlc') then
      ExtractTemporaryFile('{#VLCFile}');
#else
    DownloadPage.Clear;
    if WizardIsComponentSelected('ffmpeg') then
      DownloadPage.Add('{#FFmpegURL}', '{#FFmpegFile}', '{#FFmpegSHA}');
    if WizardIsComponentSelected('vlc') then
      DownloadPage.Add('{#VLCURL}', '{#VLCFile}', '{#VLCSHA}');
    if WizardIsComponentSelected('ffmpeg') or WizardIsComponentSelected('vlc') then
    begin
      DownloadPage.Show;
      try
        DownloadPage.Download;
      finally
        DownloadPage.Hide;
      end;
    end;
#endif
    ExtractPage.Clear;
    if WizardIsComponentSelected('ffmpeg') then
    begin
      VerifyArchive('{#FFmpegFile}', '{#FFmpegSHA}');
      ExtractPage.Add(ExpandConstant('{tmp}\{#FFmpegFile}'), Stage, True);
    end;
    if WizardIsComponentSelected('vlc') then
    begin
      VerifyArchive('{#VLCFile}', '{#VLCSHA}');
      ExtractPage.Add(ExpandConstant('{tmp}\{#VLCFile}'), Stage, True);
    end;
    if WizardIsComponentSelected('ffmpeg') or WizardIsComponentSelected('vlc') then
    begin
      ExtractPage.Show;
      try
        ExtractPage.Extract;
      finally
        ExtractPage.Hide;
      end;
    end;
    if WizardIsComponentSelected('ffmpeg') then
    begin
      FfRoot := Stage + '\ffmpeg-9.1-full_build\bin';
      if not (FileExists(FfRoot + '\ffmpeg.exe') and FileExists(FfRoot + '\ffprobe.exe')) then
        RaiseException('FFmpeg archive layout did not match the pinned package.');
    end;
    if WizardIsComponentSelected('vlc') then
    begin
      VlcRoot := Stage + '\vlc-3.0.24';
      if not (FileExists(VlcRoot + '\libvlc.dll') and FileExists(VlcRoot + '\libvlccore.dll') and DirExists(VlcRoot + '\plugins')) then
        RaiseException('VLC archive layout did not match the pinned package.');
    end;
  except
    Result := 'Tool preparation failed. No program files have been installed by this attempt.' + #13#10 + GetExceptionMessage;
  end;
end;

// Remove the default only if it still belongs to this installation. Do not
// remove another application's default, the extension key, or UserChoice.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var CurrentProgId: String;
begin
  if CurUninstallStep = usUninstall then
    if RegQueryStringValue(HKLM, 'Software\Classes\.tce', '', CurrentProgId) then
      if CompareText(CurrentProgId, 'TrailCamSuite.2.TceSession') = 0 then
        RegDeleteValue(HKLM, 'Software\Classes\.tce', '');
end;
