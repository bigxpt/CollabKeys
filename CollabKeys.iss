; CollabKeys - per-user installer for Inno Setup 6/7.
[Setup]
AppId=BigXPT.CollaborationKeys
AppName=CollabKeys
AppVersion=0.7.10
AppPublisher=BigXPT
DefaultDirName={localappdata}\Programs\BigXPT Collaboration Keys
DefaultGroupName=CollabKeys
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
AppMutex=Local\BigXPT.CollaborationKeys
MinVersion=10.0
OutputDir=dist
OutputBaseFilename=CollabKeys-Setup-0.7.10
SetupIconFile=CollabKeys.ico
UninstallDisplayIcon={app}\CollabKeys.exe
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
Uninstallable=yes
CloseApplications=no
RestartApplications=no
VersionInfoVersion=0.7.10.0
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
; Do not enable startup by default. Remove only our own entry on uninstall.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "BigXPT Collaboration Keys"; Flags: uninsdeletevalue

; Preserve an enabled startup entry pointing to the previous installed executable.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "BigXPT Collaboration Keys"; ValueData: """{app}\CollabKeys.exe"""; Check: LegacyStartupEnabled; Flags: uninsdeletevalue

[Run]
Filename: "{app}\CollabKeys.exe"; Description: "Launch CollabKeys"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; Remove our saved preference on uninstall, not on upgrade.
Type: files; Name: "{localappdata}\BigXPT\CollaborationKeys\calling-app.txt"
Type: files; Name: "{localappdata}\BigXPT\CollaborationKeys\screen-key.txt"
Type: dirifempty; Name: "{localappdata}\BigXPT\CollaborationKeys"
Type: dirifempty; Name: "{localappdata}\BigXPT"

[Code]
function LegacyStartupEnabled: Boolean;
var
  Existing: String;
begin
  Result := False;
  if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run',
    'BigXPT Collaboration Keys', Existing) then
    Result := CompareText(Existing, '"' + ExpandConstant('{app}\BigXPT-Collaboration-Keys.exe') + '"') = 0;
end;
