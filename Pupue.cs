using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

class Item { public int K, X, Y, W; public double B, D; }
class Opened { public int K; public string[] Cue; public Rectangle R; }

static class Win32
{
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string n);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc p, IntPtr l);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr h, int cmd);
    [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, int a, out int v, int size);
    [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr h, int m, IntPtr w, IntPtr l, int flags, int ms, out IntPtr res);
    [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] public static extern IntPtr GetClassLongPtr(IntPtr h, int i);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] public static extern IntPtr SetWindowLongPtr(IntPtr h, int i, IntPtr v);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, int flags);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] public static extern IntPtr GetKeyboardLayout(int thread);

    public static void RealTaskbar(bool show)
    {
        IntPtr tray = FindWindow("Shell_TrayWnd", null);
        if (tray != IntPtr.Zero && IsWindowVisible(tray) != show) ShowWindow(tray, show ? 5 : 0);
    }

    public static void Open(string target)
    {
        try
        {
            if (target.StartsWith("shell:")) Process.Start("explorer.exe", target);
            else Process.Start(target);
        }
        catch { }
    }
}

// Клавиша Win и клики мимо меню
static class Hooks
{
    delegate IntPtr Proc(int code, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, Proc p, IntPtr mod, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string n);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, int flags, IntPtr extra);

    public static Action Toggle, Escape;
    public static Action<Point> Click;
    static IntPtr kb, ms;
    static Proc kbProc, msProc;
    static bool winDown, alone;

    public static void Install()
    {
        kbProc = Keyboard; msProc = Mouse;
        IntPtr mod = GetModuleHandle(null);
        kb = SetWindowsHookEx(13, kbProc, mod, 0);
        ms = SetWindowsHookEx(14, msProc, mod, 0);
    }

    public static void Remove() { UnhookWindowsHookEx(kb); UnhookWindowsHookEx(ms); }

    static IntPtr Keyboard(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0 && (Marshal.ReadInt32(l, 8) & 0x10) == 0) // не трогаем программный ввод
        {
            int vk = Marshal.ReadInt32(l), msg = (int)w;
            bool down = msg == 0x100 || msg == 0x104;
            if (vk == 0x1B && down) Escape();
            if (vk == 0x5B || vk == 0x5C)
            {
                if (down) { if (!winDown) { winDown = true; alone = true; } }
                else
                {
                    winDown = false;
                    if (alone)
                    {
                        // пустая клавиша между нажатием и отпусканием Win не даёт открыться штатному меню
                        keybd_event(0xE8, 0, 0, IntPtr.Zero);
                        keybd_event(0xE8, 0, 2, IntPtr.Zero);
                        keybd_event((byte)vk, 0, 3, IntPtr.Zero);
                        Toggle();
                        return (IntPtr)1;
                    }
                }
            }
            else if (down && winDown) alone = false;
        }
        return CallNextHookEx(kb, code, w, l);
    }

    static IntPtr Mouse(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0 && ((int)w == 0x201 || (int)w == 0x204))
            Click(new Point(Marshal.ReadInt32(l), Marshal.ReadInt32(l, 4)));
        return CallNextHookEx(ms, code, w, l);
    }
}

// Рабочий стол XP: лежит под всеми окнами и закрывает настоящие значки, ничего в системе не меняя
class Desk : Form
{
    static readonly string[] Names = { "Мой ПК", "Корзина", "Интернет", "pu.wav", "Мемы", "CD-ROM", "Pupue.exe", "Поиск", "Konata", "Тако" };
    static readonly string[] Files = { "computer", "", "ie", "winPlayer", "pictures", "", "", "search", "messenger", "" };
    static readonly string[] Targets = { "shell:MyComputerFolder", "shell:RecycleBinFolder", "https://www.google.com", "", "shell:My Pictures", "", "", "search-ms:", "", "" };
    readonly Dictionary<string, Image> icons = new Dictionary<string, Image>();
    readonly Image face;
    readonly Bitmap back;
    readonly float k;
    int faces;

