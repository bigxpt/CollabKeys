using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Reflection;
using Microsoft.Win32;
using System.Windows.Forms;
using UIA = System.Windows.Automation;
using System.Text;

[assembly: AssemblyTitle("CollabKeys")]
[assembly: AssemblyProduct("CollabKeys")]
[assembly: AssemblyCompany("BigXPT")]
[assembly: AssemblyDescription("Configurable collaboration keys for compatible Windows keyboards")]
[assembly: AssemblyVersion("0.7.12.0")]
[assembly: AssemblyFileVersion("0.7.12.0")]

namespace CollabKeys {
    internal static class Program {
        [STAThread]
        private static void Main() {
            bool first;
            using (Mutex instance = new Mutex(true, @"Local\BigXPT.CollaborationKeys", out first)) {
                if (!first) {
                    MessageBox.Show("CollabKeys is already running. Check the notification area (system tray).", "CollabKeys");
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (KeyContext context = new KeyContext()) Application.Run(context);
            }
        }
    }

    internal sealed class HotkeyWindow : NativeWindow, IDisposable {
        private const int WM_HOTKEY = 0x0312;
        private const uint MOD_ALT = 0x0001, MOD_CONTROL = 0x0002, MOD_NOREPEAT = 0x4000;
        [DllImport("user32.dll", SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll", SetLastError=true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnregisterHotKey(IntPtr window, int id);
        private readonly List<int> active = new List<int>();
        private readonly Action<int> onKey;
        internal readonly string[] Status = new string[4];
        internal int RegisteredCount { get { return active.Count; } }
        internal HotkeyWindow(Action<int> action) {
            onKey = action;
            CreateParams cp = new CreateParams();
            cp.Caption = "CollabKeys Hotkey Window";
            cp.Parent = new IntPtr(-3); // HWND_MESSAGE, invisible message-only window
            CreateHandle(cp);
            Register(1, MOD_CONTROL | MOD_ALT, 0x7C, "Calendar: Ctrl+Alt+F13");
            Register(2, MOD_CONTROL | MOD_ALT, 0x85, "Screen: Ctrl+Alt+F22");
            Register(3, MOD_ALT, 0x7E, "Answer: Alt+F15");
            Register(4, MOD_CONTROL | MOD_ALT, 0x7D, "End: Ctrl+Alt+F14");
        }
        private void Register(int id, uint modifiers, uint key, string name) {
            bool ok = RegisterHotKey(Handle, id, modifiers | MOD_NOREPEAT, key);
            int error = ok ? 0 : Marshal.GetLastWin32Error();
            if (ok) active.Add(id);
            Status[id-1] = name + (ok ? " - registered" : " - FAILED (Win32 " + error + ")");
        }
        protected override void WndProc(ref Message message) {
            if (message.Msg == WM_HOTKEY) {
                int id = message.WParam.ToInt32();
                if (active.Contains(id)) onKey(id);
                return;
            }
            base.WndProc(ref message);
        }
        public void Dispose() {
            if (Handle != IntPtr.Zero) {
                foreach (int id in active) UnregisterHotKey(Handle, id);
                active.Clear();
                DestroyHandle();
            }
        }
    }

    internal sealed class KeyContext : ApplicationContext {
        private readonly NotifyIcon tray;
        private readonly ContextMenuStrip menu;
        private readonly Icon brandIcon;
        private readonly ToolStripMenuItem startupItem;
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string StartupName = "BigXPT Collaboration Keys";
        private readonly HotkeyWindow hotkeys;
        private readonly int[] counts = new int[4];
        private string last = "No physical key pressed yet.";
        private bool cleaned;
        private bool choosing;
        private Form settingsForm;
        private int settingsKey; // 2 = Screen, 3 = Call; only one modal settings window at a time.
        private void RestoreSettings(int key) {
            Form form=settingsForm;
            if(settingsKey!=key || form==null || form.IsDisposed || !form.Visible) return;
            if(form.WindowState==FormWindowState.Minimized) form.WindowState=FormWindowState.Normal;
            bool wasTopMost=form.TopMost;
            try {
                form.TopMost=true; form.BringToFront(); form.Activate();
                IntPtr popup=GetLastActivePopup(form.Handle);
                SetForegroundWindow(popup!=IntPtr.Zero && IsWindowVisible(popup)?popup:form.Handle);
            } finally {form.TopMost=wasTopMost;}
        }
        private readonly System.Windows.Forms.Timer holdTimer = new System.Windows.Forms.Timer();
        private readonly Stopwatch holdClock = new Stopwatch();
        private readonly System.Windows.Forms.Timer screenHoldTimer = new System.Windows.Forms.Timer();
        private readonly Stopwatch screenHoldClock = new Stopwatch();
        private readonly System.Windows.Forms.Timer diagnosticTimer = new System.Windows.Forms.Timer();
        private long lastScreenHoldMs;
        private const int HoldMs = 500;
        private long lastHoldMs;
        private AppChoice selected;
        private bool screenCameraMode;
        private IntPtr cachedWhatsAppWindow=IntPtr.Zero;
        private uint cachedWhatsAppPid;
        private DateTime lastForegroundLaunch=DateTime.MinValue;
        private static readonly string ScreenConfigPath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"BigXPT","CollaborationKeys","screen-key.txt");
        private DateTime calendarLaunch = DateTime.MinValue;
        private DateTime whatsappLaunch = DateTime.MinValue;
        private bool automationBusy;
        private readonly Control dispatcher = new Control();
        private static readonly string ConfigPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BigXPT", "CollaborationKeys", "calling-app.txt");
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        private sealed class AppChoice {
            public string Name, Kind, Target;
            private string source;
            public string Source { get { return source ?? (source = DescribeSource(Kind, Target)); } }
            public AppChoice(string name, string kind, string target) { Name=name; Kind=kind; Target=target; }
            public override string ToString() { return Name; }
        }
        private const string CalendarUrl = "https://calendar.google.com/calendar/";
        internal KeyContext() {
            selected = LoadChoice();
            try { screenCameraMode=String.Equals(File.ReadAllText(ScreenConfigPath).Trim(),"camera",StringComparison.Ordinal); } catch(Exception) {}
            IntPtr dispatchHandle = dispatcher.Handle;
            holdTimer.Interval = 25; // Only runs during an active call-key hold; no idle polling.
            holdTimer.Tick += delegate { CheckHold(); };
            screenHoldTimer.Interval = 25;
            screenHoldTimer.Tick += delegate { CheckScreenHold(); };
            diagnosticTimer.Interval=5000;
            diagnosticTimer.Tick += delegate { diagnosticTimer.Stop(); StartWhatsAppAction("diagnostic"); };
            tray = new NotifyIcon();
            brandIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? (Icon)SystemIcons.Application.Clone();
            tray.Icon = brandIcon;
            tray.Text = "CollabKeys v0.7.12";
            menu = new ContextMenuStrip();
            menu.Items.Add("CollabKeys v0.7.12").Enabled = false;
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Status / key counts", null, delegate { ShowStatus(); });
            menu.Items.Add("Change calling application", null, delegate { ChooseApp(); });
            startupItem = new ToolStripMenuItem("Start with Windows");
            startupItem.Click += delegate { ToggleStartup(); };
            menu.Items.Add(startupItem);
            menu.Opening += delegate { startupItem.Checked = StartupEnabled(); };
            startupItem.Checked = StartupEnabled();
            menu.Items.Add("Open Google Calendar", null, delegate { RunAction(1, false); });
            menu.Items.Add("Change Screen key action", null, delegate { ChooseScreenMode(); });
            menu.Items.Add("Run Screen key action", null, delegate { RunAction(2, false); });
            menu.Items.Add("WhatsApp controls diagnostic", null, delegate { StartWhatsAppAction("diagnostic"); });
            menu.Items.Add("WhatsApp diagnostic (5-second delay)", null, delegate { diagnosticTimer.Stop(); diagnosticTimer.Start(); });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, delegate { ExitThread(); });
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { ShowStatus(); };
            hotkeys = new HotkeyWindow(delegate(int id) { RunAction(id, true); });
            tray.Visible = true;
            // Quiet startup: no balloon or foreground window when all shortcuts register.
            if (hotkeys.RegisteredCount != 4) ShowStatus();
        }
        private static bool StartupEnabled() {
            try { using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey)) {
                if (key == null) return false;
                return String.Equals(Convert.ToString(key.GetValue(StartupName)), "\"" + Application.ExecutablePath + "\"", StringComparison.OrdinalIgnoreCase);
            } } catch (Exception) { return false; }
        }
        private void ToggleStartup() {
            try {
                bool enable = !StartupEnabled();
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey)) {
                    if (enable) key.SetValue(StartupName, "\"" + Application.ExecutablePath + "\"", RegistryValueKind.String);
                    else key.DeleteValue(StartupName, false);
                }
                startupItem.Checked = StartupEnabled();
                Notify("Startup", enable ? "Startup entry created. Windows Startup apps settings may override it." : "Startup disabled.");
            } catch (Exception e) { Notify("Startup failed", e.Message); }
        }
        private void Notify(string title, string text) {
            tray.ShowBalloonTip(3000, "CollabKeys - " + title, text, ToolTipIcon.Info);
        }
        private void ShowStatus() {
            string text = "CollabKeys v0.7.12\n\n";
            for (int i=0; i<4; i++) text += hotkeys.Status[i] + " | presses: " + counts[i] + "\n";
            text += "\nLast action: " + last + "\n\nCalling application: " + (selected == null ? "Not assigned" : selected.Name+" ("+selected.Source+")") + "\nScreen key mode: " + (screenCameraMode ? "Camera on / off" : "Share / stop sharing") + "\nLast call-key hold: " + lastHoldMs + " ms (approximate).\nLast screen-key hold: " + lastScreenHoldMs + " ms (approximate).\nWhatsApp controls are experimental. F12 is untouched. Startup entry: " + (StartupEnabled() ? "Enabled" : "Disabled") + ". Long press requires a sustained F15 signal for at least " + HoldMs + " ms; Screen settings hold requires a sustained F22 signal.";
            // On-demand diagnostic snapshot, not a background performance monitor.
            using (Process self = Process.GetCurrentProcess()) {
                text += String.Format("\n\nWorking set: {0:F1} MiB | Private bytes: {1:F1} MiB\nTotal CPU time: {2:F3} seconds (cumulative, not idle CPU %).", self.WorkingSet64 / 1048576.0, self.PrivateMemorySize64 / 1048576.0, self.TotalProcessorTime.TotalSeconds);
            }
            MessageBox.Show(text, "CollabKeys status", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        private void RunAction(int id, bool fromHotkey) {
            if (fromHotkey) counts[id-1]++;
            try {
                switch (id) {
                    case 1: last = OpenCalendar(fromHotkey); break;
                    case 2:
                        if (fromHotkey) BeginScreenPress(); else ScreenAction();
                        break;
                    case 3:
                        BeginCallPress();
                        break;
                    case 4:
                        if (IsWhatsAppSelected() || IsWhatsAppChromeSelected()) StartWhatsAppAction("end");
                        else { last = "End call is not yet supported for the assigned app."; Notify("End call", last); }
                        break;
                }
            } catch (Exception e) {
                last = "Action failed: " + e.Message;
                Notify("Action failed", last);
            }
        }
        private static AppChoice LoadChoice() {
            try {
                string[] lines = File.ReadAllLines(ConfigPath);
                if (lines.Length == 3 && (lines[1] == "shell" || lines[1] == "file") && lines[2].Length > 0) return new AppChoice(lines[0], lines[1], lines[2]);
            } catch (Exception) { }
            return null;
        }
        private void SaveChoice(AppChoice choice) {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath));
            File.WriteAllLines(ConfigPath, new string[] {choice.Name.Replace("\r", " ").Replace("\n", " "), choice.Kind, choice.Target});
            selected = choice; cachedWhatsAppWindow=IntPtr.Zero; cachedWhatsAppPid=0; lastForegroundLaunch=DateTime.MinValue;
            last = "Calling application set to " + choice.Name;
        }
        private void BeginCallPress() {
            if (holdTimer.Enabled || (choosing && settingsKey!=3)) return;
            holdClock.Restart();
            if ((GetAsyncKeyState(0x7E) & 0x8000) == 0) {
                // Some firmware sends a complete shortcut pulse before WM_HOTKEY is handled.
                lastHoldMs = 0; holdClock.Stop(); if(!choosing) ShortCallPress(); return;
            }
            holdTimer.Start();
        }
        private void CheckHold() {
            bool down = (GetAsyncKeyState(0x7E) & 0x8000) != 0;
            long elapsed = holdClock.ElapsedMilliseconds;
            if (!down || elapsed >= HoldMs) {
                holdTimer.Stop(); holdClock.Stop(); lastHoldMs = elapsed;
                if (down && elapsed >= HoldMs) ChooseApp(); else if(!choosing) ShortCallPress();
            }
        }
        private void BeginScreenPress() {
            if (screenHoldTimer.Enabled || (choosing && settingsKey!=2)) return;
            screenHoldClock.Restart();
            if ((GetAsyncKeyState(0x85) & 0x8000) == 0) {
                lastScreenHoldMs=0; screenHoldClock.Stop(); if(!choosing) ScreenAction(); return;
            }
            screenHoldTimer.Start();
        }
        private void CheckScreenHold() {
            bool down=(GetAsyncKeyState(0x85) & 0x8000)!=0;
            long elapsed=screenHoldClock.ElapsedMilliseconds;
            if (!down || elapsed>=HoldMs) {
                screenHoldTimer.Stop(); screenHoldClock.Stop(); lastScreenHoldMs=elapsed;
                if(down && elapsed>=HoldMs) ChooseScreenMode(); else if(!choosing) ScreenAction();
            }
        }
        private void ScreenAction() {
            if(choosing) return;
            if(IsWhatsAppSelected() || IsWhatsAppChromeSelected()) {
                if(IsWhatsAppChromeSelected()) ActivateCachedWhatsApp();
                StartWhatsAppAction(screenCameraMode?"camera":"share");
            } else { last=(screenCameraMode?"Camera toggle":"Screen sharing")+" is not yet supported for the assigned app."; Notify("Screen key",last); }
        }
        private void ShortCallPress() {
            if (selected == null) { ChooseApp(); return; }
            if (IsWhatsAppSelected() || IsWhatsAppChromeSelected()) {
                if(IsWhatsAppChromeSelected()) ActivateCachedWhatsApp();
                StartWhatsAppAction("answer"); return;
            }
            try {
                if (selected.Kind == "file") {
                    if (!File.Exists(selected.Target)) throw new FileNotFoundException("Saved shortcut or executable no longer exists.");
                    Launch(selected.Target);
                } else {
                    ProcessStartInfo info = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"shell:AppsFolder\\" + selected.Target + "\"");
                    info.UseShellExecute = true;
                    using (Process process = Process.Start(info)) { }
                }
                last = "Requested launch of " + selected.Name + ".";
            } catch (Exception e) {
                last = "Launch failed: " + e.Message;
                Notify("Launch failed", last); ChooseApp();
            }
        }
        private bool IsWhatsAppSelected() {
            return selected != null && selected.Name.IndexOf("WhatsApp", StringComparison.OrdinalIgnoreCase) >= 0 && selected.Source.IndexOf("web app",StringComparison.OrdinalIgnoreCase)<0;
        }
        private bool IsWhatsAppChromeSelected() {
            return selected != null && selected.Name.IndexOf("WhatsApp", StringComparison.OrdinalIgnoreCase) >= 0 &&
                String.Equals(selected.Source,"Chrome web app",StringComparison.OrdinalIgnoreCase);
        }
        private delegate bool EnumWindowProc(IntPtr window, IntPtr parameter);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowProc callback, IntPtr parameter);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window, int command);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetLastActivePopup(IntPtr window);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder title, int capacity);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint pid);
        private static string WindowTitle(IntPtr h) { StringBuilder b=new StringBuilder(512); GetWindowText(h,b,b.Capacity); return b.ToString(); }
        private static string WindowProcess(IntPtr h) {
            uint pid; GetWindowThreadProcessId(h,out pid);
            try { using(Process p=Process.GetProcessById((int)pid)) return p.ProcessName; } catch(Exception) { return ""; }
        }
        private static bool Activate(IntPtr h) {
            if (IsIconic(h)) ShowWindowAsync(h,9);
            return SetForegroundWindow(h) || GetForegroundWindow()==h;
        }
        private static bool IsCalendarWindow(IntPtr h) {
            if (h == IntPtr.Zero || !IsWindowVisible(h)) return false;
            string t = WindowTitle(h);
            if (!t.StartsWith("Google Calendar", StringComparison.OrdinalIgnoreCase) &&
                t.IndexOf(" - Google Calendar", StringComparison.OrdinalIgnoreCase) < 0) return false;
            string p = WindowProcess(h);
            return NameIs(p, "chrome", "msedge", "firefox");
        }
        private static IntPtr FindCalendarWindow() {
            // Prefer the actual foreground match so a second keypress closes that window.
            IntPtr foreground = GetForegroundWindow();
            if (IsCalendarWindow(foreground)) return foreground;
            IntPtr result=IntPtr.Zero;
            EnumWindows(delegate(IntPtr h, IntPtr unused) {
                if (IsCalendarWindow(h)) { result=h; return false; }
                return true;
            },IntPtr.Zero);
            return result;
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct CalendarPropertyKey { public Guid FormatId; public uint PropertyId; }
        // Native PROPVARIANT: 16 bytes on x86, 24 bytes on x64.
        [StructLayout(LayoutKind.Sequential)]
        private struct CalendarPropVariant {
            public ushort Type, Reserved1, Reserved2, Reserved3;
            public IntPtr Value, Extra;
        }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ICalendarPropertyStore {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int GetAt(uint index, out CalendarPropertyKey key);
            [PreserveSig] int GetValue(ref CalendarPropertyKey key, out CalendarPropVariant value);
            [PreserveSig] int SetValue(ref CalendarPropertyKey key, ref CalendarPropVariant value);
            [PreserveSig] int Commit();
        }
        [DllImport("shell32.dll")] private static extern int SHGetPropertyStoreForWindow(IntPtr window, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out ICalendarPropertyStore store);
        [DllImport("ole32.dll")] private static extern int PropVariantClear(ref CalendarPropVariant value);
        [DllImport("user32.dll", SetLastError=true)] private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
        private static bool IsDedicatedCalendarApp(IntPtr h) {
            // A normal browser window can contain unrelated tabs. Only close a
            // recognised Chromium app window; otherwise use the minimise fallback.
            if (!NameIs(WindowProcess(h), "chrome", "msedge")) return false;
            string appId = WindowAppUserModelId(h);
            return appId != null && System.Text.RegularExpressions.Regex.IsMatch(appId, @"(?:^|\.)_crx_[a-p]{32}(?:\.|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        }
        private static string WindowAppUserModelId(IntPtr h) {
            ICalendarPropertyStore store = null;
            CalendarPropVariant value = new CalendarPropVariant();
            try {
                Guid iid = typeof(ICalendarPropertyStore).GUID;
                if (SHGetPropertyStoreForWindow(h, ref iid, out store) < 0 || store == null) return null;
                CalendarPropertyKey key = new CalendarPropertyKey { FormatId = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), PropertyId = 5 };
                if (store.GetValue(ref key, out value) < 0 || value.Type != 31 || value.Value == IntPtr.Zero) return null;
                return Marshal.PtrToStringUni(value.Value);
            } catch (Exception) { return null; }
            finally {
                PropVariantClear(ref value);
                if (store != null) Marshal.ReleaseComObject(store);
            }
        }
        private static string ChromeAppToken(string appId) {
            if (String.IsNullOrEmpty(appId)) return null;
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(appId, @"(?:^|\.)_crx_([a-p]{32})(?:\.|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : null;
        }
        private static string ChromeShortcutAppToken(AppChoice app) {
            if (app == null || app.Kind != "file" || !String.Equals(Path.GetExtension(app.Target),".lnk",StringComparison.OrdinalIgnoreCase)) return null;
            object shell=null, link=null;
            try {
                Type t=Type.GetTypeFromProgID("WScript.Shell");
                if(t==null) return null;
                shell=Activator.CreateInstance(t);
                link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{app.Target});
                string args=Convert.ToString(link.GetType().InvokeMember("Arguments",BindingFlags.GetProperty,null,link,null));
                System.Text.RegularExpressions.Match m=System.Text.RegularExpressions.Regex.Match(args, @"(?:^|\s)--app-id=(?:""([a-p]{32})""|([a-p]{32}))(?=\s|$)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                return m.Success ? (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value) : null;
            } catch(Exception) {return null;} finally {ReleaseCom(link);ReleaseCom(shell);}
        }
        private static bool IsChromeWhatsAppTitleCandidate(IntPtr h) {
            return IsWindowVisible(h) && NameIs(WindowProcess(h),"chrome") &&
                WindowTitle(h).IndexOf("WhatsApp",StringComparison.OrdinalIgnoreCase)>=0;
        }
        private static bool IsWhatsAppOrigin(string value) {
            Uri uri;
            return Uri.TryCreate(value,UriKind.Absolute,out uri) &&
                String.Equals(uri.Scheme,Uri.UriSchemeHttps,StringComparison.OrdinalIgnoreCase) &&
                String.Equals(uri.Host,"web.whatsapp.com",StringComparison.OrdinalIgnoreCase) &&
                uri.IsDefaultPort && String.IsNullOrEmpty(uri.UserInfo);
        }
        private static bool IsTopLevelDocument(UIA.AutomationElement element, UIA.AutomationElement root) {
            UIA.AutomationElement parent=UIA.TreeWalker.RawViewWalker.GetParent(element);
            for(int i=0;i<100 && parent!=null;i++) {
                if(parent.Equals(root)) return true;
                if(parent.Current.ControlType==UIA.ControlType.Document) return false;
                parent=UIA.TreeWalker.RawViewWalker.GetParent(parent);
            }
            return false;
        }
        private static UIA.AutomationElement ChromeWhatsAppDocument(IntPtr h, out string status) {
            status="Not a Chrome WhatsApp title candidate";
            if(!IsChromeWhatsAppTitleCandidate(h)) return null;
            try {
                UIA.AutomationElement root=UIA.AutomationElement.FromHandle(h);
                UIA.Condition condition=new UIA.PropertyCondition(UIA.AutomationElement.ControlTypeProperty,UIA.ControlType.Document);
                UIA.AutomationElement match=null;
                int top=0, exposed=0, verified=0;
                foreach(UIA.AutomationElement doc in root.FindAll(UIA.TreeScope.Descendants,condition)) {
                    // Never trust an embedded WhatsApp iframe or an inactive tab.
                    if(!IsTopLevelDocument(doc,root) || (doc.Current.IsOffscreen && !IsIconic(h))) continue;
                    top++;
                    object value=doc.GetCurrentPropertyValue(UIA.ValuePattern.ValueProperty,true);
                    string url=value as string;
                    if(String.IsNullOrEmpty(url)) continue;
                    exposed++;
                    if(!IsWhatsAppOrigin(url)) continue;
                    verified++; match=doc;
                }
                // Refuse ambiguous document layouts; no actual URL is printed or saved.
                status="top-level documents="+top+", URL exposed="+exposed+", WhatsApp HTTPS origin="+verified;
                return top==1 && verified==1 ? match : null;
            } catch(Exception e) {status="Document inspection: "+e.GetType().Name; return null;}
        }
        private static bool HasChromeSelectedIdentity(AppChoice app,string shortcutToken) {
            return app!=null && ((app.Kind=="shell" && ChromeAppToken(app.Target)!=null) || shortcutToken!=null);
        }
        private static List<IntPtr> ChromeWhatsAppWindows(AppChoice app, string shortcutToken) {
            List<IntPtr> result=new List<IntPtr>();
            string shellId=app.Kind=="shell" && ChromeAppToken(app.Target)!=null ? app.Target : null;
            bool originFallback=!HasChromeSelectedIdentity(app,shortcutToken);
            EnumWindows(delegate(IntPtr h,IntPtr unused) {
                if(!IsWindowVisible(h) || !NameIs(WindowProcess(h),"chrome")) return true;
                if(originFallback) {
                    if(IsChromeWhatsAppTitleCandidate(h)) {
                        string status;
                        if(ChromeWhatsAppDocument(h,out status)!=null) result.Add(h);
                    }
                } else {
                    string id=WindowAppUserModelId(h);
                    if(shellId!=null ? String.Equals(id,shellId,StringComparison.OrdinalIgnoreCase) :
                        String.Equals(ChromeAppToken(id),shortcutToken,StringComparison.OrdinalIgnoreCase)) result.Add(h);
                }
                return true;
            },IntPtr.Zero);
            return result;
        }
        private static int ChromeWhatsAppTitleCandidates() {
            int count=0;
            EnumWindows(delegate(IntPtr h,IntPtr unused) {
                if(IsChromeWhatsAppTitleCandidate(h)) count++;
                return true;
            },IntPtr.Zero);
            return count;
        }
        private static string DescribeChromeOriginCandidates() {
            StringBuilder b=new StringBuilder();
            int count=0;
            EnumWindows(delegate(IntPtr h,IntPtr unused) {
                if(IsChromeWhatsAppTitleCandidate(h)) {
                    string status;
                    ChromeWhatsAppDocument(h,out status);
                    b.AppendLine("Chrome candidate "+(++count)+": "+status);
                }
                return true;
            },IntPtr.Zero);
            return b.ToString();
        }
        private static List<IntPtr> WhatsAppWindows() {
            List<IntPtr> result=new List<IntPtr>();
            EnumWindows(delegate(IntPtr h,IntPtr unused) {
                if(!IsWindowVisible(h)) return true;
                string p=WindowProcess(h), t=WindowTitle(h);
                if(p.Equals("WhatsApp",StringComparison.OrdinalIgnoreCase)||p.Equals("WhatsApp.Root",StringComparison.OrdinalIgnoreCase)||p.Equals("WhatsAppBeta",StringComparison.OrdinalIgnoreCase)||
                   (p.Equals("ApplicationFrameHost",StringComparison.OrdinalIgnoreCase)&& (t.Equals("WhatsApp",StringComparison.OrdinalIgnoreCase)||t.Equals("WhatsApp Beta",StringComparison.OrdinalIgnoreCase)))) result.Add(h);
                return true;
            },IntPtr.Zero);
            return result;
        }
        private static bool NameIs(string value, params string[] names) {
            foreach(string n in names) if(String.Equals(value.Trim(),n,StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        private sealed class ControlMatch {
            public UIA.AutomationElement Element; public IntPtr Window; public string Name;
            public ControlMatch(UIA.AutomationElement element,IntPtr window,string name) { Element=element; Window=window; Name=name; }
        }
        private static List<ControlMatch> FindControls(List<IntPtr> windows, string[] names, bool web = false, bool originOnly = false, bool menuControls = false, bool expand = false) {
            List<ControlMatch> result=new List<ControlMatch>();
            List<UIA.Condition> conditions=new List<UIA.Condition>();
            foreach(string n in names) conditions.Add(new UIA.PropertyCondition(UIA.AutomationElement.NameProperty,n,UIA.PropertyConditionFlags.IgnoreCase));
            UIA.Condition match=conditions.Count==1?conditions[0]:new UIA.OrCondition(conditions.ToArray());
            foreach(IntPtr h in windows) {
                try {
                    string documentStatus;
                    UIA.AutomationElement root=originOnly?ChromeWhatsAppDocument(h,out documentStatus):UIA.AutomationElement.FromHandle(h);
                    if(root==null) continue;
                    foreach(UIA.AutomationElement e in root.FindAll(UIA.TreeScope.Descendants,match)) {
                        if(!e.Current.IsEnabled || e.Current.IsOffscreen) continue;
                        UIA.ControlType type=e.Current.ControlType;
                        if(type!=UIA.ControlType.Button && type!=UIA.ControlType.TabItem && type!=UIA.ControlType.MenuItem && type!=UIA.ControlType.ListItem && type!=UIA.ControlType.Hyperlink) continue;
                        object pattern;
                        if(web) {
                            // Call actions in web apps must be explicit, invokable buttons.
                            if((type==UIA.ControlType.Button || (menuControls && type==UIA.ControlType.MenuItem)) &&
                                (e.TryGetCurrentPattern(UIA.InvokePattern.Pattern,out pattern) || (expand && e.TryGetCurrentPattern(UIA.ExpandCollapsePattern.Pattern,out pattern)))) result.Add(new ControlMatch(e,h,e.Current.Name));
                            continue;
                        }
                        if(e.TryGetCurrentPattern(UIA.InvokePattern.Pattern,out pattern)||e.TryGetCurrentPattern(UIA.SelectionItemPattern.Pattern,out pattern)||e.TryGetCurrentPattern(UIA.TogglePattern.Pattern,out pattern)) result.Add(new ControlMatch(e,h,e.Current.Name));
                    }
                } catch(UIA.ElementNotAvailableException) {} catch(InvalidOperationException) {} catch(COMException) {}
            }
            return result;
        }
        private static string InvokeOnlyUnique(List<ControlMatch> matches, bool web = false, bool originOnly = false, bool menuControls = false, bool expand = false) {
            if(matches.Count==0) return null;
            if(matches.Count!=1) return "Multiple matching controls; no action taken.";
            ControlMatch m=matches[0]; object pattern;
            if(originOnly) {
                string status;
                UIA.AutomationElement doc=ChromeWhatsAppDocument(m.Window,out status);
                if(doc==null) return "WhatsApp origin no longer verified; no action taken.";
                UIA.AutomationElement parent=UIA.TreeWalker.RawViewWalker.GetParent(m.Element);
                bool inside=false;
                for(int i=0;i<100 && parent!=null;i++) {
                    if(parent.Equals(doc)) {inside=true; break;}
                    if(parent.Current.ControlType==UIA.ControlType.Document) break;
                    parent=UIA.TreeWalker.RawViewWalker.GetParent(parent);
                }
                if(!inside) return "Web control no longer belongs to the verified WhatsApp document.";
            }
            if(web && (!m.Element.Current.IsEnabled || m.Element.Current.IsOffscreen ||
                (m.Element.Current.ControlType!=UIA.ControlType.Button && !(menuControls && m.Element.Current.ControlType==UIA.ControlType.MenuItem)) || !NameIs(m.Element.Current.Name,m.Name))) return "Web control changed; no action taken.";
            if(expand && m.Element.TryGetCurrentPattern(UIA.ExpandCollapsePattern.Pattern,out pattern)) {
                UIA.ExpandCollapsePattern exp=(UIA.ExpandCollapsePattern)pattern;
                if(exp.Current.ExpandCollapseState==UIA.ExpandCollapseState.Collapsed) exp.Expand();
                else if(exp.Current.ExpandCollapseState!=UIA.ExpandCollapseState.Expanded) return "Call menu cannot be expanded.";
            }
            else if(m.Element.TryGetCurrentPattern(UIA.InvokePattern.Pattern,out pattern)) ((UIA.InvokePattern)pattern).Invoke();
            else if(web) return "Web control no longer supports invocation.";
            else if(m.Element.TryGetCurrentPattern(UIA.SelectionItemPattern.Pattern,out pattern)) ((UIA.SelectionItemPattern)pattern).Select();
            else if(m.Element.TryGetCurrentPattern(UIA.TogglePattern.Pattern,out pattern)) ((UIA.TogglePattern)pattern).Toggle();
            else return "Control no longer supports invocation.";
            return "Requested WhatsApp control: "+m.Name+". Verify in WhatsApp.";
        }
        private static string InvokeIncomingPair(List<IntPtr> windows, bool answer) {
            List<ControlMatch> matches=new List<ControlMatch>();
            foreach(IntPtr h in windows) {
                List<IntPtr> one=new List<IntPtr>(); one.Add(h);
                List<ControlMatch> accepts=FindControls(one,new string[]{"Accept","Answer"});
                List<ControlMatch> declines=FindControls(one,new string[]{"Decline","Reject"});
                // Generic labels are only considered in a dedicated call window, and only as a pair.
                string title=WindowTitle(h);
                if(title.IndexOf("call",StringComparison.OrdinalIgnoreCase)>=0 && accepts.Count==1 && declines.Count==1) matches.Add(answer?accepts[0]:declines[0]);
            }
            return InvokeOnlyUnique(matches);
        }
        private static readonly string[] WebAnswerLabels = {"Answer call","Accept call","Answer voice call","Answer video call","Accept voice call","Accept video call","Answer audio call","Accept audio call"};
        private static readonly string[] WebEndLabels = {"End call","Hang up","Hang up call","End voice call","End video call","End audio call","Decline call","Reject call","Decline voice call","Decline video call","Decline audio call","Reject voice call","Reject video call","Reject audio call","Cancel call"};
        private static string TryChromeCall(List<IntPtr> windows, bool answer, bool originOnly) {
            // A shortcut with no profile-specific shell identity can match several profiles.
            // Require one window until the actual PWA/popup behavior is validated.
            if(windows.Count>1) return "Multiple matching Chrome WhatsApp windows; no action taken. Close extra app windows and retry.";
            string result=InvokeOnlyUnique(FindControls(windows,answer?WebAnswerLabels:WebEndLabels,true,originOnly),true,originOnly);
            if(result!=null || windows.Count!=1) return result;
            // WhatsApp Web currently exposes incoming call buttons as Accept / Decline.
            // Only consider these generic names as a unique pair inside a verified
            // WhatsApp HTTPS document, even when an app ID is available.
            List<ControlMatch> accepts=FindControls(windows,new string[]{"Accept"},true,true);
            List<ControlMatch> declines=FindControls(windows,new string[]{"Decline"},true,true);
            if(accepts.Count==0 || declines.Count==0) return null;
            if(accepts.Count!=1 || declines.Count!=1) return "Multiple incoming-call pair controls; no action taken.";
            return InvokeOnlyUnique(answer?accepts:declines,true,true);
        }
        private void ActivateCachedWhatsApp() {
            IntPtr h=cachedWhatsAppWindow;
            uint pid;
            if(h==IntPtr.Zero || !IsWindowVisible(h) || GetWindowThreadProcessId(h,out pid)==0 || pid!=cachedWhatsAppPid || !IsChromeWhatsAppTitleCandidate(h)) {
                cachedWhatsAppWindow=IntPtr.Zero; cachedWhatsAppPid=0; return;
            }
            Activate(h); // Early, user-requested activation only; no control invocation here.
        }
        private void RememberWhatsApp(AppChoice app,List<IntPtr> windows) {
            IntPtr h=windows.Count==1?windows[0]:IntPtr.Zero;
            uint pid=0;
            if(h!=IntPtr.Zero && GetWindowThreadProcessId(h,out pid)==0) h=IntPtr.Zero;
            dispatcher.Invoke((Action)delegate {
                if(Object.ReferenceEquals(selected,app)) {cachedWhatsAppWindow=h;cachedWhatsAppPid=pid;}
            });
        }
        private bool TryForegroundShortcut(AppChoice app) {
            return (bool)dispatcher.Invoke(new Func<bool>(delegate {
                if(!Object.ReferenceEquals(selected,app) || (DateTime.UtcNow-lastForegroundLaunch).TotalSeconds<5) return false;
                lastForegroundLaunch=DateTime.UtcNow;
                try {LaunchChoice(app);return true;} catch(Exception) {return false;}
            }));
        }
        private bool ActivateChromeWhatsApp(IntPtr h) {
            // Run activation on the same UI thread that receives the physical hotkey.
            // Give asynchronous restore a short opportunity to complete. No idle polling,
            // forced input, permanent topmost state or keyboard simulation.
            for(int i=0;i<3;i++) {
                bool active=(bool)dispatcher.Invoke(new Func<bool>(delegate {
                    if(!IsWindowVisible(h) || !NameIs(WindowProcess(h),"chrome")) return false;
                    if(IsIconic(h)) ShowWindowAsync(h,9);
                    if(GetForegroundWindow()!=h) SetForegroundWindow(h);
                    return GetForegroundWindow()==h && !IsIconic(h);
                }));
                if(active) return true;
                Thread.Sleep(75);
            }
            return GetForegroundWindow()==h && !IsIconic(h);
        }
        private static readonly string[] ActiveEndLabels={"End call","Hang up","Hang up call","End voice call","End video call","End audio call","Cancel call"};
        private static readonly string[] StartShareLabels={"Share screen","Share your screen","Screen share","Start sharing","Start screen sharing","Start sharing screen"};
        private static readonly string[] StopShareLabels={"Stop sharing","Stop sharing screen","Stop screen sharing","Stop sharing your screen"};
        private static readonly string[] CallMenuLabels={"More call options","Call options","More call controls","More controls","More options","More actions","More","Menu","Open menu","Call menu","More options for call"};
        private static readonly string[] CameraOnLabels={"Turn on camera","Turn camera on","Enable camera","Start video","Turn on video","Enable video","Start camera","Switch on camera","Start my video"};
        private static readonly string[] CameraOffLabels={"Turn off camera","Turn camera off","Disable camera","Stop video","Turn off video","Disable video","Stop camera","Switch off camera","Stop my video"};
        private static bool IsWithin(UIA.AutomationElement element,UIA.AutomationElement ancestor) {
            for(int i=0;i<100 && element!=null;i++) {
                if(element.Equals(ancestor)) return true;
                element=UIA.TreeWalker.RawViewWalker.GetParent(element);
            }
            return false;
        }
        private static List<ControlMatch> CallMenuNearEnd(List<IntPtr> windows,List<ControlMatch> ends) {
            List<ControlMatch> empty=new List<ControlMatch>();
            if(ends.Count!=1) return empty;
            List<ControlMatch> menus=FindControls(windows,CallMenuLabels,true,true,true,true);
            string status;
            UIA.AutomationElement doc=ChromeWhatsAppDocument(ends[0].Window,out status);
            if(doc==null) return empty;
            UIA.AutomationElement parent=UIA.TreeWalker.RawViewWalker.GetParent(ends[0].Element);
            // Restrict generic More/Menu controls to a nearby common call-toolbar ancestor.
            // Do not climb into the document or try arbitrary page menus.
            for(int depth=0;depth<5 && parent!=null && !parent.Equals(doc);depth++) {
                if(!IsWithin(parent,doc)) break;
                List<ControlMatch> near=new List<ControlMatch>();
                foreach(ControlMatch m in menus) if(m.Window==ends[0].Window && IsWithin(m.Element,parent)) near.Add(m);
                if(near.Count>0) return near;
                parent=UIA.TreeWalker.RawViewWalker.GetParent(parent);
            }
            return empty;
        }
        private static string TryChromeShare(List<IntPtr> windows) {
            // Always verify the actual HTTPS document for new screen/video actions.
            if(windows.Count!=1) return "Need one verified WhatsApp window; use the diagnostic.";
            string status;
            if(ChromeWhatsAppDocument(windows[0],out status)==null) return "WhatsApp HTTPS document not verified.";
            string result=InvokeOnlyUnique(FindControls(windows,StopShareLabels,true,true,true),true,true,true);
            if(result!=null) return result;
            List<ControlMatch> ends=FindControls(windows,ActiveEndLabels,true,true);
            if(ends.Count!=1) return "No unique active call control. Start a call first, or use the diagnostic.";
            result=InvokeOnlyUnique(FindControls(windows,StartShareLabels,true,true,true),true,true,true);
            if(result!=null) return result;
            List<ControlMatch> menus=CallMenuNearEnd(windows,ends);
            if(menus.Count==0) return "Call menu not recognised. Open the three-dot call menu manually and run the WhatsApp controls diagnostic.";
            result=InvokeOnlyUnique(menus,true,true,true,true);
            if(result==null || !result.StartsWith("Requested WhatsApp control:",StringComparison.Ordinal)) return result??"Call menu not available.";
            // Only wait after the explicit key press; never choose a screen or confirm sharing.
            for(int i=0;i<6;i++) {
                Thread.Sleep(150);
                if(FindControls(windows,ActiveEndLabels,true,true).Count!=1) return "Call state changed; screen sharing not requested.";
                result=InvokeOnlyUnique(FindControls(windows,StopShareLabels,true,true,true),true,true,true);
                if(result!=null) return result;
                result=InvokeOnlyUnique(FindControls(windows,StartShareLabels,true,true,true),true,true,true);
                if(result!=null) return result;
            }
            return "Call menu opened, but no invokable Share screen control was found. Run the diagnostic with the menu open.";
        }
        private static string TryCameraToggle(List<IntPtr> windows,bool web) {
            if(windows.Count!=1) return "Need one verified WhatsApp window for camera control.";
            if(web) { string status; if(ChromeWhatsAppDocument(windows[0],out status)==null) return "WhatsApp HTTPS document not verified."; }
            if(FindControls(windows,WebAnswerLabels,web,web).Count>0 ||
               FindControls(windows,new string[]{"Accept","Decline"},web,web).Count>0) return "Incoming call: use the Answer or End key first.";
            List<ControlMatch> ends=FindControls(windows,ActiveEndLabels,web,web);
            if(ends.Count!=1) return "No unique active call; camera not changed. Start or answer a call first.";
            List<ControlMatch> matches=FindControls(windows,CameraOnLabels,web,web);
            matches.AddRange(FindControls(windows,CameraOffLabels,web,web));
            string result=InvokeOnlyUnique(matches,web,web);
            if(result!=null) return result;
            // Generic Camera is allowed only with an actual UIA Toggle pattern in the
            // same nearby call toolbar, not a camera settings menu or a Video call button.
            if(web) {
                string status;
                UIA.AutomationElement doc=ChromeWhatsAppDocument(windows[0],out status);
                if(doc==null) return "WhatsApp HTTPS document not verified.";
                UIA.AutomationElement parent=UIA.TreeWalker.RawViewWalker.GetParent(ends[0].Element);
                UIA.Condition condition=new UIA.AndCondition(new UIA.PropertyCondition(UIA.AutomationElement.NameProperty,"Camera",UIA.PropertyConditionFlags.IgnoreCase),new UIA.PropertyCondition(UIA.AutomationElement.ControlTypeProperty,UIA.ControlType.Button));
                for(int depth=0;depth<5 && parent!=null && !parent.Equals(doc) && IsWithin(parent,doc);depth++) {
                    List<UIA.AutomationElement> toggles=new List<UIA.AutomationElement>();
                    foreach(UIA.AutomationElement e in parent.FindAll(UIA.TreeScope.Descendants,condition)) {
                        object pattern;
                        if(e.Current.IsEnabled && !e.Current.IsOffscreen && e.TryGetCurrentPattern(UIA.TogglePattern.Pattern,out pattern)) toggles.Add(e);
                    }
                    if(toggles.Count>1) return "Multiple camera toggles; no action taken.";
                    if(toggles.Count==1) {
                        UIA.AutomationElement e=toggles[0]; object pattern;
                        UIA.AutomationElement currentDoc=ChromeWhatsAppDocument(windows[0],out status);
                        if(currentDoc==null || !IsWithin(e,currentDoc) || !e.Current.IsEnabled || e.Current.IsOffscreen || !NameIs(e.Current.Name,"Camera") || !e.TryGetCurrentPattern(UIA.TogglePattern.Pattern,out pattern)) return "Camera control changed; no action taken.";
                        UIA.TogglePattern toggle=(UIA.TogglePattern)pattern;
                        if(toggle.Current.ToggleState==UIA.ToggleState.Indeterminate) return "Camera state unclear; no action taken.";
                        toggle.Toggle(); return "Requested WhatsApp control: Camera toggle. Verify in WhatsApp.";
                    }
                    parent=UIA.TreeWalker.RawViewWalker.GetParent(parent);
                }
            }
            return "Camera on/off control not recognised. Run the diagnostic during an active call.";
        }
        private static string DescribeWhatsApp(List<IntPtr> windows) {
            StringBuilder b=new StringBuilder("WhatsApp diagnostic (no chats or contact names intentionally collected)\r\nWindows found: "+windows.Count+"\r\n");
            foreach(IntPtr h in windows) {
                b.AppendLine("Process: "+WindowProcess(h)+" | foreground="+(GetForegroundWindow()==h)+" | minimized="+IsIconic(h));
                try {
                    UIA.AutomationElement root=UIA.AutomationElement.FromHandle(h);
                    UIA.Condition c=new UIA.OrCondition(new UIA.PropertyCondition(UIA.AutomationElement.ControlTypeProperty,UIA.ControlType.Button),new UIA.PropertyCondition(UIA.AutomationElement.ControlTypeProperty,UIA.ControlType.TabItem),new UIA.PropertyCondition(UIA.AutomationElement.ControlTypeProperty,UIA.ControlType.MenuItem),new UIA.PropertyCondition(UIA.AutomationElement.ControlTypeProperty,UIA.ControlType.ListItem),new UIA.PropertyCondition(UIA.AutomationElement.ControlTypeProperty,UIA.ControlType.Custom),new UIA.PropertyCondition(UIA.AutomationElement.ControlTypeProperty,UIA.ControlType.Hyperlink));
                    foreach(UIA.AutomationElement e in root.FindAll(UIA.TreeScope.Descendants,c)) {
                        string n=e.Current.Name??"";
                        // Output only short, common control-like labels; avoid arbitrary chat names.
                        if(n.Length>60 || (!NameIs(n,WebAnswerLabels) && !NameIs(n,WebEndLabels) && !NameIs(n,StartShareLabels) && !NameIs(n,StopShareLabels) && !NameIs(n,CallMenuLabels) && !NameIs(n,CameraOnLabels) && !NameIs(n,CameraOffLabels) && !NameIs(n,"Start video call","Calls","Call","Answer","Accept","Decline","Reject","End call","Hang up","Answer call","Accept call","Decline call","Reject call","Share screen","Screen share","Screen sharing","Stop sharing","Stop sharing screen","Start screen sharing","Stop screen sharing","Turn on camera","Turn off camera","Camera","Video","Voice call","Video call","Accept voice call","Accept video call","Answer voice call","Answer video call","Decline voice call","Decline video call","End voice call","End video call"))) continue;
                        object q; b.AppendLine(n+" | "+e.Current.ControlType.ProgrammaticName+" | enabled="+e.Current.IsEnabled+" | offscreen="+e.Current.IsOffscreen+" | invoke="+e.TryGetCurrentPattern(UIA.InvokePattern.Pattern,out q)+" | expand="+e.TryGetCurrentPattern(UIA.ExpandCollapsePattern.Pattern,out q)+" | toggle="+e.TryGetCurrentPattern(UIA.TogglePattern.Pattern,out q));
                    }
                } catch(Exception e) { b.AppendLine("Inspection: "+e.GetType().Name); }
            }
            return b.ToString();
        }
        private static void LaunchChoice(AppChoice app) {
            if(app.Kind=="file") { if(!File.Exists(app.Target)) throw new FileNotFoundException("Saved application not found."); Launch(app.Target); }
            else { ProcessStartInfo i=new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"\"shell:AppsFolder\\"+app.Target+"\""); i.UseShellExecute=true; using(Process p=Process.Start(i)) {} }
        }
        private void StartWhatsAppAction(string action) {
            if(automationBusy) { if(action=="diagnostic") Notify("WhatsApp","Another action is still running; run the diagnostic again."); return; }
            automationBusy=true;
            AppChoice app=selected;
            bool web=IsWhatsAppChromeSelected();
            string shortcutToken=web?ChromeShortcutAppToken(app):null;
            bool originOnly=web && !HasChromeSelectedIdentity(app,shortcutToken);
            bool mayLaunch=(DateTime.UtcNow-whatsappLaunch).TotalSeconds>=5;
            if(action=="answer" && mayLaunch) whatsappLaunch=DateTime.UtcNow;
            Thread worker=new Thread(delegate() {
                string result;
                try {
                    List<IntPtr> windows=web?ChromeWhatsAppWindows(app,shortcutToken):WhatsAppWindows();
                    if(web) RememberWhatsApp(app,windows);
                    if(action=="diagnostic") {
                        result=(web?"Mode: Chrome WhatsApp web app\r\nSelected app identity available: "+HasChromeSelectedIdentity(app,shortcutToken)+"\r\nVerification mode: "+(originOnly?"WhatsApp HTTPS document origin (not profile-specific)":"Selected app ID")+"\r\nChrome windows with WhatsApp in title (title alone not trusted): "+ChromeWhatsAppTitleCandidates()+"\r\n"+DescribeChromeOriginCandidates():"Mode: native WhatsApp\r\n")+DescribeWhatsApp(windows);
                    }
                    else if((web && action=="share") || action=="camera") {
                        if(windows.Count!=1) result="Need one verified WhatsApp window. Open WhatsApp and retry.";
                        else {
                            bool active=web?ActivateChromeWhatsApp(windows[0]):(bool)dispatcher.Invoke(new Func<bool>(delegate {return Activate(windows[0]);}));
                            if(!active) result="Windows did not allow WhatsApp foreground activation; bring it forward manually and retry.";
                            else {
                                Thread.Sleep(150);
                                windows=web?ChromeWhatsAppWindows(app,shortcutToken):WhatsAppWindows();
                                result=action=="share"?TryChromeShare(windows):TryCameraToggle(windows,web);
                            }
                        }
                    }
                    else if(web && (action=="answer" || action=="end")) {
                        bool answer=action=="answer";
                        if(windows.Count==0 && answer && mayLaunch && app!=null) {
                            // The saved shortcut may restore a minimized PWA whose document is
                            // not exposed until activation. Never invoke controls before verification.
                            if(TryForegroundShortcut(app)) {
                                for(int i=0;i<10 && windows.Count==0;i++) { Thread.Sleep(400); windows=ChromeWhatsAppWindows(app,shortcutToken); }
                            }
                        }
                        bool foreground=false;
                        if(answer && windows.Count==1) {
                            // Always bring the verified app forward on a short Call press,
                            // whether or not there is an incoming call.
                            foreground=ActivateChromeWhatsApp(windows[0]);
                            if(!foreground && TryForegroundShortcut(app)) {
                                // Ask the explicitly selected PWA shortcut to activate itself. Chrome may
                                // open a second window instead; never automate an ambiguous target.
                                for(int i=0;i<8;i++) {
                                    Thread.Sleep(150);
                                    windows=ChromeWhatsAppWindows(app,shortcutToken);
                                    if(windows.Count>1) break;
                                    if(windows.Count==1 && GetForegroundWindow()==windows[0] && !IsIconic(windows[0])) {foreground=true;break;}
                                }
                            }
                            Thread.Sleep(150);
                            windows=ChromeWhatsAppWindows(app,shortcutToken);
                        }
                        if(web) RememberWhatsApp(app,windows);
                        if(answer) foreground=windows.Count==1 && GetForegroundWindow()==windows[0] && !IsIconic(windows[0]);
                        result=TryChromeCall(windows,answer,originOnly);
                        // UIA may expose incoming controls only after Chrome becomes active.
                        // Retry only when no invocation happened, and only for a bounded period.
                        if(answer && result==null && windows.Count==1 && foreground) {
                            for(int i=0;i<5 && result==null;i++) {
                                Thread.Sleep(150);
                                windows=ChromeWhatsAppWindows(app,shortcutToken);
                                if(windows.Count!=1) break;
                                result=TryChromeCall(windows,true,originOnly);
                            }
                        }
                        if(result==null && windows.Count==1 && !answer) {
                            // Preserve the existing End-key retry for controls that are hidden.
                            Activate(windows[0]);
                            Thread.Sleep(250);
                            windows=ChromeWhatsAppWindows(app,shortcutToken);
                            result=TryChromeCall(windows,false,originOnly);
                        }
                        if(answer && windows.Count==1 && !foreground) {
                            // If the later activation succeeds, make one last inspection; never
                            // invoke again after a non-null result (success or ambiguity).
                            foreground=ActivateChromeWhatsApp(windows[0]);
                            if(foreground && result==null) {
                                Thread.Sleep(200);
                                windows=ChromeWhatsAppWindows(app,shortcutToken);
                                result=TryChromeCall(windows,true,originOnly);
                            }
                        }
                        if(answer && result!=null && result.StartsWith("Requested WhatsApp control:",StringComparison.Ordinal) && !foreground)
                            result="Call control requested, but Windows did not allow foreground activation. "+result;
                        if(result==null) result=windows.Count==0?"Chrome WhatsApp window not verified. Use WhatsApp controls diagnostic; check document origin.":
                            (answer?(foreground?"WhatsApp foreground; no recognised incoming call control.":"WhatsApp verified, but Windows did not allow foreground activation; no recognised incoming call control."):"No recognised end or decline button. Use the diagnostic during a call.");
                    }
                    else if(action=="answer") {
                        result=InvokeOnlyUnique(FindControls(windows,new string[]{"Answer call","Accept call","Answer voice call","Answer video call","Accept voice call","Accept video call"}));
                        if(result==null) result=InvokeIncomingPair(windows,true);
                        if(result==null) {
                            if(windows.Count==0 && mayLaunch && app!=null) {
                                LaunchChoice(app);
                                // Bounded startup wait only on explicit key press.
                                for(int i=0;i<10 && windows.Count==0;i++) { Thread.Sleep(400); windows=WhatsAppWindows(); }
                            }
                            if(windows.Count>0) {
                                Activate(windows[0]);
                                result=InvokeOnlyUnique(FindControls(windows,new string[]{"Calls"}));
                                if(result==null) result="WhatsApp opened; Calls control not exposed. Use the diagnostic.";
                            } else result="WhatsApp launch requested or window not recognised; press again when ready.";
                        }
                    } else if(action=="end") {
                        result=InvokeOnlyUnique(FindControls(windows,new string[]{"End call","Hang up","End voice call","End video call","Decline call","Reject call","Decline voice call","Decline video call"}));
                        if(result==null) result=InvokeIncomingPair(windows,false);
                        if(result==null) result="No recognised active or incoming call control. No action taken.";
                    } else {
                        result=InvokeOnlyUnique(FindControls(windows,new string[]{"Stop sharing","Stop sharing screen","Stop screen sharing"}));
                        if(result==null) result=InvokeOnlyUnique(FindControls(windows,new string[]{"Share screen","Screen share","Start screen sharing"}));
                        if(result==null) result="No recognised screen-sharing control. No action taken.";
                    }
                } catch(Exception e) { result="WhatsApp automation failed: "+e.Message; }
                try { dispatcher.BeginInvoke((Action)delegate {
                    automationBusy=false; last=result;
                    if(action=="diagnostic") { try { Clipboard.SetText(result); } catch(Exception) {} MessageBox.Show(result+"\r\n\r\nDiagnostic copied if clipboard was available.","CollabKeys WhatsApp diagnostic"); }
                    else if(!result.StartsWith("Requested WhatsApp control:",StringComparison.Ordinal) && result!="WhatsApp foreground; no recognised incoming call control.") Notify("WhatsApp",result);
                }); } catch(InvalidOperationException) {}
            });
            worker.IsBackground=true; worker.SetApartmentState(ApartmentState.MTA); worker.Start();
        }
        private static bool IsCallingApp(string name) {
            string[] tokens = {"whatsapp", "teams", "zoom", "phone link", "mobile devices", "telegram", "google meet", "webex", "skype", "discord", "signal", "slack", "viber", "ringcentral", "jitsi", "messenger", "imo", "facetime", "linphone", "zoiper", "3cx"};
            string lower = name.Trim().ToLowerInvariant();
            // Do not offer Start-menu uninstallers or maintenance utilities as calling apps.
            if (lower.StartsWith("uninstall") || lower.StartsWith("remove ") || lower.StartsWith("repair ") || lower.StartsWith("update ") || lower.StartsWith("install ")) return false;
            if (lower.Trim() == "meet") return true;
            foreach (string token in tokens) if (lower.Contains(token)) return true;
            return false;
        }
        private static List<AppChoice> DiscoverApps() {
            List<AppChoice> result = new List<AppChoice>();
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            object shell = null, folder = null, items = null;
            try {
                Type t = Type.GetTypeFromProgID("Shell.Application");
                if (t != null) {
                    shell = Activator.CreateInstance(t);
                    folder = shell.GetType().InvokeMember("NameSpace", BindingFlags.InvokeMethod, null, shell, new object[]{"shell:AppsFolder"});
                    if (folder != null) {
                        items = folder.GetType().InvokeMember("Items", BindingFlags.InvokeMethod, null, folder, null);
                        int count = Convert.ToInt32(items.GetType().InvokeMember("Count", BindingFlags.GetProperty, null, items, null));
                        for (int i=0; i<count; i++) {
                            object item = null;
                            try {
                                item = items.GetType().InvokeMember("Item", BindingFlags.InvokeMethod, null, items, new object[]{i});
                                string name = Convert.ToString(item.GetType().InvokeMember("Name", BindingFlags.GetProperty, null, item, null));
                                string target = Convert.ToString(item.GetType().InvokeMember("Path", BindingFlags.GetProperty, null, item, null));
                                if (IsCallingApp(name) && !String.IsNullOrEmpty(target) ) { AppChoice choice = new AppChoice(name, File.Exists(target) ? "file" : "shell", target); if (names.Add(name + "|" + choice.Source)) result.Add(choice); }
                            } catch (Exception) { } finally { ReleaseCom(item); }
                        }
                    }
                }
            } catch (Exception) { } finally { ReleaseCom(items); ReleaseCom(folder); ReleaseCom(shell); }
            foreach (Environment.SpecialFolder root in new Environment.SpecialFolder[]{Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonPrograms}) {
                string folderPath = Environment.GetFolderPath(root);
                if (!Directory.Exists(folderPath)) continue;
                try {
                    foreach (string path in Directory.EnumerateFiles(folderPath, "*.lnk", SearchOption.AllDirectories)) {
                        string name = Path.GetFileNameWithoutExtension(path);
                        if (IsCallingApp(name)) { AppChoice choice = new AppChoice(name,"file",path); if (names.Add(name + "|" + choice.Source)) result.Add(choice); }
                    }
                } catch (Exception) { }
            }
            result.Sort(delegate(AppChoice a, AppChoice b) { return StringComparer.CurrentCultureIgnoreCase.Compare(a.Name,b.Name); });
            return result;
        }
        private static void ReleaseCom(object o) { if (o != null && Marshal.IsComObject(o)) Marshal.ReleaseComObject(o); }
        private static string DescribeSource(string kind, string target) {
            if (kind == "shell") {
                if (target.IndexOf("MSEdge", StringComparison.OrdinalIgnoreCase)>=0) return "Edge web app";
                if (target.IndexOf("Chrome", StringComparison.OrdinalIgnoreCase)>=0) return "Chrome web app";
                if (target.IndexOf("_crx_", StringComparison.OrdinalIgnoreCase)>=0) return "Browser web app";
                return "Windows app";
            }
            if (String.Equals(Path.GetExtension(target), ".lnk", StringComparison.OrdinalIgnoreCase)) {
                object shell=null, link=null;
                try {
                    Type t=Type.GetTypeFromProgID("WScript.Shell");
                    if (t!=null) {
                        shell=Activator.CreateInstance(t);
                        link=shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod,null,shell,new object[]{target});
                        string exe=Convert.ToString(link.GetType().InvokeMember("TargetPath",BindingFlags.GetProperty,null,link,null));
                        string args=Convert.ToString(link.GetType().InvokeMember("Arguments",BindingFlags.GetProperty,null,link,null));
                        if (args.IndexOf("--app",StringComparison.OrdinalIgnoreCase)>=0) {
                            string name=Path.GetFileName(exe).ToLowerInvariant();
                            if(name.StartsWith("chrome")) return "Chrome web app";
                            if(name.StartsWith("msedge")) return "Edge web app";
                        }
                    }
                } catch(Exception) {} finally {ReleaseCom(link);ReleaseCom(shell);}
            }
            return "Desktop shortcut";
        }
        [StructLayout(LayoutKind.Sequential)]
        private struct ShellSize { public int cx,cy; public ShellSize(int w,int h){cx=w;cy=h;} }
        [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemImageFactory {
            [PreserveSig] int GetImage(ShellSize size,uint flags,out IntPtr bitmap);
        }
        [DllImport("shell32.dll",CharSet=CharSet.Unicode,PreserveSig=true)]
        private static extern int SHCreateItemFromParsingName(string path,IntPtr bind,ref Guid iid,[MarshalAs(UnmanagedType.Interface)] out IShellItemImageFactory item);
        [DllImport("gdi32.dll")] [return:MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteObject(IntPtr handle);
        private static Bitmap AppArtwork(AppChoice choice) {
            IShellItemImageFactory item=null; IntPtr hb=IntPtr.Zero;
            try {
                Guid iid=typeof(IShellItemImageFactory).GUID;
                string path=choice.Kind=="shell" ? @"shell:AppsFolder\"+choice.Target : choice.Target;
                int hr=SHCreateItemFromParsingName(path,IntPtr.Zero,ref iid,out item);
                if (hr>=0 && item!=null && item.GetImage(new ShellSize(64,64),4,out hb)>=0 && hb!=IntPtr.Zero) {
                    // Preserve the alpha channel of Shell's 32-bit DIB where available.
                    using(Bitmap raw=Image.FromHbitmap(hb)) {
                        Bitmap copy=new Bitmap(raw.Width,raw.Height,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                        using(Graphics g=Graphics.FromImage(copy)) g.DrawImageUnscaled(raw,0,0);
                        return copy;
                    }
                }
            } catch(Exception) {} finally {if(hb!=IntPtr.Zero)DeleteObject(hb);ReleaseCom(item);}
            try {if(choice.Kind=="file") using(Icon icon=Icon.ExtractAssociatedIcon(choice.Target)) if(icon!=null) return icon.ToBitmap();} catch(Exception){}
            return SystemIcons.Application.ToBitmap();
        }
        private static Color RGB(int r,int g,int b){return Color.FromArgb(r,g,b);}
        private static Button MakeButton(string text, Color back, Color fore, Font font, int height) {
            Button b=new Button(); b.Text=text; b.Font=font; b.FlatStyle=FlatStyle.Flat;
            b.FlatAppearance.BorderSize=0; b.BackColor=back; b.ForeColor=fore;
            b.Cursor=Cursors.Hand; b.UseVisualStyleBackColor=false;
            b.Dock=DockStyle.Fill; b.Margin=Padding.Empty; b.Height=height; return b;
        }
        private static System.Drawing.Drawing2D.GraphicsPath RoundRect(Rectangle r,int radius) {
            int d=radius*2; System.Drawing.Drawing2D.GraphicsPath p=new System.Drawing.Drawing2D.GraphicsPath();
            p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
        }
        private static Label PickerLabel(string text, Font font, Color color, int height, int bottom) {
            Label l=new Label(); l.Text=text; l.Font=font; l.ForeColor=color;
            l.Dock=DockStyle.Fill; l.AutoSize=false; l.AutoEllipsis=true;
            l.TextAlign=ContentAlignment.MiddleLeft; l.Margin=new Padding(0,0,0,bottom); l.Height=height;
            return l;
        }
        private static void AddPickerRow(TableLayoutPanel layout, Control control, int height) {
            int row=layout.RowCount++; layout.RowStyles.Add(new RowStyle(SizeType.Absolute,height));
            layout.Controls.Add(control,0,row);
        }
        private static int TextHeight(Control control, int width, int extra) {
            Size size=TextRenderer.MeasureText(control.Text,control.Font,new Size(Math.Max(1,width-control.Padding.Horizontal),100000),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.TextBoxControl);
            return size.Height+control.Padding.Vertical+control.Margin.Vertical+extra;
        }
        private static int ButtonWidth(Button button,int padding) {
            return Math.Max(button.GetPreferredSize(Size.Empty).Width,TextRenderer.MeasureText(button.Text,button.Font).Width)+padding;
        }
        private void ChooseScreenMode() {
            if(choosing) {RestoreSettings(2); return;}
            choosing=true; settingsKey=2;
            try {
                Color bg=RGB(15,19,28), panel=RGB(24,31,44), muted=RGB(159,174,194), white=RGB(239,245,255), accent=RGB(99,163,255), selectedBg=RGB(30,52,82);
                Rectangle work=Screen.FromHandle(GetForegroundWindow()).WorkingArea;
                using(Form form=new Form()) {
                    settingsForm=form;
                    form.Text="CollabKeys | Screen key"; form.StartPosition=FormStartPosition.Manual;
                    form.FormBorderStyle=FormBorderStyle.Sizable; form.MaximizeBox=true; form.MinimizeBox=true;
                    form.SizeGripStyle=SizeGripStyle.Show;
                    form.Icon=brandIcon; form.AutoScaleMode=AutoScaleMode.None; form.BackColor=bg; form.ForeColor=white;
                    form.Location=work.Location;
                    float dpi; using(Graphics g=form.CreateGraphics()) dpi=g.DpiX;
                    float scale=Math.Max(1f,dpi/96f);
                    Func<int,int> px=delegate(int v){return Math.Max(1,(int)Math.Round(v*scale));};
                    // Use measured point-font text, rather than guessing a fixed row height.
                    using(Font headline=new Font("Segoe UI",19,FontStyle.Bold,GraphicsUnit.Point))
                    using(Font regular=new Font("Segoe UI",10,FontStyle.Regular,GraphicsUnit.Point))
                    using(Font small=new Font("Segoe UI",10,FontStyle.Regular,GraphicsUnit.Point))
                    using(Font nameFont=new Font("Segoe UI",11,FontStyle.Bold,GraphicsUnit.Point))
                    using(Font buttonFont=new Font("Segoe UI",10,FontStyle.Bold,GraphicsUnit.Point)) {
                        form.Font=regular;
                        int clientW=Math.Min(px(570),Math.Max(1,work.Width-px(24)));
                        int clientH=Math.Min(px(465),Math.Max(1,work.Height-px(52)));
                        form.ClientSize=new Size(clientW,clientH);
                        int frameW=form.Width-clientW,frameH=form.Height-clientH;
                        form.MinimumSize=new Size(Math.Min(form.Width,px(410)+frameW),Math.Min(form.Height,px(300)+frameH));
                        form.Location=new Point(work.Left+Math.Max(0,(work.Width-form.Width)/2),work.Top+Math.Max(0,(work.Height-form.Height)/2));
                        int pad=px(20);
                        TableLayoutPanel outer=new TableLayoutPanel(); outer.Dock=DockStyle.Fill;outer.BackColor=bg;
                        outer.ColumnCount=1;outer.RowCount=2;outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
                        outer.RowStyles.Add(new RowStyle(SizeType.Percent,100));outer.RowStyles.Add(new RowStyle(SizeType.Absolute,px(64)));
                        Panel viewport=new Panel();viewport.Dock=DockStyle.Fill;viewport.AutoScroll=true;viewport.Margin=Padding.Empty;viewport.BackColor=bg;
                        TableLayoutPanel layout=new TableLayoutPanel();layout.Location=Point.Empty;layout.AutoSize=false;layout.Padding=new Padding(pad,px(16),pad,px(12));
                        layout.ColumnCount=1;layout.RowCount=0;layout.GrowStyle=TableLayoutPanelGrowStyle.AddRows;layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));layout.BackColor=bg;
                        Label brand=PickerLabel("COLLABKEYS  /  BY BIGXPT",small,accent,1,px(5));
                        Label title=PickerLabel("Screen key action",headline,white,1,px(4));
                        Label intro=PickerLabel("Choose what a short press should do during a call.",regular,muted,1,px(12));
                        Label current=PickerLabel("CURRENT SETTING  /  "+(screenCameraMode?"Camera on / off":"Share / stop sharing"),small,accent,1,px(10));
                        RadioButton share=new RadioButton();share.Text="Share / stop sharing screen";share.Font=nameFont;share.ForeColor=white;share.BackColor=panel;share.Dock=DockStyle.Fill;share.Padding=new Padding(px(12),px(4),px(8),0);share.Margin=Padding.Empty;share.Checked=!screenCameraMode;share.AccessibleDescription="Start or stop presenting during a call. Default action.";
                        RadioButton camera=new RadioButton();camera.Text="Camera on / off";camera.Font=nameFont;camera.ForeColor=white;camera.BackColor=panel;camera.Dock=DockStyle.Fill;camera.Padding=new Padding(px(12),px(4),px(8),0);camera.Margin=new Padding(0,px(8),0,0);camera.Checked=screenCameraMode;camera.AccessibleDescription="Switch video on or off during a call.";
                        Label shareDetail=PickerLabel("Start or stop presenting during a call. Default action.",small,muted,1,0);shareDetail.BackColor=panel;shareDetail.Padding=new Padding(px(33),0,px(12),px(9));
                        Label cameraDetail=PickerLabel("Switch your video on or off during a call.",small,muted,1,0);cameraDetail.BackColor=panel;cameraDetail.Padding=new Padding(px(33),0,px(12),px(9));
                        Label hint=PickerLabel("Hold the Screen key for 0.5 seconds to change this setting.",small,muted,1,0);hint.Margin=new Padding(0,px(13),0,0);
                        Label[] labels={brand,title,intro,current,shareDetail,cameraDetail,hint};
                        foreach(Label label in labels){label.AutoEllipsis=false;label.TextAlign=ContentAlignment.MiddleLeft;}
                        EventHandler update=delegate {share.BackColor=shareDetail.BackColor=share.Checked?selectedBg:panel;camera.BackColor=cameraDetail.BackColor=camera.Checked?selectedBg:panel;};
                        share.CheckedChanged+=update;camera.CheckedChanged+=update;
                        shareDetail.Cursor=Cursors.Hand;cameraDetail.Cursor=Cursors.Hand;
                        shareDetail.Click+=delegate{share.Checked=true;share.Focus();};cameraDetail.Click+=delegate{camera.Checked=true;camera.Focus();};
                        Control[] rows={brand,title,intro,current,share,shareDetail,camera,cameraDetail,hint};
                        foreach(Control row in rows)AddPickerRow(layout,row,1);
                        update(null,EventArgs.Empty);
                        viewport.Controls.Add(layout);
                        Button cancel=MakeButton("Cancel",panel,white,regular,px(42));cancel.DialogResult=DialogResult.Cancel;
                        Button save=MakeButton("Save action",accent,bg,buttonFont,px(42));
                        // Button sizes come from native preferred sizes plus comfortable padding.
                        int cancelW=Math.Max(px(96),ButtonWidth(cancel,px(24)));
                        int saveW=Math.Max(px(140),ButtonWidth(save,px(24)));
                        int buttonH=Math.Max(px(42),Math.Max(cancel.GetPreferredSize(Size.Empty).Height,save.GetPreferredSize(Size.Empty).Height)+px(8));
                        TableLayoutPanel buttons=new TableLayoutPanel();buttons.Dock=DockStyle.Fill;buttons.Margin=Padding.Empty;buttons.Padding=new Padding(pad,px(9),pad,px(13));buttons.BackColor=bg;buttons.ColumnCount=4;buttons.RowCount=1;
                        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,cancelW));buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,px(8)));buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,saveW));buttons.RowStyles.Add(new RowStyle(SizeType.Percent,100));buttons.Controls.Add(cancel,1,0);buttons.Controls.Add(save,3,0);
                        outer.RowStyles[1].Height=buttonH+buttons.Padding.Vertical;
                        form.MinimumSize=new Size(Math.Min(form.Width,Math.Max(form.MinimumSize.Width,cancelW+saveW+px(8)+buttons.Padding.Horizontal+frameW)),form.MinimumSize.Height);
                        outer.Controls.Add(viewport,0,0);outer.Controls.Add(buttons,0,1);form.Controls.Add(outer);
                        form.AcceptButton=save;form.CancelButton=cancel;share.TabIndex=0;camera.TabIndex=1;cancel.TabIndex=2;save.TabIndex=3;
                        // Reflow only while the settings window is open and resized. Reserve a
                        // scrollbar gutter so its appearance cannot repeatedly change wrap widths.
                        bool arranging=false;
                        Action arrange=delegate {
                            if(arranging || viewport.ClientSize.Width<=0)return;
                            arranging=true;layout.SuspendLayout();
                            try {
                                // ClientSize can already exclude a visible scrollbar; reconstruct
                                // the same available width in both states.
                                int gutter=SystemInformation.VerticalScrollBarWidth;
                                int width=Math.Max(1,viewport.ClientSize.Width-(viewport.VerticalScroll.Visible?0:gutter));
                                int contentWidth=Math.Max(1,width-layout.Padding.Horizontal);
                                int total=layout.Padding.Vertical;
                                using(Graphics g=form.CreateGraphics()) {
                                    for(int i=0;i<rows.Length;i++) {
                                        Control row=rows[i];bool radio=row is RadioButton;
                                        int textWidth=Math.Max(1,contentWidth-row.Padding.Horizontal-row.Margin.Horizontal-(radio?px(26):0));
                                        Size measured=TextRenderer.MeasureText(g,row.Text,row.Font,new Size(textWidth,100000),TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.TextBoxControl);
                                        int h=Math.Max(measured.Height,radio?px(30):px(18))+row.Padding.Vertical+row.Margin.Vertical+px(radio?8:4);
                                        layout.RowStyles[i].Height=h;total+=h;
                                    }
                                }
                                layout.Size=new Size(width,total);viewport.AutoScrollMinSize=new Size(0,total);
                            } finally {layout.ResumeLayout(true);arranging=false;}
                        };
                        viewport.SizeChanged+=delegate{arrange();};
                        save.Click+=delegate {try {Directory.CreateDirectory(Path.GetDirectoryName(ScreenConfigPath));File.WriteAllText(ScreenConfigPath,camera.Checked?"camera":"share");screenCameraMode=camera.Checked;last="Screen key set to "+(screenCameraMode?"camera on / off":"share / stop sharing");form.DialogResult=DialogResult.OK;form.Close();}catch(Exception e){MessageBox.Show(form,e.Message,"Unable to save");}};
                        form.TopMost=true;form.ActiveControl=screenCameraMode?camera:share;
                        form.Shown+=delegate {arrange();form.BringToFront();form.Activate();SetForegroundWindow(form.Handle);form.BeginInvoke((MethodInvoker)delegate {if(!form.IsDisposed){form.TopMost=false;form.Activate();SetForegroundWindow(form.Handle);}});};
                        if(form.ShowDialog()==DialogResult.OK) Notify("Screen key",last);
                    }
                }
            } catch(Exception e) {Notify("Screen settings",e.Message);}
            finally {screenHoldTimer.Stop();screenHoldClock.Stop();settingsForm=null;settingsKey=0;choosing=false;}
        }
        private void ChooseApp() {
            if (choosing) {RestoreSettings(3); return;}
            choosing=true; settingsKey=3;
            Dictionary<AppChoice,Bitmap> artwork=new Dictionary<AppChoice,Bitmap>();
            try {
                List<AppChoice> apps=new List<AppChoice>();
                if(selected!=null) apps.Add(selected);
                Color bg=RGB(15,19,28), panel=RGB(24,31,44), muted=RGB(159,174,194), white=RGB(239,245,255), accent=RGB(99,163,255), selectedBg=RGB(30,52,82);
                Rectangle work=Screen.FromHandle(GetForegroundWindow()).WorkingArea;
                using(Form form=new Form()) {
                    settingsForm=form;
                    form.Text="CollabKeys | Calling app"; form.StartPosition=FormStartPosition.Manual;
                    form.FormBorderStyle=FormBorderStyle.Sizable; form.MaximizeBox=true; form.MinimizeBox=true; form.SizeGripStyle=SizeGripStyle.Show;
                    form.Icon=brandIcon; form.AutoScaleMode=AutoScaleMode.None;
                    form.BackColor=bg; form.ForeColor=white;
                    // Scale fonts and geometry together once, rather than mixing fixed pixel bounds
                    // with WinForms DPI autoscaling. Fit the initial window to the active monitor.
                    form.Location=work.Location;
                    float dpi; using(Graphics g=form.CreateGraphics()) dpi=g.DpiX;
                    float scale=Math.Max(1f,dpi/96f);
                    Func<int,int> px=delegate(int v){return Math.Max(1,(int)Math.Round(v*scale));};
                    using(Font headline=new Font("Segoe UI",19,FontStyle.Bold,GraphicsUnit.Point))
                    using(Font regular=new Font("Segoe UI",10,FontStyle.Regular,GraphicsUnit.Point))
                    using(Font small=new Font("Segoe UI",9,FontStyle.Regular,GraphicsUnit.Point))
                    using(Font nameFont=new Font("Segoe UI",11,FontStyle.Bold,GraphicsUnit.Point))
                    using(Font buttonFont=new Font("Segoe UI",10,FontStyle.Bold,GraphicsUnit.Point)) {
                        form.Font=regular;
                        int clientW=Math.Min(px(590),Math.Max(1,work.Width-px(24)));
                        int clientH=Math.Min(px(650),Math.Max(1,work.Height-px(52)));
                        form.ClientSize=new Size(clientW,clientH);
                        int frameW=form.Width-clientW, frameH=form.Height-clientH;
                        form.MinimumSize=new Size(Math.Min(form.Width,px(440)+frameW),Math.Min(form.Height,px(450)+frameH));
                        form.Location=new Point(work.Left+Math.Max(0,(work.Width-form.Width)/2),work.Top+Math.Max(0,(work.Height-form.Height)/2));
                        int pad=px(20);
                        TableLayoutPanel layout=new TableLayoutPanel(); layout.Dock=DockStyle.Fill; layout.Padding=new Padding(pad,px(14),pad,px(16));
                        layout.ColumnCount=1; layout.RowCount=0; layout.GrowStyle=TableLayoutPanelGrowStyle.AddRows;
                        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100)); layout.BackColor=bg;
                        Label brand=PickerLabel("COLLABKEYS  /  BY BIGXPT",small,accent,px(22),0);
                        Label title=PickerLabel("Choose your calling app",headline,white,px(38),0);
                        Label sub=PickerLabel("Select the app your Call key should open.",regular,muted,px(27),px(5));
                        Label current=PickerLabel(selected==null?"CURRENT DEFAULT  /  Not assigned":"CURRENT DEFAULT  /  "+selected.Name,small,accent,px(32),px(5));
                        current.BackColor=panel; current.Padding=new Padding(px(10),0,px(8),0);
                        Label searchLabel=PickerLabel("Search installed apps",small,muted,px(22),0);
                        TextBox search=new TextBox(); search.Font=regular; search.BackColor=panel; search.ForeColor=white;
                        search.BorderStyle=BorderStyle.None; search.AccessibleName="Search installed apps"; search.Dock=DockStyle.Fill;
                        Panel searchFrame=new Panel(); searchFrame.BackColor=panel; searchFrame.Padding=new Padding(px(10),px(8),px(10),0);
                        searchFrame.Dock=DockStyle.Fill; searchFrame.Margin=new Padding(0,0,0,px(8)); searchFrame.Controls.Add(search);
                        Panel results=new Panel(); results.Dock=DockStyle.Fill; results.Margin=Padding.Empty;
                        ListBox list=new ListBox(); list.Font=regular; list.BackColor=bg; list.ForeColor=white;
                        list.BorderStyle=BorderStyle.None; list.DrawMode=DrawMode.OwnerDrawFixed; list.ItemHeight=Math.Max(px(64),TextRenderer.MeasureText("Ag",nameFont).Height+TextRenderer.MeasureText("Ag",small).Height+px(22));
                        list.IntegralHeight=false; list.Dock=DockStyle.Fill; list.Margin=Padding.Empty; list.AccessibleName="Installed calling applications";
                        Label empty=PickerLabel("Finding installed apps...",regular,muted,px(50),0);
                        empty.Dock=DockStyle.Fill; empty.TextAlign=ContentAlignment.MiddleCenter; empty.Visible=false;
                        results.Controls.Add(list); results.Controls.Add(empty); empty.BringToFront();
                        Label footer=PickerLabel("Hold the Call key for 0.5 seconds to change apps.",small,muted,px(30),0);
                        Button browse=MakeButton("Browse...",panel,white,regular,px(40));
                        Button cancel=MakeButton("Cancel",panel,white,regular,px(40)); cancel.DialogResult=DialogResult.Cancel;
                        Button save=MakeButton("Set default",accent,bg,buttonFont,px(40));
                        TableLayoutPanel buttons=new TableLayoutPanel(); buttons.Dock=DockStyle.Fill; buttons.Margin=Padding.Empty;
                        buttons.ColumnCount=6; buttons.RowCount=1;
                        int browseW=Math.Max(px(112),ButtonWidth(browse,px(24))), cancelW=Math.Max(px(96),ButtonWidth(cancel,px(24))), saveW=Math.Max(px(142),ButtonWidth(save,px(24)));
                        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,browseW));
                        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
                        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,px(8)));
                        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,cancelW));
                        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,px(8)));
                        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,saveW));
                        buttons.RowStyles.Add(new RowStyle(SizeType.Percent,100));
                        buttons.Controls.Add(browse,0,0); buttons.Controls.Add(cancel,3,0); buttons.Controls.Add(save,5,0);
                        layout.SuspendLayout();
                        AddPickerRow(layout,brand,px(22)); AddPickerRow(layout,title,px(38));
                        AddPickerRow(layout,sub,px(32)); AddPickerRow(layout,current,px(38));
                        AddPickerRow(layout,searchLabel,px(22)); AddPickerRow(layout,searchFrame,px(42));
                        int resultsRow=layout.RowCount++; layout.RowStyles.Add(new RowStyle(SizeType.Percent,100)); layout.Controls.Add(results,0,resultsRow);
                        AddPickerRow(layout,footer,px(30)); AddPickerRow(layout,buttons,px(48));
                        int buttonHeight=Math.Max(px(46),Math.Max(browse.GetPreferredSize(Size.Empty).Height,Math.Max(cancel.GetPreferredSize(Size.Empty).Height,save.GetPreferredSize(Size.Empty).Height))+px(10));
                        form.MinimumSize=new Size(Math.Min(form.Width,Math.Max(form.MinimumSize.Width,browseW+cancelW+saveW+px(32)+layout.Padding.Horizontal+frameW)),form.MinimumSize.Height);
                        Label[] measuredLabels={brand,title,sub,current,searchLabel};
                        foreach(Label label in measuredLabels) label.AutoEllipsis=false;
                        bool arranging=false;
                        Action arrange=delegate {
                            if(arranging || form.IsDisposed)return;
                            arranging=true;layout.SuspendLayout();
                            try {
                                int width=Math.Max(1,form.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-layout.Padding.Horizontal);
                                int fixedHeight=layout.Padding.Vertical;
                                for(int i=0;i<measuredLabels.Length;i++) {
                                    int h=TextHeight(measuredLabels[i],width,px(i==1?12:8));
                                    layout.RowStyles[i].Height=h;fixedHeight+=h;
                                }
                                int searchHeight=search.PreferredHeight+searchFrame.Padding.Vertical+searchFrame.Margin.Vertical+px(10);
                                int footerHeight=TextHeight(footer,width,px(12));
                                layout.RowStyles[5].Height=searchHeight;
                                layout.RowStyles[7].Height=footerHeight;
                                layout.RowStyles[8].Height=buttonHeight;
                                fixedHeight+=searchHeight+footerHeight+buttonHeight;
                                layout.Size=new Size(Math.Max(1,form.ClientSize.Width-SystemInformation.VerticalScrollBarWidth),Math.Max(form.ClientSize.Height,fixedHeight+list.ItemHeight*2));
                                form.MinimumSize=new Size(form.MinimumSize.Width,Math.Min(work.Height,Math.Max(px(350)+frameH,fixedHeight+list.ItemHeight+frameH)));
                            } finally {layout.ResumeLayout(true);arranging=false;}
                        };
                        form.ClientSizeChanged+=delegate{if(form.WindowState!=FormWindowState.Minimized)arrange();};
                        Panel pickerViewport=new Panel();pickerViewport.Dock=DockStyle.Fill;pickerViewport.AutoScroll=true;
                        layout.Dock=DockStyle.None;layout.Location=Point.Empty;pickerViewport.Controls.Add(layout);form.Controls.Add(pickerViewport);
                        layout.ResumeLayout(true); arrange();
                        search.TabIndex=0; list.TabIndex=1; browse.TabIndex=2; cancel.TabIndex=3; save.TabIndex=4;
                        form.AcceptButton=save; form.CancelButton=cancel;
                        list.Resize+=delegate{list.Invalidate();};
                        bool loading=true;
                        Action refresh=delegate {
                            string prior=list.SelectedItem==null?(selected==null?null:selected.Target):((AppChoice)list.SelectedItem).Target;
                            list.BeginUpdate(); list.Items.Clear(); int match=-1;
                            foreach(AppChoice app in apps) if((app.Name+" "+app.Source).IndexOf(search.Text,StringComparison.OrdinalIgnoreCase)>=0) {
                                int index=list.Items.Add(app); if(String.Equals(app.Target,prior,StringComparison.OrdinalIgnoreCase))match=index;
                            }
                            if(match>=0)list.SelectedIndex=match;
                            else if(list.Items.Count>0 && !loading)list.SelectedIndex=0;
                            list.EndUpdate(); empty.Text=loading?"Finding installed apps...":"No matching apps. Try another search or Browse.";
                            empty.Visible=list.Items.Count==0; save.Enabled=list.SelectedItem!=null;
                        };
                        list.DrawItem+=delegate(object sender,DrawItemEventArgs e) {
                            if(e.Index<0 || e.Index>=list.Items.Count)return;
                            AppChoice a=(AppChoice)list.Items[e.Index]; bool active=(e.State&DrawItemState.Selected)!=0;
                            bool isDefault=selected!=null && String.Equals(selected.Target,a.Target,StringComparison.OrdinalIgnoreCase);
                            e.Graphics.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                            using(var background=new SolidBrush(bg))e.Graphics.FillRectangle(background,e.Bounds);
                            Rectangle card=new Rectangle(e.Bounds.X+1,e.Bounds.Y+px(3),Math.Max(1,e.Bounds.Width-px(5)),e.Bounds.Height-px(6));
                            int radius=Math.Min(px(9),Math.Min(card.Width,card.Height)/2);
                            if(radius<1)return;
                            using(var path=RoundRect(card,radius))using(var fill=new SolidBrush(active?selectedBg:panel))using(var pen=new Pen(active?accent:RGB(39,49,66))) {e.Graphics.FillPath(fill,path);e.Graphics.DrawPath(pen,path);}
                            Bitmap image;if(!artwork.TryGetValue(a,out image)){image=AppArtwork(a);artwork[a]=image;}
                            e.Graphics.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            int iconSize=px(34); e.Graphics.DrawImage(image,new Rectangle(card.X+px(10),card.Y+(card.Height-iconSize)/2,iconSize,iconSize));
                            string badge=isDefault?"DEFAULT":(active?"Selected":"");
                            int badgeWidth=badge.Length==0?0:TextRenderer.MeasureText(e.Graphics,badge,small).Width+px(12);
                            int reserve=badgeWidth+px(12); int textX=card.X+px(56);
                            int textWidth=Math.Max(1,card.Right-textX-reserve);
                            TextFormatFlags flags=TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix;
                            int nameH=TextRenderer.MeasureText(e.Graphics,"Ag",nameFont).Height;
                            int sourceH=TextRenderer.MeasureText(e.Graphics,"Ag",small).Height;
                            int textY=card.Y+Math.Max(0,(card.Height-nameH-sourceH-px(2))/2);
                            TextRenderer.DrawText(e.Graphics,a.Name,nameFont,new Rectangle(textX,textY,textWidth,nameH),white,flags);
                            TextRenderer.DrawText(e.Graphics,a.Source,small,new Rectangle(textX,textY+nameH+px(2),textWidth,sourceH),muted,flags);
                            if(badge.Length>0)TextRenderer.DrawText(e.Graphics,badge,small,new Rectangle(card.Right-badgeWidth-px(8),card.Y,badgeWidth,card.Height),accent,flags|TextFormatFlags.Right);
                            if((e.State&DrawItemState.Focus)!=0 && list.Focused)e.DrawFocusRectangle();
                        };
                        search.TextChanged+=delegate{refresh();}; list.SelectedIndexChanged+=delegate{save.Enabled=list.SelectedItem!=null;};
                        browse.Click+=delegate {
                            using(OpenFileDialog pick=new OpenFileDialog()) {
                                pick.Title="Choose a calling application";pick.Filter="Applications and shortcuts (*.exe;*.lnk)|*.exe;*.lnk";pick.CheckFileExists=true;pick.DereferenceLinks=false;
                                if(pick.ShowDialog(form)==DialogResult.OK){AppChoice a=apps.Find(delegate(AppChoice c){return String.Equals(c.Target,pick.FileName,StringComparison.OrdinalIgnoreCase);});if(a==null){a=new AppChoice(Path.GetFileNameWithoutExtension(pick.FileName),"file",pick.FileName);apps.Add(a);}search.Clear();refresh();list.SelectedItem=a;}
                            }
                        };
                        save.Click+=delegate {AppChoice a=list.SelectedItem as AppChoice;if(a==null)return;try{SaveChoice(a);form.DialogResult=DialogResult.OK;form.Close();}catch(Exception e){MessageBox.Show(form,e.Message,"Unable to save");}};
                        list.DoubleClick+=delegate {if(list.IndexFromPoint(list.PointToClient(Cursor.Position))>=0 && save.Enabled)save.PerformClick();};
                        // Show and activate before app discovery can delay the hotkey response.
                        // TopMost is only a temporary presentation aid, not a permanent window mode.
                        form.TopMost=true; form.ActiveControl=search; refresh();
                        form.Shown+=delegate {
                            form.BringToFront(); form.Activate(); SetForegroundWindow(form.Handle); search.Focus();
                            form.BeginInvoke((MethodInvoker)delegate {
                                if(form.IsDisposed)return;
                                form.TopMost=false; form.Activate(); SetForegroundWindow(form.Handle); search.Focus();
                                form.UseWaitCursor=true; form.Update();
                                try {
                                    List<AppChoice> discovered=DiscoverApps();
                                    foreach(AppChoice a in discovered) if(!apps.Exists(delegate(AppChoice b){return String.Equals(a.Target,b.Target,StringComparison.OrdinalIgnoreCase);}))apps.Add(a);
                                    apps.Sort(delegate(AppChoice a,AppChoice b){return StringComparer.CurrentCultureIgnoreCase.Compare(a.Name,b.Name);});
                                } catch(Exception e){Notify("App discovery",e.Message);}
                                finally {loading=false;form.UseWaitCursor=false;refresh();}
                            });
                        };
                        if(form.ShowDialog()==DialogResult.OK)Notify("Default saved",selected.Name+" assigned. Press the call key again to launch it.");
                    }
                }
            } catch(Exception e){Notify("Selection failed",e.Message);}
            finally {foreach(Bitmap b in artwork.Values)b.Dispose();holdTimer.Stop();holdClock.Stop();settingsForm=null;settingsKey=0;choosing=false;}
        }
        private static void Launch(string target) {
            ProcessStartInfo info = new ProcessStartInfo(target);
            info.UseShellExecute = true;
            using (Process process = Process.Start(info)) { }
        }
        private static string FindCalendarShortcut() {
            Environment.SpecialFolder[] roots = { Environment.SpecialFolder.Programs, Environment.SpecialFolder.CommonPrograms };
            foreach (Environment.SpecialFolder root in roots) {
                string folder = Environment.GetFolderPath(root);
                if (String.IsNullOrEmpty(folder) || !Directory.Exists(folder)) continue;
                try {
                    foreach (string path in Directory.EnumerateFiles(folder, "*.lnk", SearchOption.AllDirectories)) {
                        if (String.Equals(Path.GetFileNameWithoutExtension(path), "Google Calendar", StringComparison.OrdinalIgnoreCase)) return path;
                    }
                } catch (UnauthorizedAccessException) { }
                catch (IOException) { }
            }
            return null;
        }
        private string OpenCalendar(bool toggle) {
            IntPtr existing = FindCalendarWindow();
            if (existing != IntPtr.Zero) {
                if (toggle && !IsIconic(existing) && GetForegroundWindow() == existing) {
                    bool dedicated = IsDedicatedCalendarApp(existing);
                    // Recheck immediately before acting in case focus changed during identification.
                    if (GetForegroundWindow() != existing || !IsCalendarWindow(existing))
                        return "Calendar focus changed; no close requested.";
                    if (dedicated) {
                        if (!PostMessage(existing, 0x0010, IntPtr.Zero, IntPtr.Zero))
                            return "Windows refused the Calendar close request.";
                        calendarLaunch = DateTime.MinValue; // allow an immediate reopen after close
                        return "Requested normal close of the Google Calendar app window.";
                    }
                    ShowWindowAsync(existing, 6); // SW_MINIMIZE: protect unrelated browser tabs
                    return "Minimised Calendar browser window; dedicated app identity not verified.";
                }
                return Activate(existing) ? "Restored existing Google Calendar window." : "Calendar is already open; Windows did not allow foreground activation.";
            }
            if ((DateTime.UtcNow - calendarLaunch).TotalSeconds < 5) return "Calendar launch already requested; duplicate suppressed.";
            calendarLaunch = DateTime.UtcNow;
            string shortcut = FindCalendarShortcut();
            if (shortcut != null) {
                try { Launch(shortcut); return "Requested installed Google Calendar shortcut."; }
                catch (System.ComponentModel.Win32Exception) { }
                catch (InvalidOperationException) { }
            }
            Launch(CalendarUrl);
            return "Opened Google Calendar URL (installed shortcut not found or failed).";
        }
        protected override void ExitThreadCore() {
            Cleanup();
            base.ExitThreadCore();
        }
        protected override void Dispose(bool disposing) {
            if (disposing) Cleanup();
            base.Dispose(disposing);
        }
        private void Cleanup() {
            if (cleaned) return;
            cleaned = true;
            holdTimer.Stop();
            holdTimer.Dispose();
            screenHoldTimer.Stop();
            screenHoldTimer.Dispose();
            diagnosticTimer.Stop();
            diagnosticTimer.Dispose();
            if (hotkeys != null) hotkeys.Dispose();
            dispatcher.Dispose();
            tray.Visible = false;
            tray.Dispose();
            brandIcon.Dispose();
            menu.Dispose();
        }
    }
}
