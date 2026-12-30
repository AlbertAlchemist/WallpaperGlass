// WallpaperGlass: makes chosen app windows translucent and puts a live copy of the
// Wallpaper Engine wallpaper (never the desktop icons) directly behind them. It never touches the apps' files.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("WallpaperGlass")]
[assembly: AssemblyDescription("Shows the live Wallpaper Engine wallpaper behind Claude, Codex and Antigravity")]
[assembly: AssemblyProduct("WallpaperGlass")]
[assembly: AssemblyCopyright("MIT License")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

static class Log
{
    static readonly object gate = new object();
    static readonly string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wallpaperglass.log");
    public static void Write(string text)
    {
        lock (gate)
            try
            {
                if (File.Exists(file) && new FileInfo(file).Length > 200000) File.Delete(file);
                File.AppendAllText(file, DateTime.Now.ToString("[yyyy-MM-dd HH:mm:ss] ") + text + Environment.NewLine, new UTF8Encoding(false));
            }
            catch (Exception) { } // a read-only folder must not stop the tool
    }
}

static class Native
{
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    public delegate void WinEventProc(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential)]
    public struct THUMB { public uint Flags; public RECT Dest, Src; public byte Opacity; public int Visible, ClientOnly; }

    [DllImport("user32")] public static extern bool EnumWindows(EnumProc e, IntPtr l);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string cls, string title);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32")] public static extern bool IsZoomed(IntPtr h);
    [DllImport("user32")] public static extern IntPtr GetWindow(IntPtr h, uint cmd);
    [DllImport("user32")] public static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32")] public static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("user32")] public static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
    [DllImport("user32")] public static extern bool GetLayeredWindowAttributes(IntPtr h, out uint key, out byte alpha, out uint flags);
    [DllImport("user32")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int ht, uint flags);
    [DllImport("user32")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32")] public static extern bool RedrawWindow(IntPtr h, IntPtr r, IntPtr rgn, uint flags);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool SetProp(IntPtr h, string n, IntPtr v);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr GetProp(IntPtr h, string n);
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern IntPtr RemoveProp(IntPtr h, string n);
    [DllImport("user32")] public static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc p, uint pid, uint tid, uint flags);
    [DllImport("user32")] public static extern bool UnhookWinEvent(IntPtr h);
    [DllImport("user32")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
    [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int n);
    [DllImport("dwmapi")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int n);
    [DllImport("dwmapi")] public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int n);
    [DllImport("dwmapi")] public static extern int DwmRegisterThumbnail(IntPtr dest, IntPtr src, out IntPtr id);
    [DllImport("dwmapi")] public static extern int DwmUnregisterThumbnail(IntPtr id);
    [DllImport("dwmapi")] public static extern int DwmUpdateThumbnailProperties(IntPtr id, ref THUMB p);

    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("kernel32")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr p, int flags, StringBuilder s, ref int n);
    // Asks about one process only; Process.ProcessName walks every process on the machine.
    public static string ExeOf(IntPtr h)
    {
        uint pid; GetWindowThreadProcessId(h, out pid);
        IntPtr p = OpenProcess(0x1000, false, pid); if (p == IntPtr.Zero) return null;
        try { var s = new StringBuilder(1024); int n = 1024; return QueryFullProcessImageName(p, 0, s, ref n) ? s.ToString() : null; }
        finally { CloseHandle(p); }
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DISPLAY
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text;
        public int State;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }
    [DllImport("user32", CharSet = CharSet.Unicode)] public static extern bool EnumDisplayDevices(string dev, int i, ref DISPLAY d, int flags);

    public const int GWL_STYLE = -16, GWL_EXSTYLE = -20, WS_EX_LAYERED = 0x80000;
    public const string Mark = "WallpaperGlass.Added";

    public static string ClassOf(IntPtr h) { var s = new StringBuilder(128); GetClassName(h, s, 128); return s.ToString(); }

    public static RECT Frame(IntPtr h)
    {
        RECT r;
        if (DwmGetWindowAttribute(h, 9, out r, 16) != 0) GetWindowRect(h, out r);
        return r;
    }
    public static bool Cloaked(IntPtr h) { int v; return DwmGetWindowAttribute(h, 14, out v, 4) == 0 && v != 0; }

    // Undo only what this tool added; the mark lives on the window, so this works after a crash too.
    public static void Restore(IntPtr h)
    {
        if (!IsWindow(h) || GetProp(h, Mark) == IntPtr.Zero) return;
        SetLayeredWindowAttributes(h, 0, 255, 2);
        if (GetProp(h, Mark).ToInt64() == 1) SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) & ~WS_EX_LAYERED);
        RemoveProp(h, Mark);
        RedrawWindow(h, IntPtr.Zero, IntPtr.Zero, 0x485); // invalidate, erase, frame, all children
    }
    public static void RestoreAll() { EnumWindows((h, l) => { Restore(h); return true; }, IntPtr.Zero); }
}

