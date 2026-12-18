<p align="center">
  <img src="CollabKeys.png" width="112" alt="CollabKeys icon">
</p>

# CollabKeys by BigXPT

**Your collaboration. One keystroke away.**

CollabKeys is a lightweight Windows utility that makes compatible dedicated keyboard collaboration keys useful across calling and productivity applications. It runs in the notification area, uses Windows hotkey messages, and performs application automation only on demand.

**Current source:** v0.7.12 (C#; settings UI and foreground restoration update). This update is unsigned and has not yet been compiled or regression-tested on Windows. The original C# snapshots remain in the Git history.

## Features

| Key | Short press | Hold for 0.5 seconds |
| --- | --- | --- |
| Calendar (`Ctrl+Alt+F13`) | Open, restore, activate or toggle Google Calendar | — |
| Screen (`Ctrl+Alt+F22`) | Share/stop sharing screen (default), or camera on/off | Choose Screen key action |
| Call (`Alt+F15`) | Launch/activate selected app, or answer a supported WhatsApp call | Choose calling application |
| End (`Ctrl+Alt+F14`) | End or decline a supported WhatsApp call | — |

- Dark, searchable calling application picker and resizable, maximisable settings windows with measured text layouts. Hold the corresponding key again to restore and activate an open settings window without losing unsaved choices. Only one settings dialog is open at a time. Windows may restrict foreground activation.
- Experimental native WhatsApp and selected Chrome WhatsApp Web call controls through Windows UI Automation. Other discovered calling apps are launch-only.
- Saved calling application and Screen key preferences, configurable per-user startup and on-demand diagnostics.
- Event-driven hotkeys; no idle WhatsApp scanning, telemetry or account credentials. Long-press polling runs only during key holds. No additional browser extension.
- Starting screen sharing leaves the choice of screen/window/tab to the user.

## Requirements

- Windows 10 or 11 with .NET Framework 4.x and its Windows UI Automation assemblies.
- A keyboard or shortcut mapping that sends the hotkeys above. Firmware that only emits a short shortcut pulse cannot distinguish a held key.
- For WhatsApp Web automation: a selected Chrome WhatsApp web app exposing the required accessibility controls; English control names are currently supported.

## Build from source

Exit any running CollabKeys or older BigXPT Collaboration Keys instance from its tray menu. Open **Windows PowerShell** in the extracted source folder. Review the build script before executing it.

```powershell
Unblock-File .\Build.ps1
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
.\Build.ps1 -Installer
explorer.exe .\dist
```

Install Inno Setup 6 or 7 for `-Installer`. Omit `-Installer` to compile the standalone app only, or use `-Run` to launch after compilation. The build uses Windows' .NET Framework C# compiler; no Rust toolchain is required.

Outputs:
- `dist\CollabKeys.exe`
- `dist\CollabKeys-Setup-0.7.12.exe`

The installer is per-user and unsigned; no administrator privileges are intended for normal use. A Windows security warning may appear. Only run builds you trust.

## Start with Windows

The installer includes a Windows startup page. On a fresh installation the checkbox is selected by default. Uncheck it to opt out. When upgrading an installed version, the initial checkbox reflects the existing CollabKeys/BigXPT startup registry entry; change it if desired. Silent installations use the same defaults. The existing desktop shortcut task remains independent.

CollabKeys starts quietly in the notification area when you sign in. To change the setting after installation, right-click the tray icon and select **Start with Windows**. Windows Settings > Apps > Startup (or Task Manager > Startup apps) can independently disable the entry; the installer does not override that Windows setting. Portable builds do not automatically register themselves. Uninstalling removes the app's own startup entry.

## Upgrading from BigXPT or CollabKeys

The original installer AppId, mutex, preference directory and startup registry value name are retained for compatibility. The installer is intended to replace the old executable and shortcuts and update the startup entry to the new installed executable when startup is selected, or remove the entry when it is not. Back up the old installer and `%LOCALAPPDATA%\BigXPT\CollaborationKeys` before upgrading; do not uninstall first if you want to preserve preferences. Upgrade behavior still requires Windows testing. Fresh installs also retain the legacy internal paths.

## Diagnostics and performance

Right-click the tray icon for **Status / key counts**, **WhatsApp controls diagnostic**, or its five-second delayed variant. For sharing issues, run the delayed diagnostic during a consenting test call and open the call toolbar menu. Review copied diagnostic output before posting it; do not share chat contents or contact details.

To measure idle performance (not a persistent monitoring service):

```powershell
Unblock-File .\Measure-CollabKeys.ps1
.\Measure-CollabKeys.ps1 -Seconds 60
```

No measured CPU or memory performance claim is made here.

## Known limitations

- WhatsApp can change its accessible controls. Missing or ambiguous matches are rejected; an invocation request does not establish actual call state.
- Chrome document-origin fallback cannot distinguish profiles. Separate, unidentified call popups may not work. Windows may deny foreground activation. UI Automation operations have no hard timeout.
- Calendar uses a title heuristic, not full browser-tab discovery. It minimises ordinary browser windows rather than closing unrelated tabs when dedicated PWA identity is not established.
- Hardware LED synchronization and full call control for other calling applications are not implemented.
- The installer and new branding require regression testing before distribution. See [release checklist](RELEASE-CHECKLIST.md).

## Project status and licensing

Developed under the BigXPT brand. This repository contains the C# edition only. CollabKeys is an independent utility, not an official WhatsApp, Google or keyboard-manufacturer product. No open-source licence has been selected. Public visibility does not itself grant permission to redistribute or modify the software. Review rights and distribution terms before public release.
