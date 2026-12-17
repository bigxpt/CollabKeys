# Windows release checklist — v0.7.10

All boxes below require confirmation on Windows; the source rebrand was statically reviewed only.

- [ ] Build standalone executable and Inno Setup installer without errors.
- [ ] Check product name, publisher, version, icon, tray menu, both settings dialogs and notification titles.
- [ ] Test clean per-user install and exit/restart; confirm all four hotkeys register.
- [ ] Back up v0.7.9 preferences and test upgrade without uninstall; confirm saved modes, app selection, startup opt-in/out and old shortcut replacement.
- [ ] Test Calendar open, restore, toggle and normal browser behavior.
- [ ] Test WhatsApp Chrome app activation from background/minimized; accept, decline and end consenting test calls.
- [ ] Test short Screen key in both modes, sharing picker and cancel, stop sharing, camera on/off.
- [ ] Test 500 ms hold for both dialogs, saved preferences, Cancel, resize, maximize, restore and different display scales.
- [ ] Test uninstallation, startup entry cleanup and rollback with backed-up preferences.
- [ ] Measure idle CPU and memory. Record results rather than making unverified efficiency claims.
- [ ] Review ownership, name availability, licence, privacy disclosure and distribution rights.
- [ ] Review Git history for secrets; publish C# only. Build release installer, record SHA-256, and mark unsigned/test status if applicable.
