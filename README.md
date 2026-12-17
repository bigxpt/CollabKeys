# BigXPT Collaboration Keys 0.7.7 — integration test (unsigned)

Based on the working C# 0.7 source. No Rust migration in this version.

## Build / install
Exit any running BigXPT version from its tray icon first. Extract all files. In Windows PowerShell in this directory, review Build.ps1, then run:

    Unblock-File .\Build.ps1
    powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Build.ps1 -Run

For a conventional per-user installer, install Inno Setup 6/7 first and run instead:

    powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Build.ps1 -Installer

Output: dist\BigXPT-Setup-0.7.7.exe. Same installer AppId, saved selection, icon and startup toggle; a redesigned DPI-scaled picker with a 500 ms hold threshold. Exit old versions before building or installing. Windows .NET Framework 4.x compiler and WPF UI Automation assemblies are required for the local build.

## Changes
- Calendar: checks visible browser windows for a Google Calendar title; restores/activates matching window instead of launching again. Five-second launch guard covers startup delay. This is a title heuristic, not full browser tab discovery; a hidden tab, different title or slow launch may defeat it. Physical Calendar key toggles: opens when closed, restores or activates a background window, and requests normal close (WM_CLOSE) when a matching foreground Chromium PWA window has an app-specific _crx_ AppUserModelID. If that identity is unavailable or the window is an ordinary browser, it minimises instead of closing unrelated tabs. The tray Open Google Calendar command remains open/activate only. No process termination, extra timer or background monitoring.
- Screen key: no longer opens DisplaySwitch/Windows Project. Short press: experimental WhatsApp screen sharing. Long press (500 ms): video call in the selected chat, or camera on during an active call. Starting sharing may show the browser/application picker; user must choose what to share. No automatic screen selection.
- Call key: for native WhatsApp, tries to answer using an exact, visible, enabled accessible control; otherwise opens/activates WhatsApp and tries the Calls control. If app is starting, tries for up to about four seconds on demand. Does not place a call automatically.
- End key: tries an exact active/incoming call control; declines if a recognised incoming call is exposed. No blind keystrokes, clicks or closing the app. Multiple matches or missing controls produce a notification, not an arbitrary action. Other apps retain launch-only support, except the selected Chrome WhatsApp PWA in the experimental test below.
- UI Automation executes on a separate MTA worker created only by a key press or diagnostic request. No idle UI Automation polling. 500 ms long press still depends on firmware.

## Test and report
1. Close extra Calendar windows; press Calendar to open, switch to another app and press to restore, press again to close, then press to reopen. Test minimised restore. With Calendar in a normal multi-tab browser window, verify other tabs are not closed. If an installed PWA minimises rather than closes, report Status / key counts.
2. Set native WhatsApp in picker. With no call, press Call and check Calls page.
3. With a consenting test caller, test incoming answer, active end, and start/stop screen sharing. Confirm WhatsApp shows the actual action. Do not share sensitive material during tests.
4. If a control is not detected, right-click BigXPT tray icon > WhatsApp controls diagnostic while the relevant WhatsApp screen or test call is open. The report is copied if clipboard available. Paste only non-private results. It lists process names and a restricted set of common accessibility labels, not a full accessibility tree. Hidden or differently named controls may be omitted. No data is sent by the tool.
5. Status / key counts shows last action and on-demand memory/CPU snapshot.

## Limitations
Windows compilation and runtime have not been tested for 0.7.7. Accessible control names, visibility, foreground restrictions and process identity differ between WhatsApp versions and languages. Native Windows WhatsApp and experimental selected Chrome WhatsApp PWA answer/end/share/video, English labels; Edge, normal browser tabs and unidentified Chrome call popup windows are not integrated. An invocation request is not confirmation that the call or screen sharing state changed. Physical LEDs remain unsupported. No public-release or performance claims yet. This is an unsigned test build, not a production release.

## v0.7.3 — Chrome WhatsApp PWA call-control experiment
- A short Call press and End now route to experimental Chrome WhatsApp automation when Chrome web app is the saved WhatsApp choice. Screen sharing remains native-only. Other apps and Calendar behavior are unchanged.
- Match the selected shell AppUserModelID, or the Chrome app ID from a .lnk shortcut. Do not click ordinary Chrome windows based on titles. Multiple matching PWA windows fail closed. Separate popups with no matching identity are not controlled.
- Only invoke one exact, enabled, visible call button. No coordinate clicks, browser extension, remote debugging, chat inspection output, background scanning or automatic outgoing calls. If a verified window is found but controls are not exposed, restore/activate and retry once.
- Exit old BigXPT, build and run the test. Set WhatsApp (Chrome web app) in the picker. With a consenting caller, test incoming answer, incoming decline, outgoing/active hang-up, idle launch and a minimized/background PWA. Test physical shortcuts and Alt+F15 / Ctrl+Alt+F14. Use tray > Status / key counts to check registration and delivery.
- If an action fails, keep the relevant test call open, right-click tray > WhatsApp controls diagnostic, and share the non-private output. The report gives selection mode, whether an app identity was extracted, title-candidate count, verified window count, and allowlisted accessible control labels/patterns. Zero verified windows indicates identity mismatch or a separate popup; a verified window with no matching button indicates missing or different UI Automation exposure.
- Chrome 138+ enables native Windows UI Automation by default, but WhatsApp may expose different labels or no invokable button. This is an uncompiled, untested Windows integration candidate; a request to invoke is not proof of call state change. Existing UI Automation calls have no hard timeout. No claim of runtime success.