    public Desk(string dir, Image wallpaper, Image face, float k)
    {
        this.face = face;
        this.k = k;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        Bounds = Screen.PrimaryScreen.Bounds;
        foreach (string f in Files)
            if (f != "")
                try { icons[f] = Image.FromFile(Path.Combine(dir, f + ".png")); } catch { }
        back = new Bitmap(Width, Height);
        using (Graphics g = Graphics.FromImage(back))
        {
            g.Clear(Color.FromArgb(58, 110, 165));
            if (wallpaper != null)
            {
                float z = Math.Max(Width / (float)wallpaper.Width, Height / (float)wallpaper.Height);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(wallpaper, (Width - wallpaper.Width * z) / 2, (Height - wallpaper.Height * z) / 2, wallpaper.Width * z, wallpaper.Height * z);
            }
        }
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x80 | 0x08000000; return p; }
    }

    // владелец = окно рабочего стола, поэтому Win+D нас не прячет
    public void Attach()
    {
        IntPtr shell = Win32.FindWindow("Progman", null);
        for (IntPtr w = IntPtr.Zero; (w = Win32.FindWindowEx(IntPtr.Zero, w, "WorkerW", null)) != IntPtr.Zero;)
            if (Win32.FindWindowEx(w, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) shell = w;
        Win32.SetWindowLongPtr(Handle, -8, shell);
        Win32.SetWindowPos(Handle, (IntPtr)1, 0, 0, 0, 0, 0x13);
    }

    public int Faces { set { if (value != faces) { faces = value; Invalidate(); } } }

    Rectangle Cell(int i)
    {
        return new Rectangle((int)((i < 7 ? 6 : 96) * k), (int)((8 + (i < 7 ? i : i - 7) * 86) * k), (int)(86 * k), (int)(80 * k));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.DrawImageUnscaled(back, 0, 0);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        using (var f = new Font("Tahoma", 12 * k, GraphicsUnit.Pixel))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center })
            for (int i = 0; i < Names.Length; i++)
            {
                Rectangle c = Cell(i);
                var r = new Rectangle(c.X + (int)(19 * k), c.Y, (int)(48 * k), (int)(48 * k));
                Image im;
                if ((i < faces || i == 9) && face != null)
                {
                    using (var path = new GraphicsPath())
                    {
                        path.AddEllipse(r);
                        var state = g.Save();
                        g.SetClip(path);
                        float z = face.Width / 952f;
                        g.DrawImage(face, r, new RectangleF(300 * z, 90 * z, 360 * z, 360 * z), GraphicsUnit.Pixel);
                        g.Restore(state);
                    }
                    g.DrawEllipse(Pens.White, r);
                }
                else if (icons.TryGetValue(Files[i], out im)) g.DrawImage(im, r);
                else Simple(g, i, r);
                var text = new PointF(c.X + c.Width / 2f, c.Y + 52 * k);
                g.DrawString(Names[i], f, Brushes.Black, text.X + 1, text.Y + 1, sf);
                g.DrawString(Names[i], f, Brushes.White, text, sf);
            }
    }

    // значки, которых нет в наборе
    void Simple(Graphics g, int i, Rectangle r)
    {
        float u = r.Width / 8f, x = r.X, y = r.Y;
        if (i == 1)
        {
            g.FillPolygon(Brushes.WhiteSmoke, new PointF[] { new PointF(x + u, y + 2 * u), new PointF(x + 7 * u, y + 2 * u), new PointF(x + 6 * u, y + 8 * u), new PointF(x + 2 * u, y + 8 * u) });
            g.FillEllipse(Brushes.Silver, x + u, y + u, 6 * u, 2 * u);
            g.FillEllipse(Brushes.SeaGreen, x + 3 * u, y + 4 * u, 2 * u, 2 * u);
        }
        else if (i == 5)
        {
            g.FillEllipse(Brushes.Gainsboro, r);
            g.FillPie(Brushes.LightSkyBlue, r, 200, 60);
            g.FillEllipse(Brushes.SlateGray, x + 3 * u, y + 3 * u, 2 * u, 2 * u);
        }
        else
        {
            var p = new PointF[10];
            for (int n = 0; n < 10; n++)
            {
                double a = -Math.PI / 2 + n * Math.PI / 5, len = (n % 2 == 0 ? 4.2 : 1.9) * u;
                p[n] = new PointF((float)(x + 4 * u + len * Math.Cos(a)), (float)(y + 4 * u + len * Math.Sin(a)));
            }
            g.FillPolygon(Brushes.Gold, p);
            g.DrawPolygon(Pens.DarkGoldenrod, p);
        }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        for (int i = 0; i < Names.Length; i++)
            if (Cell(i).Contains(e.Location) && Targets[i] != "") Win32.Open(Targets[i]);
    }
}