// The still picture Wallpaper Engine saves for the current wallpaper. No icons, no GPU work.
static class Still
{
    static string path; static DateTime stamp; static Bitmap image; static Size size;
    public static Bitmap Get(Size screen)
    {
        string p = null;
        using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop")) if (k != null) p = k.GetValue("Wallpaper") as string;
        if (string.IsNullOrEmpty(p) || !File.Exists(p)) return image;
        DateTime t = File.GetLastWriteTimeUtc(p);
        if (image != null && p == path && t == stamp && size == screen) return image;
        try
        {
            using (var raw = Image.FromStream(new MemoryStream(File.ReadAllBytes(p))))
            {
                var b = new Bitmap(screen.Width, screen.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                double z = Math.Max((double)screen.Width / raw.Width, (double)screen.Height / raw.Height);
                int w = (int)Math.Ceiling(raw.Width * z), h = (int)Math.Ceiling(raw.Height * z);
                using (var g = Graphics.FromImage(b)) g.DrawImage(raw, (screen.Width - w) / 2, (screen.Height - h) / 2, w, h);
                if (image != null) image.Dispose();
                image = b; path = p; stamp = t; size = screen;
            }
        }
        catch (Exception) { } // half-written file: keep the old picture, retry on the next tick
        return image;
    }
}

// A second, off-screen Wallpaper Engine window. It exists only while it is being looked at.
static class Live
{
    public const string Title = "WallpaperGlass Source";
    public static volatile object WindowBox = IntPtr.Zero; public static Rectangle Screen;
    public static IntPtr Window { get { return (IntPtr)WindowBox; } private set { WindowBox = value; } }
    static string playing; static DateTime opened, lastWanted, cfgStamp; static Dictionary<string, object> selected;

