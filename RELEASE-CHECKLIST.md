# Windows release checklist — v0.7.12

All boxes below require confirmation on Windows; the settings update was statically reviewed only.

- [ ] Build standalone executable and Inno Setup installer without errors.
- [ ] Check product name, publisher, version, icon, tray menu, both settings dialogs and notification titles.
- [ ] Test clean per-user install and exit/restart; confirm all four hotkeys register.
- [ ] Back up v0.7.9 preferences and test upgrade without uninstall; confirm saved modes, app selection, startup opt-in/out and old shortcut replacement.
- [ ] Fresh install with default startup checked: verify HKCU Run entry points to installed CollabKeys.exe, sign out/in and confirm quiet tray launch.
- [ ] Fresh install with startup unchecked: sign out/in and confirm no automatic launch.
- [ ] Upgrade v0.7.10 with startup enabled, then separately with startup disabled using the tray: confirm checkbox defaults reflect the current entry, and changing it takes effect.
- [ ] Upgrade an older BigXPT install with startup enabled: verify the existing entry points to CollabKeys.exe, not the removed executable.
- [ ] Disable via Windows Startup apps, upgrade, and confirm the Windows override is not reset. Confirm tray opt-in/out and uninstall entry cleanup.
- [ ] Verify silent fresh and upgrade installs use the documented defaults.
- [ ] Test Calendar open, restore, toggle and normal browser behavior.
- [ ] Test WhatsApp Chrome app activation from background/minimized; accept, decline and end consenting test calls.
- [ ] Test short Screen key in both modes, sharing picker and cancel, stop sharing, camera on/off.
- [ ] Test 500 ms hold for both dialogs, saved preferences, Cancel, resize, maximize, restore and different display scales.
- [ ] Test uninstallation, startup entry cleanup and rollback with backed-up preferences.
- [ ] Measure idle CPU and memory. Record results rather than making unverified efficiency claims.
- [ ] Review ownership, name availability, licence, privacy disclosure and distribution rights.
- [ ] Review Git history for secrets; publish C# only. Build release installer, record SHA-256, and mark unsigned/test status if applicable.

- [ ] At 100%, 125%, 150%, 175% and 200% scaling, verify complete headings, search input, list labels, default badge and button text; resize/maximise and test small work areas.
- [ ] For each dialog, change a selection without saving, switch to another app, hold the corresponding key again; verify the same dialog returns with the selection intact. Repeat while minimised, and verify short presses while settings are open do not trigger call actions. Test repeated holds, Browse modal, Cancel and reopening.
