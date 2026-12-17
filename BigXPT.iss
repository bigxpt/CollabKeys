; BigXPT Collaboration Keys - per-user installer for Inno Setup 6/7.
[Setup]
AppId=BigXPT.CollaborationKeys
AppName=BigXPT Collaboration Keys
AppVersion=0.7.9
AppPublisher=BigXPT
DefaultDirName={localappdata}\Programs\BigXPT Collaboration Keys
DefaultGroupName=BigXPT Collaboration Keys
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
AppMutex=Local\BigXPT.CollaborationKeys
MinVersion=10.0
OutputDir=dist
OutputBaseFilename=BigXPT-Setup-0.7.9
SetupIconFile=BigXPT.ico
UninstallDisplayIcon={app}\BigXPT-Collaboration-Keys.exe
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
Uninstallable=yes
CloseApplications=no
RestartApplications=no
VersionInfoVersion=0.7.9.0
VersionInfoCompany=BigXPT
VersionInfoDescription=BigXPT Collaboration Keys Setup

[Files]
Source: "dist\BigXPT-Collaboration-Keys.exe"; DestDir: "{app}"; Flags: ignoreversion

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Icons]
Name: "{userprograms}\BigXPT Collaboration Keys"; Filename: "{app}\BigXPT-Collaboration-Keys.exe"; WorkingDir: "{app}"
Name: "{userdesktop}\BigXPT Collaboration Keys"; Filename: "{app}\BigXPT-Collaboration-Keys.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Registry]
; Do not enable startup by default. Remove only our own entry on uninstall.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "BigXPT Collaboration Keys"; Flags: uninsdeletevalue

[Run]
Filename: "{app}\BigXPT-Collaboration-Keys.exe"; Description: "Launch BigXPT Collaboration Keys"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; Remove our saved preference on uninstall, not on upgrade.
Type: files; Name: "{localappdata}\BigXPT\CollaborationKeys\calling-app.txt"
Type: files; Name: "{localappdata}\BigXPT\CollaborationKeys\screen-key.txt"
Type: dirifempty; Name: "{localappdata}\BigXPT\CollaborationKeys"
Type: dirifempty; Name: "{localappdata}\BigXPT"