    static string exePath; static DateTime exeChecked;
    static string Exe()
    {
        if ((DateTime.UtcNow - exeChecked).TotalSeconds < 15) return exePath;
        exeChecked = DateTime.UtcNow; return exePath = FindExe();
    }
    static string FindExe()
    {
        foreach (var n in new[] { "wallpaper64", "wallpaper32" })
            foreach (var p in Process.GetProcessesByName(n)) using (p) { try { return p.MainModule.FileName; } catch { } }
        return null;
    }
    static void Control(string exe, string args)
    {
        try { using (Process.Start(new ProcessStartInfo(exe, "-control " + args) { UseShellExecute = false })) { } } catch { }
    }
    static string MonitorKey(string device)
    {
        var d = new Native.DISPLAY(); d.Size = Marshal.SizeOf(d);
        return Native.EnumDisplayDevices(device, 0, ref d, 1) ? d.Id.Replace('\\', '/') : null;
    }
    static string Wallpaper(string exe, string device)
    {
        string cfg = Path.Combine(Path.GetDirectoryName(exe), "config.json");
        try
        {
            DateTime t = File.GetLastWriteTimeUtc(cfg);
            if (selected == null || t != cfgStamp)
            {
                var root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(File.ReadAllText(cfg));
                object user; // settings are stored per Windows user name
                if (!root.TryGetValue(Environment.UserName, out user)) return null;
                var conf = (Dictionary<string, object>)((Dictionary<string, object>)((Dictionary<string, object>)user)["general"])["wallpaperconfig"];
                selected = (Dictionary<string, object>)conf["selectedwallpapers"]; cfgStamp = t;
            }
            string key = MonitorKey(device);
            foreach (var kv in selected)
                if (string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase))
                {
                    string f = (string)((Dictionary<string, object>)kv.Value)["file"], j = Path.Combine(Path.GetDirectoryName(f), "project.json");
                    if (f.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
                    return File.Exists(j) ? j : f;
                }
        }
        catch (Exception) { }
        return null;
    }
    // Runs on a worker thread: Wallpaper Engine does not answer window calls while it loads, and the UI must not wait for it.
    // Looks at the real window every time instead of remembering what should be there, so nothing can be left behind.
    static int busy;
    public static void Tick(bool wanted, Screen screen)
    {
        if (Interlocked.Exchange(ref busy, 1) == 1) return;
        ThreadPool.QueueUserWorkItem(delegate { try { Step(wanted, screen); } catch (Exception) { } finally { Interlocked.Exchange(ref busy, 0); } });
    }
    static IntPtr Find() { return Native.FindWindow("WPEOverlappedWallpaper", Title); }
    static void Step(bool wanted, Screen screen)
    {
        DateTime now = DateTime.UtcNow; IntPtr h = Find();
        if (wanted) lastWanted = now;
        if (h == IntPtr.Zero) Window = IntPtr.Zero;
        if (!wanted)
        {
            if (h != IntPtr.Zero && (now - lastWanted).TotalSeconds > 20) CloseNow(); else if (h != IntPtr.Zero) Place(h);
            return;
        }
        string exe = Exe(), file = exe == null ? null : Wallpaper(exe, screen.DeviceName);
        if (file == null) { if (h != IntPtr.Zero) CloseNow(); return; }
        if (h != IntPtr.Zero && (file != playing || Screen != screen.Bounds)) { CloseNow(); return; } // wallpaper or monitor changed
        if (h != IntPtr.Zero) { Place(h); return; }
        if ((now - opened).TotalSeconds < 8) return; // still loading
        playing = file; Screen = screen.Bounds; opened = now;
        Log.Write("播放动态壁纸：" + file);
        // Opened tiny in the bottom-right corner so nothing flashes; Place() then moves it off screen at full size.
        Control(exe, "openWallpaper -file \"" + file + "\" -playInWindow \"" + Title + "\" -width 8 -height 8 -x " + (Screen.Right - 2) + " -y " + (Screen.Bottom - 2) + " -borderless");
    }
    static void Place(IntPtr h)
    {
        int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE); Native.RECT r; Native.GetWindowRect(h, out r);
        if ((ex & 0x08000080) != 0x08000080) Native.SetWindowLong(h, Native.GWL_EXSTYLE, ex | 0x08000080); // no taskbar button, no focus
        if (r.L != -16000 || r.R - r.L != Screen.Width || r.B - r.T != Screen.Height)
        {
            Native.SetWindowPos(h, new IntPtr(1), -16000, 0, Screen.Width, Screen.Height, 0x10 | 0x20);
            return; // confirmed on the next pass
        }
        Window = h;
    }
    public static bool Pending { get { return Window == IntPtr.Zero && ((DateTime.UtcNow - opened).TotalSeconds < 8 || Find() != IntPtr.Zero); } }
    static void CloseNow()
    {
        if (Window != IntPtr.Zero) Log.Write("关闭动态壁纸，改用静态图");
        Window = IntPtr.Zero; opened = DateTime.MinValue;
        string exe = Exe(); if (exe != null) Control(exe, "closeWallpaper -location \"" + Title + "\"");
    }
    public static void Close() { if (Find() != IntPtr.Zero) CloseNow(); }
}

