; CollabKeys - per-user installer for Inno Setup 6/7.
[Setup]
AppId=BigXPT.CollaborationKeys
AppName=CollabKeys
AppVersion=0.7.12
AppPublisher=BigXPT
DefaultDirName={localappdata}\Programs\BigXPT Collaboration Keys
DefaultGroupName=CollabKeys
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
AppMutex=Local\BigXPT.CollaborationKeys
MinVersion=10.0
OutputDir=dist
OutputBaseFilename=CollabKeys-Setup-0.7.12
SetupIconFile=CollabKeys.ico
UninstallDisplayIcon={app}\CollabKeys.exe
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
Uninstallable=yes
CloseApplications=no
RestartApplications=no
VersionInfoVersion=0.7.12.0
VersionInfoCompany=BigXPT
VersionInfoDescription=CollabKeys Setup

[Files]
Source: "dist\CollabKeys.exe"; DestDir: "{app}"; Flags: ignoreversion

[InstallDelete]
; Remove the old branded executable and shortcuts when upgrading the same AppId.
Type: files; Name: "{app}\BigXPT-Collaboration-Keys.exe"
Type: files; Name: "{userprograms}\BigXPT Collaboration Keys.lnk"
Type: files; Name: "{userdesktop}\BigXPT Collaboration Keys.lnk"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Icons]
Name: "{userprograms}\CollabKeys"; Filename: "{app}\CollabKeys.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\CollabKeys"; Filename: "{app}\CollabKeys.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Registry]
; Register the installed executable for this user only. Never change Windows'
; Startup apps approval settings or other applications' Run values.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "BigXPT Collaboration Keys"; ValueData: """{app}\CollabKeys.exe"""; Check: StartupRequested; Flags: uninsdeletevalue
; Explicit opt-out also removes an existing entry on upgrade.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "BigXPT Collaboration Keys"; Check: StartupNotRequested; Flags: deletevalue uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\CollabKeys.exe"; Description: "Launch CollabKeys"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; Remove our saved preference on uninstall, not on upgrade.
Type: files; Name: "{localappdata}\BigXPT\CollaborationKeys\calling-app.txt"
Type: files; Name: "{localappdata}\BigXPT\CollaborationKeys\screen-key.txt"
Type: dirifempty; Name: "{localappdata}\BigXPT\CollaborationKeys"
Type: dirifempty; Name: "{localappdata}\BigXPT"

[Code]
const
  StartupRunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  StartupValueName = 'BigXPT Collaboration Keys';
  LegacyUninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\BigXPT.CollaborationKeys_is1';

var
  StartupPage: TInputOptionWizardPage;

function ExistingInstall: Boolean;
begin
  { Same per-user AppId in all earlier installers. File checks also cover
    older installs in the original default directory. }
  Result := RegKeyExists(HKCU, LegacyUninstallKey) or
    FileExists(ExpandConstant('{localappdata}\Programs\BigXPT Collaboration Keys\CollabKeys.exe')) or
    FileExists(ExpandConstant('{localappdata}\Programs\BigXPT Collaboration Keys\BigXPT-Collaboration-Keys.exe'));
end;

function ExistingStartupEntry: Boolean;
var
  Existing: String;
begin
  Result := False;
  if RegQueryStringValue(HKCU, StartupRunKey, StartupValueName, Existing) then
    Result := Trim(Existing) <> '';
end;

procedure InitializeWizard;
begin
  StartupPage := CreateInputOptionPage(wpSelectTasks,
    'Windows startup', 'Choose how CollabKeys starts',
    'CollabKeys runs quietly in the system tray. You can change this setting at any time from its tray menu. Windows Startup apps settings may override it.',
    False, False);
  StartupPage.Add('Automatically start CollabKeys when I sign into Windows');
  { Default on for fresh installations. On upgrades use the current Run
    entry, not the previous installer's task selection (which may be stale). }
  StartupPage.Values[0] := (not ExistingInstall) or ExistingStartupEntry;
end;

function StartupRequested: Boolean;
begin
  Result := StartupPage.Values[0];
end;

function StartupNotRequested: Boolean;
begin
  Result := not StartupRequested;
end;