## v0.7.4 — missing Chrome identity fallback
- If the saved Chrome WhatsApp choice has no recognised app ID, check visible Chrome title candidates for one top-level UI Automation Document exposing the exact HTTPS web.whatsapp.com origin (default port, no userinfo). Title alone is never sufficient. Other browser apps, ambiguous documents/windows, and unverified origins are rejected. A regular Chrome window showing the verified WhatsApp document may be eligible; the fallback cannot distinguish Chrome profiles. Close other WhatsApp tabs/windows during tests. Existing app-ID path is unchanged.
- In fallback mode only exact enabled, visible, invokable call buttons within the verified document are considered. Recheck origin and ancestry immediately before invocation. No blind keystrokes or coordinate clicks. Avoid launching duplicate apps if a title candidate already exists.
- Diagnostic adds verification mode, top-level document count, exposed URL count and verified origin count for each candidate. No raw URLs, titles or chat contents are printed.
- Windows runtime and compilation remain untested. Chrome may not expose document URLs or call controls, particularly on separate popups or minimized windows. If verification fails, run diagnostic with WhatsApp visible and a consenting test call active. Existing UI Automation calls have no hard timeout.

## v0.7.5 — calling app picker refresh
- Hold the Call key (Alt+F15) for 500 ms to open the picker; the on-demand timer checks every 25 ms. Short presses retain the existing behavior. A keyboard that sends only a shortcut pulse cannot report a sustained hold.
- New dark layout: scaled pixel fonts and matching spacing, larger resizable app list, separate search label, clear default indicator and full-width footer/button text. The window opens centered on the active monitor, with temporary TopMost and an explicit activation/focus request. TopMost is removed immediately; Windows may still deny foreground activation.
- Uninstaller and obvious maintenance entries excluded from automatic discovery; distinct desktop and web app sources retained. Search, Browse, Enter, Escape and double-click selection are supported.
- Existing v0.7.4 WhatsApp origin verification, native controls, calendar toggle, configuration and installer identity unchanged. This UI/hold update does not independently fix or verify WhatsApp call controls.
- Test at Windows display scales 100%, 125%, 150% and 200%, including small monitors, multiple monitors, resize, activation from another app, short press and 0.5-second hold. Confirm the picker is not permanently always-on-top and no call is placed by a long hold. Windows build/runtime not verified in this environment.

## v0.7.6 — Chrome WhatsApp foreground and incoming calls
- A short Call press attempts to restore and activate the single verified Chrome WhatsApp window before inspecting call controls, including when idle or already in a call. The activation request is dispatched to the hotkey UI thread; short bounded retries check actual foreground and minimized state. Windows may deny activation. No synthetic keystrokes or permanent always-on-top changes.
- Retain the explicit call labels and add a fallback for one enabled, visible, invokable Accept button paired with one matching Decline button in the same verified WhatsApp HTTPS document. Generic labels alone do not prove call state; test with an incoming call, as other WhatsApp prompts may use the same labels. Duplicate matches fail closed.
- Existing explicit End/Hang up controls and their fallback activation remain unchanged. End can also request Decline for the paired incoming controls. An invocation request does not confirm call success.
- No notification on normal foreground-only Call press; inspect Status / key counts for the last action. Foreground failures are reported. If a minimized Chrome app does not expose a verifiable document, restore it manually and retest.
- Retain 500 ms hold and v0.7.5 picker, Calendar, native WhatsApp, saved preference and installer identity. Windows compilation and live integration remain untested here.
- Test idle foreground from another app, minimized restore, incoming Accept, incoming Decline, active End, outgoing cancellation and 500 ms picker; use a consenting caller. If any fail, share Status / key counts and the diagnostic captured in the relevant call state.

## v0.7.7 — screen sharing and video key
- Ctrl+Alt+F22 short press requests start/stop sharing for selected native WhatsApp or Chrome WhatsApp Web; hold for 500 ms requests video call or camera on during an active call. Independent on-demand timer; no action on release after a long press. Firmware pulse-only keys cannot register holds. Tray commands also allow testing either action.
- Chrome: require a unique verified HTTPS WhatsApp document, bring to foreground, look for explicit enabled visible sharing buttons or menu items with Invoke. If hidden, require one recognised active End control and search for a named, invokable or expandable call menu near that control. Expand/invoke once and retry the exact share/stop control for up to about 900 ms. No blind clicks, no generic menu selection, no automatic browser screen selection.
- Long press may initiate an outgoing video call to the currently selected chat if there is exactly one enabled Video call control; open the intended chat first. During a recognised call, only explicit camera-on labels are used; camera-on is not a toggle-off action. Incoming call controls take priority; use Answer/End. No automatic contact selection or launch when WhatsApp is closed for these new actions.
- Diagnostic now includes known menu, sharing and camera labels and ExpandCollapse support. If a hidden menu is not recognised, select tray > WhatsApp diagnostic (5-second delay), then open the three-dot call menu within five seconds to capture it while visible. If clicking the Share screen menu item itself does not open Chrome's picker, troubleshoot WhatsApp/browser separately; BigXPT does not bypass permissions or share content.
- Existing v0.7.6 Answer/End logic, picker, Calendar, and installer identity preserved. Test compilation, short/long hold counts, menu open, share chooser and cancel, manual share and stop, camera on, outgoing video in an intended test chat, and Answer/End regression on Windows. Not compiled or live-tested here. Existing UIA calls have no hard timeout.