// The wallpaper that sits right behind one app window: still picture, live picture on top of it.
class Backing : Form
{
    readonly IntPtr target;
    IntPtr thumb, source;
    Bitmap still; Rectangle last, screen;
    public Backing(IntPtr t)
    {
        target = t;
        FormBorderStyle = FormBorderStyle.None; ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual; BackColor = Color.Black;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.Opaque, true);
        Native.SetLayeredWindowAttributes(Handle, 0, 255, 2);
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get { var c = base.CreateParams; c.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x8000000; return c; } // layered, click-through, tool, no-activate
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        if (still == null) { e.Graphics.Clear(Color.Black); return; }
        e.Graphics.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
        e.Graphics.DrawImage(still, e.ClipRectangle, new Rectangle(e.ClipRectangle.X + last.X - screen.X, e.ClipRectangle.Y + last.Y - screen.Y, e.ClipRectangle.Width, e.ClipRectangle.Height), GraphicsUnit.Pixel);
    }
    public void Sync()
    {
        if (!Native.IsWindowVisible(target) || Native.IsIconic(target) || Native.Cloaked(target)) { Conceal(); return; }
        Native.RECT f = Native.Frame(target);
        Rectangle scr = System.Windows.Forms.Screen.FromHandle(target).Bounds;
        Rectangle box = Rectangle.Intersect(Rectangle.FromLTRB(f.L, f.T, f.R, f.B), scr);
        if (box.Width <= 0 || box.Height <= 0) { Conceal(); return; }
        Bitmap img = Still.Get(scr.Size);
        IntPtr live = Live.Screen == scr ? Live.Window : IntPtr.Zero;
        bool moved = box != last || scr != screen, newSource = live != source;
        if (!moved && !newSource && img == still && Native.IsWindowVisible(Handle) && Native.GetWindow(target, 2) == Handle) return;
        if (newSource)
        {
            Drop(); source = live;
            if (live != IntPtr.Zero && Native.DwmRegisterThumbnail(Handle, live, out thumb) != 0) thumb = IntPtr.Zero;
        }
        bool repaint = moved || img != still;
        last = box; screen = scr; still = img;
        if (thumb != IntPtr.Zero && (moved || newSource))
        {
            var p = new Native.THUMB(); p.Flags = 1 | 2 | 4 | 8; p.Opacity = 255; p.Visible = 1;
            p.Src.L = box.Left - scr.Left; p.Src.T = box.Top - scr.Top; p.Src.R = box.Right - scr.Left; p.Src.B = box.Bottom - scr.Top;
            p.Dest.R = box.Width; p.Dest.B = box.Height;
            Native.DwmUpdateThumbnailProperties(thumb, ref p);
        }
        int corner = Native.IsZoomed(target) ? 1 : 2;
        Native.DwmSetWindowAttribute(Handle, 33, ref corner, 4);
        Native.SetWindowPos(Handle, target, box.X, box.Y, box.Width, box.Height, 0x10 | 0x200 | 0x40); // directly below the app
        if (repaint) Invalidate();
    }
    public void Conceal() { Native.ShowWindow(Handle, 0); }
    void Drop() { if (thumb != IntPtr.Zero) { Native.DwmUnregisterThumbnail(thumb); thumb = IntPtr.Zero; } }
    protected override void Dispose(bool disposing) { Drop(); base.Dispose(disposing); }
}

class AppRule { public string Name, Match; /* end of the program path, or a part of it */ public bool On; public int Opacity; }

class Tool : ApplicationContext
{
    readonly List<AppRule> rules = new List<AppRule>();
    readonly Dictionary<IntPtr, AppRule> windows = new Dictionary<IntPtr, AppRule>();
    readonly Dictionary<IntPtr, Backing> backings = new Dictionary<IntPtr, Backing>();
    readonly Dictionary<uint, List<IntPtr>> hooks = new Dictionary<uint, List<IntPtr>>(); // per process, 0 = global
    readonly Native.WinEventProc onEvent; // kept referenced: Windows calls it
    readonly NotifyIcon tray = new NotifyIcon();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly EventWaitHandle quit;
    readonly string dir = AppDomain.CurrentDomain.BaseDirectory;
    int mode = 2; // 0 = plain see-through, 1 = still picture, 2 = live while in use

    public Tool(EventWaitHandle q)
    {
        quit = q; Load(); Log.Write("启动");
        tray.Icon = MakeIcon(); tray.Text = "WallpaperGlass 壁纸透出"; tray.ContextMenuStrip = Menu(); tray.Visible = true;
        onEvent = OnEvent;
        Hook(0, 0x0003, 0x0003); Live.Close();
        timer.Interval = 1000; timer.Tick += delegate { if (quit.WaitOne(0)) ExitThread(); else Scan(); };
        timer.Start(); Scan();
    }
    void Hook(uint pid, uint a, uint b)
    {
        if (!hooks.ContainsKey(pid)) hooks[pid] = new List<IntPtr>();
        hooks[pid].Add(Native.SetWinEventHook(a, b, IntPtr.Zero, onEvent, pid, 0, 2));
    }
    // Listen only to the chosen apps, so other programs' activity costs nothing.
    void HookApps()
    {
        var live = new HashSet<uint> { 0 };
        foreach (var h in windows.Keys) { uint pid; Native.GetWindowThreadProcessId(h, out pid); live.Add(pid); }
        foreach (var pid in live) if (!hooks.ContainsKey(pid)) { Hook(pid, 0x0016, 0x0017); Hook(pid, 0x8001, 0x8004); Hook(pid, 0x800B, 0x800B); Hook(pid, 0x8017, 0x8018); }
        foreach (var pid in new List<uint>(hooks.Keys)) if (!live.Contains(pid)) { foreach (var k in hooks[pid]) Native.UnhookWinEvent(k); hooks.Remove(pid); }
    }

