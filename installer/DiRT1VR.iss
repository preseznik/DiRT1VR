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
AppId={{5E0B7C55-3D7A-4A55-9B63-2C1D01A6E1F4}
AppName=DiRT 1 VR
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
CloseApplications=no
AppMutex=DiRT1VR.Launcher
SetupLogging=yes
UninstallDisplayIcon={app}\DiRT1VR.exe

[Files]
Source: "{#Stage}\DiRT1VR.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Stage}\renderer\d3d9.dll"; DestDir: "{app}\renderer"; Flags: ignoreversion
Source: "{#Stage}\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Stage}\CHANGELOG.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Stage}\licenses\*"; DestDir: "{app}\licenses"; Flags: ignoreversion

[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"; Flags: unchecked

[Icons]
Name: "{autoprograms}\DiRT 1 VR"; Filename: "{app}\DiRT1VR.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\DiRT 1 VR"; Filename: "{app}\DiRT1VR.exe"; WorkingDir: "{app}"; Tasks: desktopicon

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
  Result := True;
end;
