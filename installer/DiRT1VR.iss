; DiRT 1 VR installer (Inno Setup 7). Built by tools/package.ps1, which passes Stage and
; PackageVersion. Installs the launcher for the current user; the launcher finds the DiRT folder
; itself and puts the renderer into it only while a session runs, so setup never touches the game.
#ifndef Stage
  #error Stage must point to the staged package
#endif
#ifndef PackageVersion
  #error PackageVersion must be supplied by tools/package.ps1
#endif
[Setup]
#ifdef TestInstall
; The package check's own install (a temporary folder): another app id and name, so it never
; touches the player's installed DiRT 1 VR or its uninstall entry.
AppId={{5E0B7C55-3D7A-4A55-9B63-2C1D01A6E1F5}
AppName=DiRT 1 VR package check
#else
AppId={{5E0B7C55-3D7A-4A55-9B63-2C1D01A6E1F4}
AppName=DiRT 1 VR
#endif
AppVersion={#PackageVersion}
AppPublisher=preseznik
AppPublisherURL=https://github.com/preseznik/DiRT1VR
DefaultDirName={autopf}\DiRT1VR
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#Stage}\..
OutputBaseFilename=DiRT1VR-{#PackageVersion}-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\launcher\assets\DiRT1VR.ico
CloseApplications=no
AppMutex=DiRT1VR.Launcher
SetupLogging=yes
UninstallDisplayIcon={app}\DiRT1VR.exe

[Files]
; Everything tools/package.ps1 staged (the launcher, its 64-bit controller capture driving_input.dll,
; the renderer, docs, licences): the package check installs Setup into a folder and compares it
; with the stage, so a file the launcher needs cannot be left out again.
Source: "{#Stage}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"; Flags: unchecked

#ifndef TestInstall
[Icons]
Name: "{autoprograms}\DiRT 1 VR"; Filename: "{app}\DiRT1VR.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\DiRT 1 VR"; Filename: "{app}\DiRT1VR.exe"; WorkingDir: "{app}"; Tasks: desktopicon
#endif

[Run]
Filename: "{app}\DiRT1VR.exe"; Description: "Open DiRT 1 VR"; Flags: nowait postinstall skipifsilent

[Code]
// Before an update or reinstall overwrites the launcher: it must be closed, and an unfinished
// session's files must be put back (the old launcher does that), or Setup stops.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  Result := '';
  if CheckForMutexes('DiRT1VR.Launcher') then
  begin
    Result := 'Close DiRT 1 VR (and the game), then run Setup again.';
    exit;
  end;
  if FileExists(ExpandConstant('{app}\DiRT1VR.exe')) then
    if not Exec(ExpandConstant('{app}\DiRT1VR.exe'), '--recover-all', ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, ResultCode) or (ResultCode <> 0) then
      Result := 'An unfinished DiRT 1 VR session left files in the game folder that could not be put back. Open DiRT 1 VR and click Restore original files, then run Setup again.';
end;

// Before removing the launcher, put back anything an unfinished session left in a game folder
// (the renderer's d3d9.dll, the game's resolution setting).
function InitializeUninstall(): Boolean;
var
  ResultCode: Integer;
begin
  Result := False;
  if CheckForMutexes('DiRT1VR.Launcher') then
  begin
    MsgBox('Close DiRT 1 VR (and the game) before uninstalling.', mbError, MB_OK);
    exit;
  end;
  if not Exec(ExpandConstant('{app}\DiRT1VR.exe'), '--recover-all', ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, ResultCode) or (ResultCode <> 0) then
  begin
    MsgBox('DiRT 1 VR could not restore the files of an unfinished session. Open DiRT 1 VR and click Restore original files, then uninstall again.', mbError, MB_OK);
    exit;
  end;
  // Asked, never assumed (a silent uninstall keeps everything): the session logs and downloaded
  // installers go to the Recycle Bin. Settings, seat positions, driving controls and game profiles
  // always stay, for a reinstall.
  if not UninstallSilent then
    if MsgBox('Also move DiRT 1 VR''s session logs and downloaded installers to the Recycle Bin?' + #13#10#13#10 +
              'Your DiRT 1 VR settings, seat positions, driving controls and game profiles are kept either way, and DiRT''s own saves and settings are never touched.',
              mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then
      Exec(ExpandConstant('{app}\DiRT1VR.exe'), '--cleanup-uninstall', ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Result := True;
end;