    void OnEvent(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time)
    {
        if (ev == 0x0003) { SyncAll(); return; }              // foreground changed: z-order moved
        if (obj != 0 || child != 0) return;
        Backing b;
        if (!backings.TryGetValue(h, out b)) return;
        if (ev == 0x8001) { Forget(h); return; }              // destroyed
        if (ev == 0x0016 || ev == 0x8003) b.Conceal(); else b.Sync();
    }
    void SyncAll() { foreach (var b in new List<Backing>(backings.Values)) b.Sync(); }

    AppRule RuleFor(IntPtr h)
    {
        if (!Native.IsWindowVisible(h) || Native.GetWindow(h, 4) != IntPtr.Zero) return null; // owned = dialog/menu
        if ((Native.GetWindowLong(h, Native.GWL_STYLE) & 0x40000) == 0) return null;          // only resizable main windows
        if (Native.ClassOf(h) != "Chrome_WidgetWin_1") return null;
        string exe = Native.ExeOf(h) ?? "";
        return rules.Find(r => r.On && exe.IndexOf(r.Match, StringComparison.OrdinalIgnoreCase) >= 0);
    }

    void Scan()
    {
        var found = new Dictionary<IntPtr, AppRule>();
        Native.EnumWindows((h, l) => { var r = RuleFor(h); if (r != null) found[h] = r; return true; }, IntPtr.Zero);
        foreach (var h in new List<IntPtr>(windows.Keys)) if (!found.ContainsKey(h)) { Native.Restore(h); Forget(h); }
        foreach (var kv in found)
        {
            IntPtr h = kv.Key; int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
            bool ours = Native.GetProp(h, Native.Mark) != IntPtr.Zero;
            bool layered = (ex & Native.WS_EX_LAYERED) != 0;
            if (layered && !ours)
            {
                // Already layered: safe to take over only if it is plainly opaque. Mark 2 = keep the style on restore.
                uint key, flags; byte alpha;
                if (!Native.GetLayeredWindowAttributes(h, out key, out alpha, out flags) || flags != 2 || alpha != 255) continue;
            }
            if (!ours) Native.SetProp(h, Native.Mark, new IntPtr(layered ? 2 : 1));
            if ((ex & Native.WS_EX_LAYERED) == 0) Native.SetWindowLong(h, Native.GWL_EXSTYLE, ex | Native.WS_EX_LAYERED);
            Native.SetLayeredWindowAttributes(h, 0, (byte)(kv.Value.Opacity * 255 / 100), 2);
            if (!windows.ContainsKey(h)) Log.Write("已透出壁纸：" + kv.Value.Name + "（不透明度 " + kv.Value.Opacity + "%）");
            windows[h] = kv.Value;
            if (mode > 0 && !backings.ContainsKey(h)) { backings[h] = new Backing(h); }
        }
        HookApps();
        IntPtr front = Native.GetForegroundWindow();
        bool wanted = mode == 2 && windows.ContainsKey(front) && !Native.IsIconic(front) && SystemInformation.PowerStatus.PowerLineStatus != PowerLineStatus.Offline;
        Live.Tick(wanted, wanted ? Screen.FromHandle(front) : null);
        timer.Interval = wanted && Live.Pending ? 100 : 1000;
        SyncAll();
    }
    void Forget(IntPtr h)
    {
        windows.Remove(h); Backing b;
        if (backings.TryGetValue(h, out b)) { backings.Remove(h); b.Dispose(); }
    }