// Панель задач XP вместо настоящей
class Bar : Form
{
    readonly List<IntPtr> tasks = new List<IntPtr>();
    readonly Dictionary<IntPtr, string> titles = new Dictionary<IntPtr, string>();
    readonly Dictionary<IntPtr, Image> icons = new Dictionary<IntPtr, Image>();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 250 };
    readonly Image start;
    readonly int pid = Process.GetCurrentProcess().Id;
    readonly float k;
    public Action Toggle;

    public Bar(string dir, float k)
    {
        this.k = k;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        Rectangle s = Screen.PrimaryScreen.Bounds;
        int h = s.Bottom - Screen.PrimaryScreen.WorkingArea.Bottom;
        if (h < 24) h = (int)(40 * k);
        MinimumSize = new Size(1, 1);
        Bounds = new Rectangle(s.Left, s.Bottom - h, s.Width, h);
        try { start = Image.FromFile(Path.Combine(dir, "start.png")); } catch { }
        timer.Tick += (o, e) => Poll();
        timer.Start();
        Poll();
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x8 | 0x80 | 0x08000000; return p; }
    }

    int StartWidth { get { return start == null ? (int)(100 * k) : Height * start.Width / start.Height; } }
    public Rectangle StartBounds { get { return new Rectangle(Left, Top, StartWidth, Height); } }

    static string Class(IntPtr h) { var s = new StringBuilder(128); Win32.GetClassName(h, s, 128); return s.ToString(); }

    void Poll()
    {
        Win32.RealTaskbar(false);
        var live = new List<IntPtr>();
        Win32.EnumWindows((h, l) =>
        {
            int ex = Win32.GetWindowLong(h, -20), owner, cloaked;
            if (!Win32.IsWindowVisible(h) || (ex & 0x80) != 0) return true;
            if (Win32.GetWindow(h, 4) != IntPtr.Zero && (ex & 0x40000) == 0) return true;
            Win32.GetWindowThreadProcessId(h, out owner);
            if (owner == pid || Win32.DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return true;
            var sb = new StringBuilder(256);
            if (Win32.GetWindowText(h, sb, 256) == 0 || Class(h) == "Progman") return true;
            titles[h] = sb.ToString();
            live.Add(h);
            return true;
        }, IntPtr.Zero);
        tasks.RemoveAll(h => !live.Contains(h));
        foreach (IntPtr h in live)
            if (!tasks.Contains(h)) tasks.Add(h);

        // поверх полноэкранных приложений панель не лезет
        IntPtr fg = Win32.GetForegroundWindow();
        Win32.RECT r;
        int fgPid;
        Win32.GetWindowThreadProcessId(fg, out fgPid);
        string c = Class(fg);
        Rectangle s = Screen.PrimaryScreen.Bounds;
        bool full = fgPid != pid && c != "Progman" && c != "WorkerW" && Win32.GetWindowRect(fg, out r)
                    && r.L <= s.Left && r.T <= s.Top && r.R >= s.Right && r.B >= s.Bottom;
        if (Visible == full && IsHandleCreated) Visible = !full;
        Invalidate();
    }

    Image IconOf(IntPtr h)
    {
        Image im;
        if (icons.TryGetValue(h, out im)) return im;
        try
        {
            IntPtr i;
            Win32.SendMessageTimeout(h, 0x7F, (IntPtr)2, IntPtr.Zero, 2, 100, out i);
            if (i == IntPtr.Zero) i = Win32.GetClassLongPtr(h, -34);
            if (i == IntPtr.Zero) i = Win32.GetClassLongPtr(h, -14);
            if (i != IntPtr.Zero) im = Icon.FromHandle(i).ToBitmap();
        }
        catch { }
        icons[h] = im;
        return im;
    }

    Rectangle Slot(int i)
    {
        int x = StartWidth + (int)(8 * k), room = Width - x - (int)(130 * k);
        int w = Math.Min((int)(170 * k), room / Math.Max(1, tasks.Count));
        return new Rectangle(x + i * w, (int)(4 * k), w - 3, Height - (int)(7 * k));
    }

    static void Band(Graphics g, int x, int y, int w, int h, int top, int bottom)
    {
        App.Fade(g, new Rectangle(x, y, w, h), Color.FromArgb(255, Color.FromArgb(top)), Color.FromArgb(255, Color.FromArgb(bottom)));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        int h = Height, a = h / 8;
        Band(g, 0, 0, Width, a, 0x1f2f86, 0x4990e6);
        Band(g, 0, a, Width, a, 0x4990e6, 0x245edb);
        Band(g, 0, a * 2, Width, h - a * 3, 0x245edb, 0x2863e0);
        Band(g, 0, h - a, Width, a, 0x2458d6, 0x1941a5);
        if (start != null) g.DrawImage(start, 0, 0, StartWidth, h);
        IntPtr fg = Win32.GetForegroundWindow();
        using (var f = new Font("Tahoma", 12 * k, GraphicsUnit.Pixel))
        using (var sf = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
        {
            for (int i = 0; i < tasks.Count; i++)
            {
                Rectangle r = Slot(i);
                bool on = tasks[i] == fg;
                Band(g, r.X, r.Y, r.Width, r.Height, on ? 0x1e52b7 : 0x5a9cf8, on ? 0x2a64cc : 0x3376e8);
                using (var p = new Pen(Color.FromArgb(40, 80, 180))) g.DrawRectangle(p, r);
                Image im = IconOf(tasks[i]);
                int s = (int)(16 * k), tx = r.X + (int)(6 * k);
                if (im != null) { g.DrawImage(im, tx, r.Y + (r.Height - s) / 2, s, s); tx += s + (int)(4 * k); }
                g.DrawString(titles[tasks[i]], f, Brushes.White, new RectangleF(tx, r.Y, r.Right - tx - 4, r.Height), sf);
            }
            int tray = Width - (int)(120 * k);
            Band(g, tray, 0, Width - tray, h / 6, 0x1878d0, 0x18bbf2);
            Band(g, tray, h / 6, Width - tray, h - h / 6, 0x1596e8, 0x0f7ad0);
            int owner;
            int thread = Win32.GetWindowThreadProcessId(fg, out owner);
            int lang = (int)((long)Win32.GetKeyboardLayout(thread) & 0xFFFF);
            string code = "EN";
            try { if (lang != 0) code = new System.Globalization.CultureInfo(lang).TwoLetterISOLanguageName.ToUpper(); } catch { }
            g.DrawString(code, f, Brushes.White, new RectangleF(tray + 14 * k, 0, 40 * k, h), sf);
            g.DrawString(DateTime.Now.ToString("HH:mm"), f, Brushes.White, new RectangleF(tray + 62 * k, 0, 55 * k, h), sf);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        if (e.X < StartWidth) { Toggle(); return; }
        for (int i = 0; i < tasks.Count; i++)
        {
            if (!Slot(i).Contains(e.Location)) continue;
            IntPtr h = tasks[i];
            if (Win32.IsIconic(h)) { Win32.ShowWindow(h, 9); Win32.SetForegroundWindow(h); }
            else if (Win32.GetForegroundWindow() == h) Win32.ShowWindow(h, 6);
            else Win32.SetForegroundWindow(h);
            return;
        }
    }

    public void Stop() { timer.Stop(); }
}

// Меню «Пуск» по разметке и цветам windows-css
class XpMenu : Form
{
    class Entry { public string Icon, Label, Target; public RectangleF R; public bool White; }
    readonly List<Entry> entries = new List<Entry>();
    readonly Dictionary<string, Image> icons = new Dictionary<string, Image>();
    readonly List<RectangleF> lines = new List<RectangleF>();
    public Action Quit;
    Entry hover;
    float k = 1;

    public XpMenu(string dir)
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        if (Directory.Exists(dir))
            foreach (string f in Directory.GetFiles(dir))
                try { icons[Path.GetFileNameWithoutExtension(f)] = Image.FromFile(f); } catch { }
        using (var g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;

        float y1 = Column(3, "ie|Internet|https://www.google.com;email|E-mail|mailto:;-;msn|MSN|https://www.msn.com;winPlayer|Windows Media Player|wmplayer;messenger|Windows Messenger|;calculator|Calculator|calc;notepad|Notepad|notepad;-;allprograms|All Programs|shell:AppsFolder");
        float y2 = Column(203, "documents|My Documents|shell:Personal;pictures|My Pictures|shell:My Pictures;musics|My Music|shell:My Music;computer|My Computer|shell:MyComputerFolder;-;github-logo|GitHub|https://github.com/slima2046;-;help|Help|https://support.microsoft.com;search|Search|search-ms:;run|Run...|shell:::{2559a1f3-21d7-11d4-bdaf-00c04f60b9f0}");
        float bottom = Math.Max(y1, y2) + 10;
        Add("logoff", "Log OFF", "!exit", 135, bottom + 10, 90, 29, true);
        Add("turnoff", "Turn OFF Computer", "!exit", 235, bottom + 10, 160, 29, true);
        ClientSize = new Size((int)(406 * k), (int)((bottom + 52) * k));
    }

    float Column(float x, string list)
    {
        float y = 73;
        foreach (string item in list.Split(new char[] { ';' }))
        {
            if (item == "-") { lines.Add(new RectangleF(x + 10, y, 180, 1)); y += 11; continue; }
            string[] p = item.Split(new char[] { '|' });
            Add(p[0], p[1], p[2], x + 10, y, 180, 29, false);
            y += 39;
        }
        return y - 10;
    }

    void Add(string icon, string label, string target, float x, float y, float w, float h, bool white)
    {
        entries.Add(new Entry { Icon = icon, Label = label, Target = target, R = new RectangleF(x, y, w, h), White = white });
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x8 | 0x80 | 0x08000000; return p; }
    }

    static SolidBrush Rgb(int c) { return new SolidBrush(Color.FromArgb(255, Color.FromArgb(c))); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.ScaleTransform(k, k);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        float h = ClientSize.Height / k, bottom = h - 52;
        g.FillRectangle(Rgb(0x225ad9), 0, 0, 406, h);
        g.FillRectangle(Brushes.White, 3, 63, 200, bottom - 63);
        g.FillRectangle(Rgb(0xd3e5fa), 203, 63, 200, bottom - 63);
        Image user;
        if (icons.TryGetValue("user", out user)) g.DrawImage(user, 8, 8, 50, 50);
        using (var p = new Pen(Color.White, 2)) g.DrawRectangle(p, 8, 8, 50, 50);
        using (var big = new Font("Tahoma", 24, FontStyle.Bold, GraphicsUnit.Pixel))
            g.DrawString("Windows User", big, Brushes.White, 68, 18);
        foreach (var line in lines) g.FillRectangle(Brushes.Silver, line);
        using (var f = new Font("Tahoma", 12.5f, GraphicsUnit.Pixel))
        using (var fb = new Font("Tahoma", 12.5f, FontStyle.Bold, GraphicsUnit.Pixel))
            foreach (var en in entries)
            {
                RectangleF r = en.R;
                if (en == hover) g.FillRectangle(Rgb(en.White ? 0x0000ff : 0x225ad9), r);
                Brush text = en == hover || en.White ? Brushes.White : Brushes.Black;
                bool all = en.Label == "All Programs";
                Image im;
                if (icons.TryGetValue(en.Icon, out im))
                    g.DrawImage(im, all ? r.X + 135 : r.X + 1, r.Y + 1, 27, 27);
                g.DrawString(en.Label, all ? fb : f, text, all ? r.X + 42 : r.X + 33, r.Y + 7);
            }
        using (var p = new Pen(Color.FromArgb(0, 85, 234), 3)) g.DrawRectangle(p, 1.5f, 1.5f, 403, h - 3);
    }

    Entry At(Point p) { return entries.Find(x => x.R.Contains(p.X / k, p.Y / k)); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        Entry n = At(e.Location);
        if (n != hover) { hover = n; Invalidate(); }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        Entry en = At(e.Location);
        if (en == null || e.Button != MouseButtons.Left || en.Target == "") return;
        Hide();
        if (en.Target == "!exit") { Quit(); return; }
        try
        {
            if (en.Target.StartsWith("shell:")) Process.Start("explorer.exe", en.Target);
            else Process.Start(en.Target);
        }
        catch { }
    }
}

class App : Form
{
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern int mciSendString(string c, StringBuilder r, int n, IntPtr h);

    const int Frames = 11;
    const double Loop = 0.371;
    static readonly string[] Titles = { "Pupue.exe", "Ding!", "TECO.wav", "Konata XP" };
    static readonly float[] Aspect = { .887f, .565f, .546f, .52f };
    static readonly Color Key = Color.FromArgb(255, 0, 255);
    static readonly string[] Cues = {
        "16|20|45|155|555|295|Диспетчер задач Windows|Pupue.exe — не отвечает|Проводник — работает|Pupue.exe — не отвечает|Снять задачу",
        "20|23|42|400|612|448|Timotei.gif||||",
        "32|36|60|780|560|260|Поиск|Найти файлы и папки|Имя файла: Pupue.exe|Найдено: 6 004 копии|Остановить",
        "52|55|42|400|612|448|Timotei.gif||||",
        "60|64|90|760|550|270|Очистка корзины|Удалить эти файлы?|В корзине: 1 024 объекта||Да",
        "80|84|90|500|550|270|Центр обеспечения безопасности|Обнаружена угроза|Konata.exe изменила экран|Доступ запрещён.|Блокировать",
        "84|87|42|400|612|448|Timotei.gif||||",
        "92|96|90|760|550|270|Свойства системы|Быстродействие|Загрузка процессора: 100 %|Свободная память: 0 МБ|Применить",
        "108|112|90|760|550|270|Свойства мыши|Скорость указателя|Медленно — Быстро|Указатель вышел из-под контроля.|Применить",
        "116|119|42|400|612|448|Timotei.gif||||",
        "124|128|95|808|545|290|Удаление Pupue|Не удаётся удалить Pupue.exe.|Файл занят программой Pupue.exe.||Повторить",
        "140|144|90|300|550|270|Очистка диска|Освобождение места|Удаление временных файлов...||Очистить",
        "148|151|42|400|612|448|Timotei.gif||||",
        "168|172|90|760|550|270|Проверка компьютера|Проверка диска C:|Угроз обнаружено: 1|Лечение не помогло: Pupue.exe|Прервать",
        "182|192|60|480|600|330|Завершение работы||||",
        "188|192|150|880|420|190|Konata XP|Осталось 3 секунды|||ОК" };

    readonly List<Item> items = new List<Item>();
    readonly Dictionary<string, Image> imgs = new Dictionary<string, Image>();
    readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 33 };
    readonly XpMenu menu;
    Desk desk;
    Bar bar;
    float dpi = 1;
    DateTime start;
    readonly List<Opened> opened = new List<Opened>();
    int nextItem, nextCue;
    const int MaxWindows = 60;
    const double TrackEnd = 191.2;
    Rectangle area;
    double t;
    int fr;
    float S;

    static string Local(string n) { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, n); }

    public App()
    {
        area = Screen.PrimaryScreen.WorkingArea; // панель задач не перекрываем
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        Bounds = area;
        BackColor = TransparencyKey = Key;
        DoubleBuffered = true;
        S = area.Height / 1280f * 1.2f;
        using (var r = new StreamReader(typeof(App).Assembly.GetManifestResourceStream("layout.txt")))
            for (string l; (l = r.ReadLine()) != null;)
            {
                string[] p = l.Split(new char[] { ' ' });
                items.Add(new Item { K = int.Parse(p[0]), X = int.Parse(p[1]), Y = int.Parse(p[2]), W = int.Parse(p[3]),
                                     B = int.Parse(p[4]) / 100.0, D = int.Parse(p[5]) / 100.0 });
            }
        Directory.CreateDirectory(Local("img"));
        foreach (string p in Directory.GetFiles(Local("img")))
            try { imgs[Path.GetFileNameWithoutExtension(p).ToLower()] = Image.FromFile(p); } catch { }
        menu = new XpMenu(Local("menu")) { Quit = Close };
        timer.Tick += Step;
        Shown += (s, e) => Begin();
    }

    protected override bool ShowWithoutActivation { get { return true; } }
    protected override CreateParams CreateParams
    {
        get { var p = base.CreateParams; p.ExStyle |= 0x8 | 0x80 | 0x08000000; return p; }
    }

    void Begin()
    {
        using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpi = g.DpiX / 96f;
        // сторож вернёт панель задач, даже если программу убьют через диспетчер
        try { Process.Start(Application.ExecutablePath, "/watch " + Process.GetCurrentProcess().Id); } catch { }
        desk = new Desk(Local("menu"), Img("wallpaper"), Img("f00"), dpi);
        desk.Show();
        desk.Attach();
        bar = new Bar(Local("menu"), dpi) { Toggle = ToggleMenu };
        bar.Show();
        // из хуков только ставим задачу в очередь, чтобы не тормозить ввод
        Hooks.Toggle = () => BeginInvoke((Action)ToggleMenu);
        Hooks.Escape = () => BeginInvoke((Action)Close);
        Hooks.Click = p => { if (menu.Visible && !menu.Bounds.Contains(p) && !bar.StartBounds.Contains(p)) BeginInvoke((Action)menu.Hide); };
        Hooks.Install();
        int code = mciSendString("open \"" + Local("music.mp3") + "\" type mpegvideo alias m", null, 0, IntPtr.Zero);
        if (code == 0) code = mciSendString("play m", null, 0, IntPtr.Zero);
        Log("запущено, код MCI " + code);
        start = DateTime.Now;
        timer.Start();
    }

    void ToggleMenu()
    {
        if (menu.Visible) { menu.Hide(); return; }
        menu.Location = new Point(bar.Left, bar.Top - menu.Height);
        menu.Show();
        menu.BringToFront();
    }

    Rectangle Map(int x, int y, int w, int h)
    {
        int W = area.Width, H = area.Height, pw = (int)(w * S), ph = (int)(h * S);
        int px = (int)((x + w / 2f) / 720 * W) - pw / 2, py = (int)((y + h / 2f) / 1280 * H) - ph / 2;
        return new Rectangle(Math.Max(0, Math.Min(W - pw, px)), Math.Max(0, Math.Min(H - ph, py)), pw, ph);
    }

    Rectangle Frame(Item it) { return Map(it.X, it.Y, it.W, (int)(it.W * Aspect[it.K])); }

    void Step(object s, EventArgs e)
    {
        var sb = new StringBuilder(32);
        int ms;
        t = (DateTime.Now - start).TotalSeconds;
        if (mciSendString("status m position", sb, 32, IntPtr.Zero) == 0 && int.TryParse(sb.ToString(), out ms) && ms > 0)
            t = ms / 1000.0;
        // кадры идут по своим часам, чтобы клип не замирал после конца трека
        desk.Faces = t < 8 ? 0 : (int)((t - 8) / 6) + 1;
        fr = (int)((DateTime.Now - start).TotalSeconds / Loop * Frames) % Frames;
        for (; nextItem < items.Count && items[nextItem].B <= t; nextItem++)
            Add(new Opened { K = items[nextItem].K, R = Frame(items[nextItem]) });
        for (; nextCue < Cues.Length; nextCue++)
        {
            string[] c = Cues[nextCue].Split(new char[] { '|' });
            if (int.Parse(c[0]) > t) break;
            Add(new Opened { Cue = c, R = Map(int.Parse(c[2]), int.Parse(c[3]), int.Parse(c[4]), int.Parse(c[5])) });
        }
        // выходим, когда трек кончился и ты закрыл всё сам
        if (t >= TrackEnd && opened.Count == 0) { Close(); return; }
        Invalidate();
    }

    void Add(Opened w)
    {
        // окно, открывшееся точно поверх такого же, заменяет его
        if (w.Cue == null)
            opened.RemoveAll(o => o.Cue == null && o.K == w.K && Math.Abs(o.R.X - w.R.X) < 10 && Math.Abs(o.R.Y - w.R.Y) < 10);
        opened.Add(w);
        if (opened.Count > MaxWindows)
        {
            int i = opened.FindIndex(o => o.Cue == null);
            if (i >= 0) opened.RemoveAt(i);
        }
    }

    Image Img(string n) { Image i; return imgs.TryGetValue(n, out i) ? i : null; }
    Image Clip { get { return Img("f" + fr.ToString("00")); } }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Key);
        g.InterpolationMode = InterpolationMode.Bilinear;
        foreach (Opened w in opened)
            if (w.Cue == null) g.DrawImageUnscaled(Sprite(w.K, w.R.Width / 4 * 4, w.R.Height / 4 * 4), w.R.X, w.R.Y);
            else Dialog(g, w.Cue);
    }

    // крестик закрывает только своё окно; в диалогах работает и кнопка внизу
    protected override void OnMouseDown(MouseEventArgs e)
    {
        for (int i = opened.Count - 1; i >= 0; i--)
        {
            Opened w = opened[i];
            if (!w.R.Contains(e.Location)) continue;
            var cross = new Rectangle(w.R.Right - (int)(36 * S), w.R.Y, (int)(36 * S), (int)(40 * S));
            var ok = new Rectangle(w.R.Right - (int)(203 * S), w.R.Bottom - (int)(55 * S), (int)(180 * S), (int)(38 * S));
            bool button = w.Cue != null && w.Cue[10] != "" && ok.Contains(e.Location);
            if (cross.Contains(e.Location) || button)
            {
                opened.RemoveAt(i);
                Invalidate();
            }
            return;
        }
    }

    public static void Cleanup()
    {
        Hooks.Remove();
        mciSendString("close m", null, 0, IntPtr.Zero);
        Win32.RealTaskbar(true);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        timer.Stop();
        if (bar != null) { bar.Stop(); bar.Close(); }
        if (desk != null) desk.Close();
        Cleanup();
    }

    static void Draw(Graphics g, Image im, Rectangle dst, int sx, int sy, int sw, int sh)
    {
        if (im == null) // без своих картинок показываем заглушку
        {
            g.FillRectangle(Brushes.LightYellow, dst);
            return;
        }
        // координаты вырезки заданы для кадра шириной 952
        float k = im.Width / 952f;
        g.DrawImage(im, dst, new RectangleF(sx * k, sy * k, sw * k, sh * k), GraphicsUnit.Pixel);
    }

    public static void Fade(Graphics g, Rectangle r, Color a, Color b)
    {
        for (int i = 0; i < r.Height; i++)
        {
            float q = i / (float)r.Height;
            using (var br = new SolidBrush(Color.FromArgb((int)(a.R + (b.R - a.R) * q), (int)(a.G + (b.G - a.G) * q), (int)(a.B + (b.B - a.B) * q))))
                g.FillRectangle(br, r.X, r.Y + i, r.Width, 1);
        }
    }

    void Txt(Graphics g, string s, float size, Brush b, float x, float y, bool bold)
    {
        using (var f = new Font("Verdana", Math.Max(6, size * S), bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel))
            g.DrawString(s, f, b, x, y);
    }

    void Button(Graphics g, Rectangle r, Color a, Color b, bool close)
    {
        Fade(g, r, a, b);
        using (var p = new Pen(Color.White, Math.Max(1, 2 * S))) g.DrawRectangle(p, r);
        int d = r.Width / 4;
        using (var p = new Pen(Color.White, Math.Max(2, 3 * S)))
            if (close)
            {
                g.DrawLine(p, r.X + d, r.Y + d, r.Right - d, r.Bottom - d);
                g.DrawLine(p, r.Right - d, r.Y + d, r.X + d, r.Bottom - d);
            }
            else g.DrawLine(p, r.X + d, r.Bottom - d, r.X + 2 * d + 2, r.Bottom - d);
    }

    Rectangle Chrome(Graphics g, Rectangle r, string title)
    {
        using (var br = new SolidBrush(Color.FromArgb(0, 25, 207))) g.FillRectangle(br, r);
        int b = Math.Max(2, (int)(3 * S)), th = (int)(34 * S), bs = (int)(27 * S);
        var bar = new Rectangle(r.X + b, r.Y + b, r.Width - 2 * b, th);
        Fade(g, new Rectangle(bar.X, bar.Y, bar.Width, th / 4), Color.FromArgb(60, 145, 255), Color.FromArgb(2, 90, 238));
        Fade(g, new Rectangle(bar.X, bar.Y + th / 4, bar.Width, th - th / 4), Color.FromArgb(2, 88, 232), Color.FromArgb(3, 100, 250));
        Txt(g, title, 19, Brushes.White, r.X + 6 * S, r.Y + 8 * S, true);
        var c = new Rectangle(r.Right - b - bs - (int)(3 * S), r.Y + b + (th - bs) / 2, bs, bs);
        Button(g, c, Color.FromArgb(240, 140, 110), Color.FromArgb(195, 55, 25), true);
        c.X -= bs + (int)(5 * S);
        Button(g, c, Color.FromArgb(110, 160, 255), Color.FromArgb(25, 80, 215), false);
        return new Rectangle(r.X + b, r.Y + b + th, r.Width - 2 * b, r.Height - 2 * b - th);
    }

    Bitmap Sprite(int k, int w, int h)
    {
        string key = k + ":" + w + ":" + fr;
        Bitmap bmp;
        if (cache.TryGetValue(key, out bmp)) return bmp;
        bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBilinear;
            Rectangle body = Chrome(g, new Rectangle(0, 0, w - 1, h - 1), Titles[k]);
            Image custom = k == 3 ? Img("sleep") : null;
            if (custom != null) g.DrawImage(custom, body);
            else if (k == 0 || k == 3) Draw(g, Clip, body, 197, 13, 566, 460);
            else
            {
                Image wp = Img("wallpaper");
                if (wp != null) g.DrawImage(wp, body);
                Image cut = Img("k" + fr.ToString("00"));
                if (cut != null)
                {
                    float z = body.Width * (k == 1 ? .27f : .3f) / 180f, cx = k == 1 ? .79f : .65f;
                    g.SetClip(body);
                    g.DrawImage(cut, body.X + body.Width * cx - 480 * z, body.Y + body.Height * .55f - 296 * z, 952 * z, 539 * z);
                    g.ResetClip();
                }
                var ic = new Rectangle(body.X + (int)(body.Width * .2f), body.Y + (int)(body.Height * .22f), (int)(body.Width * .11f), (int)(body.Width * .11f));
                if (k == 2) ic = new Rectangle(body.X + (int)(body.Width * .2f), body.Y + (int)(body.Height * .28f), (int)(58 * S), (int)(58 * S));
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillEllipse(k == 1 ? Brushes.White : Brushes.Red, ic);
                if (k == 1) Txt(g, "i", 30, Brushes.Blue, ic.X + ic.Width * .27f, ic.Y + 2 * S, true);
                else Txt(g, "✕", 34, Brushes.White, ic.X + ic.Width * .12f, ic.Y + ic.Height * .14f, true);
            }
        }
        cache[key] = bmp;
        return bmp;
    }

    void Dialog(Graphics g, string[] c)
    {
        Rectangle r = Map(int.Parse(c[2]), int.Parse(c[3]), int.Parse(c[4]), int.Parse(c[5]));
        Rectangle body = Chrome(g, r, c[6]);
        Image custom = Img(c[6] == "Timotei.gif" ? "timotei" : c[6] == "Завершение работы" ? "shutdown" : "-");
        if (c[6] == "Timotei.gif" || c[6] == "Завершение работы")
        {
            if (custom != null) g.DrawImage(custom, body);
            else Draw(g, Clip, body, 260, 60, 440, 340);
            return;
        }
        using (var br = new SolidBrush(Color.FromArgb(236, 233, 216))) g.FillRectangle(br, body);
        Txt(g, c[7], 24, Brushes.Navy, body.X + 18 * S, body.Y + 18 * S, true);
        Txt(g, c[8], 19, Brushes.Black, body.X + 18 * S, body.Y + 68 * S, false);
        var bar = new Rectangle(body.X + (int)(18 * S), body.Y + (int)(105 * S), body.Width - (int)(36 * S), (int)(22 * S));
        g.FillRectangle(Brushes.White, bar);
        g.DrawRectangle(Pens.Gray, bar);
        for (int x = 3; x < (int)(t * 120) % bar.Width - 8; x += 11) g.FillRectangle(Brushes.LimeGreen, bar.X + x, bar.Y + 3, 8, bar.Height - 5);
        Txt(g, c[9], 19, Brushes.Firebrick, body.X + 18 * S, body.Y + 145 * S, true);
        var ok = new Rectangle(body.Right - (int)(200 * S), body.Bottom - (int)(52 * S), (int)(180 * S), (int)(38 * S));
        g.FillRectangle(Brushes.WhiteSmoke, ok);
        g.DrawRectangle(Pens.Navy, ok);
        Txt(g, c[10], 19, Brushes.Black, ok.X + 14 * S, ok.Y + 7 * S, false);
    }

    static void Log(string s)
    {
        string line = DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + Environment.NewLine;
        try { File.AppendAllText(Local("log.txt"), line); }
        catch { try { File.AppendAllText(Path.Combine(Path.GetTempPath(), "pupue_log.txt"), line); } catch { } }
    }

    static bool failed;
    static void Fail(object ex)
    {
        if (failed) return;
        failed = true;
        Log("ОШИБКА: " + ex);
        Cleanup();
        MessageBox.Show(ex.ToString(), "Pupue: ошибка");
        Environment.Exit(1);
    }

    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    [STAThread]
    static void Main(string[] args)
    {
        SetProcessDPIAware();
        if (args.Length > 0 && args[0] == "/restore") { Win32.RealTaskbar(true); return; }
        if (args.Length > 1 && args[0] == "/watch")
        {
            try { Process.GetProcessById(int.Parse(args[1])).WaitForExit(); } catch { }
            Win32.RealTaskbar(true);
            return;
        }
        bool first;
        using (var one = new Mutex(true, "PupueXP", out first))
        {
            if (!first) return;
            Log("запуск");
            Application.ThreadException += (s, e) => Fail(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Fail(e.ExceptionObject);
            try { Application.Run(new App()); }
            catch (Exception ex) { Fail(ex); }
        }
    }
}