    ContextMenuStrip Menu()
    {
        var m = new ContextMenuStrip();
        foreach (var rule in rules)
        {
            var r = rule;
            var on = new ToolStripMenuItem(r.Name) { Checked = r.On, CheckOnClick = true };
            on.CheckedChanged += delegate { r.On = on.Checked; Save(); Scan(); };
            var label = new ToolStripMenuItem("    不透明度 " + r.Opacity + "%") { Enabled = false };
            var bar = new TrackBar { Minimum = 50, Maximum = 100, Value = r.Opacity, TickFrequency = 10, Width = 200, AutoSize = false, Height = 32 };
            bar.ValueChanged += delegate { r.Opacity = bar.Value; label.Text = "    不透明度 " + r.Opacity + "%"; Save(); Scan(); };
            m.Items.Add(on); m.Items.Add(label); m.Items.Add(new ToolStripControlHost(bar)); m.Items.Add(new ToolStripSeparator());
        }
        var names = new[] { "直接透明（会看到后面的窗口和图标）", "静态壁纸（最省资源）", "动态壁纸（只在使用时播放）" };
        var modes = new List<ToolStripMenuItem>();
        for (int i = 2; i >= 0; i--)
        {
            int n = i; var it = new ToolStripMenuItem(names[n]) { Checked = mode == n };
            it.Click += delegate
            {
                mode = n; Save(); foreach (var x in modes) x.Checked = x == it;
                if (n < 2) Live.Close();
                if (n == 0) { foreach (var b in backings.Values) b.Dispose(); backings.Clear(); }
                Scan();
            };
            modes.Add(it); m.Items.Add(it);
        }
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("退出并恢复原样", null, delegate { ExitThread(); });
        return m;
    }

    string Ini { get { return Path.Combine(dir, "settings.ini"); } }
    void Load()
    {
        rules.Add(new AppRule { Name = "Antigravity", Match = @"\Antigravity.exe", On = true, Opacity = 86 });
        rules.Add(new AppRule { Name = "Codex", Match = @"\OpenAI.Codex_", // its program is called ChatGPT.exe
            On = false, Opacity = 86 });
        rules.Add(new AppRule { Name = "Claude", Match = @"\app\claude.exe", On = false, Opacity = 86 });
        if (!File.Exists(Ini)) return;
        foreach (var line in File.ReadAllLines(Ini))
        {
            var kv = line.Split('='); if (kv.Length != 2) continue;
            if (kv[0] == "mode") { int.TryParse(kv[1], out mode); continue; }
            var r = rules.Find(x => x.Name == kv[0]); var v = kv[1].Split(','); int o;
            if (r == null || v.Length != 2 || !int.TryParse(v[1], out o)) continue;
            r.On = v[0] == "1"; r.Opacity = Math.Max(50, Math.Min(100, o));
        }
    }
    void Save()
    {
        var s = new List<string> { "mode=" + mode };
        foreach (var r in rules) s.Add(r.Name + "=" + (r.On ? "1" : "0") + "," + r.Opacity);
        try { File.WriteAllLines(Ini, s.ToArray()); } catch (IOException) { }
    }
    static Icon MakeIcon()
    {
        using (var b = new Bitmap(32, 32)) using (var g = Graphics.FromImage(b))
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var br = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(0, 0, 32, 32), Color.MediumPurple, Color.DeepSkyBlue, 45f)) g.FillEllipse(br, 1, 1, 30, 30);
            using (var w = new SolidBrush(Color.FromArgb(170, 255, 255, 255))) g.FillRectangle(w, 9, 10, 14, 12);
            return Icon.FromHandle(b.GetHicon());
        }
    }
    protected override void ExitThreadCore()
    {
        timer.Stop(); foreach (var l in hooks.Values) foreach (var h in l) Native.UnhookWinEvent(h);
        Live.Close();
        foreach (var h in new List<IntPtr>(windows.Keys)) { Native.Restore(h); Forget(h); }
        Log.Write("退出，所有窗口已恢复原样");
        tray.Visible = false; tray.Dispose(); base.ExitThreadCore();
    }
}

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
        bool first;
        using (var quit = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\WallpaperGlass.Quit"))
        using (var mutex = new Mutex(true, "Local\\WallpaperGlass", out first))
        {
            bool restore = args.Length > 0 && args[0] == "--restore";
            if (!first) { if (restore) quit.Set(); return; } // running copy restores and exits
            if (restore) { Native.RestoreAll(); Live.Close(); return; }
            quit.Reset();
            Application.EnableVisualStyles();
            Application.Run(new Tool(quit));
        }
    }
}
