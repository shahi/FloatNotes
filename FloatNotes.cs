// FloatNotes 2 - always-on-top script editor with proper Bangla rendering
//
// Every note is one .rtf file in Documents\FloatNotes. Older versions of each note are kept in
// Documents\FloatNotes\Backups\<note name>\. Settings live in Documents\FloatNotes\settings.ini.
//
// Shortcuts
//   Ctrl+Alt+N (global) show / hide        Ctrl+N new note          F2 rename note
//   Ctrl+L note list                       Ctrl+F find              Ctrl+H replace      F3 next match
//   Ctrl+B / I / U                         Ctrl+1 heading           Ctrl+Shift+H highlight
//   Ctrl+Shift+L bullets                   Ctrl+Shift+N numbers     Ctrl+= / Ctrl+- text size
//   Ctrl+P teleprompter                    Ctrl+T always on top     Ctrl+[ / Ctrl+] transparency
//   Ctrl+S save now                        Ctrl+Shift+S save a copy Ctrl+O import a file

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

// ---------------------------------------------------------------- theme
class Theme
{
    public Color Bg, Panel, Fg, Dim, Hover, Line, Accent, Selected;
    public bool IsDark;

    public static readonly Theme Dark = new Theme
    {
        IsDark = true, Bg = Color.FromArgb(27, 27, 31), Panel = Color.FromArgb(36, 36, 41), Fg = Color.FromArgb(232, 232, 236),
        Dim = Color.FromArgb(150, 150, 160), Hover = Color.FromArgb(54, 54, 62), Line = Color.FromArgb(54, 54, 60),
        Accent = Color.FromArgb(124, 58, 237), Selected = Color.FromArgb(62, 50, 92)
    };
    public static readonly Theme Light = new Theme
    {
        IsDark = false, Bg = Color.FromArgb(254, 253, 251), Panel = Color.FromArgb(243, 242, 239), Fg = Color.FromArgb(32, 33, 38),
        Dim = Color.FromArgb(105, 105, 115), Hover = Color.FromArgb(226, 225, 221), Line = Color.FromArgb(222, 220, 215),
        Accent = Color.FromArgb(124, 58, 237), Selected = Color.FromArgb(228, 218, 250)
    };
    public static Theme T = Dark;
}

// ---------------------------------------------------------------- language
// The interface is English by default. Bangla is chosen from the menu and kept in settings.ini.
static class L
{
    public static bool Bangla;
    public static string T(string en, string bn) { return Bangla ? bn : en; }
}

// ---------------------------------------------------------------- number, date and Bangla helpers
static class Bn
{
    static readonly string[] Months = { "জানুয়ারি", "ফেব্রুয়ারি", "মার্চ", "এপ্রিল", "মে", "জুন", "জুলাই", "আগস্ট", "সেপ্টেম্বর", "অক্টোবর", "নভেম্বর", "ডিসেম্বর" };

    public static string Num(object v)
    {
        if (!L.Bangla) return Convert.ToString(v, CultureInfo.InvariantCulture);
        var sb = new StringBuilder();
        foreach (char c in Convert.ToString(v, CultureInfo.InvariantCulture)) sb.Append(c >= '0' && c <= '9' ? (char)(0x09E6 + c - '0') : c);
        return sb.ToString();
    }

    public static string When(DateTime t)
    {
        if (!L.Bangla)
        {
            var en = CultureInfo.InvariantCulture;
            string d = t.Date == DateTime.Today ? "Today" : t.Date == DateTime.Today.AddDays(-1) ? "Yesterday" : t.ToString("d MMM", en);
            return d + ", " + t.ToString("h:mm tt", en);
        }
        string part = t.Hour < 4 ? "রাত" : t.Hour < 6 ? "ভোর" : t.Hour < 12 ? "সকাল" : t.Hour < 15 ? "দুপুর" : t.Hour < 18 ? "বিকাল" : t.Hour < 20 ? "সন্ধ্যা" : "রাত";
        int h = t.Hour % 12; if (h == 0) h = 12;
        string day = t.Date == DateTime.Today ? "আজ" : t.Date == DateTime.Today.AddDays(-1) ? "গতকাল" : Num(t.Day) + " " + Months[t.Month - 1];
        return day + ", " + part + " " + Num(h) + ":" + Num(t.Minute.ToString("00"));
    }

    public static string Duration(int words, int wpm)
    {
        int s = (int)Math.Round(words * 60.0 / wpm);
        if (!L.Bangla) return s < 60 ? s + " sec" : s / 60 + " min" + (s % 60 > 0 ? " " + s % 60 + " sec" : "");
        if (s < 60) return Num(s) + " সেকেন্ড";
        return Num(s / 60) + " মিনিট" + (s % 60 > 0 ? " " + Num(s % 60) + " সেকেন্ড" : "");
    }

    public static int Words(string text)
    {
        int n = 0;
        foreach (var w in text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)) if (w.Any(char.IsLetterOrDigit)) n++;
        return n;
    }

    // The same Bangla letter can be typed as one code point or two (য়, ড়, ঢ়, ো, ৌ). Match both spellings.
    public static Regex FindPattern(string q)
    {
        string[,] twins = { { "\u09DF", "\u09AF\u09BC" }, { "\u09DC", "\u09A1\u09BC" }, { "\u09DD", "\u09A2\u09BC" }, { "\u09CB", "\u09C7\u09BE" }, { "\u09CC", "\u09C7\u09D7" } };
        for (int i = 0; i < 5; i++) q = q.Replace(twins[i, 0], twins[i, 1]);
        q = Regex.Escape(q);
        for (int i = 0; i < 5; i++) q = q.Replace(twins[i, 1], "(?:" + twins[i, 0] + "|" + twins[i, 1] + ")");
        return new Regex(q, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }
}

// ---------------------------------------------------------------- native
static class Native
{
    [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint mods, uint vk);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string s);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref CHARFORMAT2 l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref PARAFORMAT2 l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr h, string app, string id);
    [DllImport("uxtheme.dll", EntryPoint = "#135")] static extern int SetPreferredAppMode(int mode);

    public const int WM_SETREDRAW = 0x0B, WM_HOTKEY = 0x312, EM_REPLACESEL = 0xC2, EM_GETCHARFORMAT = 0x43A, EM_SETCHARFORMAT = 0x444,
                     EM_GETPARAFORMAT = 0x43D, EM_SETPARAFORMAT = 0x447, EM_SETFONTSIZE = 0x4DF;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct CHARFORMAT2
    {
        public int cbSize; public uint dwMask; public uint dwEffects; public int yHeight; public int yOffset;
        public int crTextColor; public byte bCharSet; public byte bPitchAndFamily;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szFaceName;
        public short wWeight; public short sSpacing; public int crBackColor; public int lcid; public int dwReserved;
        public short sStyle; public short wKerning; public byte bUnderlineType; public byte bAnimation; public byte bRevAuthor; public byte bUnderlineColor;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct PARAFORMAT2
    {
        public int cbSize; public int dwMask; public short wNumbering; public short wEffects;
        public int dxStartIndent; public int dxRightIndent; public int dxOffset; public short wAlignment;
        public short cTabCount; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public int[] rgxTabs;
        public int dySpaceBefore; public int dySpaceAfter; public int dyLineSpacing; public short sStyle;
        public byte bLineSpacingRule; public byte bOutlineLevel; public short wShadingWeight; public short wShadingStyle;
        public short wNumberingStart; public short wNumberingStyle; public short wNumberingTab;
        public short wBorderSpace; public short wBorderWidth; public short wBorders;
    }

    public static void AllowDarkControls() { try { SetPreferredAppMode(1); } catch { } }

    public static void ThemeWindow(IntPtr h, Theme t)
    {
        try
        {
            int dark = t.IsDark ? 1 : 0, caption = ColorTranslator.ToWin32(t.Panel);
            DwmSetWindowAttribute(h, 20, ref dark, 4);
            DwmSetWindowAttribute(h, 35, ref caption, 4);
        }
        catch { }
    }

    public static void ThemeScrollbars(Control c, Theme t)
    {
        try { SetWindowTheme(c.Handle, t.IsDark ? "DarkMode_Explorer" : "Explorer", null); } catch { }
    }
}

// RichTextBox on top of RichEdit 4.1 (msftedit.dll): best complex-script (Bangla) shaping
class RichBox : RichTextBox
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string name);
    static readonly bool loaded = LoadLibrary("msftedit.dll") != IntPtr.Zero;
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; if (loaded) cp.ClassName = "RICHEDIT50W"; return cp; }
    }

    int frozen;
    public void Freeze() { if (frozen++ == 0) Native.SendMessage(Handle, Native.WM_SETREDRAW, IntPtr.Zero, IntPtr.Zero); }
    public void Thaw() { if (--frozen == 0) { Native.SendMessage(Handle, Native.WM_SETREDRAW, (IntPtr)1, IntPtr.Zero); Invalidate(); } }

    // inserts with the formatting at the caret, and can be undone
    public void InsertPlain(string s) { Native.SendMessage(Handle, Native.EM_REPLACESEL, (IntPtr)1, s); }
}

// ---------------------------------------------------------------- small controls
class IconButton : Control
{
    public string Glyph;            // Segoe MDL2 Assets character
    public string Label;            // or plain text
    public bool NumberIcon;         // or the hand-drawn 1-2-3 list icon
    public Color? Stripe;           // colour bar under the icon (highlighter)
    bool isChecked, hover;
    public bool Checked { get { return isChecked; } set { if (isChecked != value) { isChecked = value; Invalidate(); } } }

    public IconButton()
    {
        SetStyle(ControlStyles.Selectable, false);     // never steals the caret from the editor
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.StandardDoubleClick, false);
        Cursor = Cursors.Hand;
    }
    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var t = Theme.T; var g = e.Graphics;
        g.Clear(Parent == null ? t.Panel : Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(1, 1, Width - 3, Height - 3);
        if (isChecked || hover)
            using (var p = Ui.Round(r, Height / 5)) using (var b = new SolidBrush(isChecked ? t.Accent : t.Hover)) g.FillPath(b, p);
        Color ink = isChecked ? Color.White : t.Fg;
        const TextFormatFlags mid = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        if (NumberIcon)
        {
            float u = Height / 30f;
            using (var f = new Font("Segoe UI", 6.2f * u, FontStyle.Bold, GraphicsUnit.Pixel)) using (var pen = new Pen(ink, 1.4f * u)) using (var br = new SolidBrush(ink))
                for (int i = 0; i < 3; i++)
                {
                    float y = Height / 2f + (i - 1) * 6f * u, x = Width / 2f - 8f * u;
                    g.DrawString((i + 1).ToString(), f, br, x - 1.5f * u, y - 4.6f * u);
                    g.DrawLine(pen, x + 6f * u, y, x + 16f * u, y);
                }
        }
        else if (Glyph != null) using (var f = new Font("Segoe MDL2 Assets", 10.5f)) TextRenderer.DrawText(g, Glyph, f, ClientRectangle, ink, mid);
        else TextRenderer.DrawText(g, Label, Font, ClientRectangle, ink, mid);
        if (Stripe != null) using (var b = new SolidBrush(Stripe.Value)) g.FillRectangle(b, Width / 2 - Width / 4, Height - Height / 6 - 1, Width / 2, Height / 10);
    }
}

static class Ui
{
    public static float Scale = 1f;
    public static int S(double v) { return (int)Math.Round(v * Scale); }

    public static GraphicsPath Round(Rectangle r, int rad)
    {
        var p = new GraphicsPath(); int d = Math.Max(2, rad * 2);
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    public static ContextMenuStrip Menu()
    {
        return new ContextMenuStrip { Font = new Font("Nirmala UI", 10f), Renderer = new MenuRenderer(), BackColor = Theme.T.Panel, ForeColor = Theme.T.Fg };
    }

    public static Button Button(string text, bool primary, EventHandler click)
    {
        var t = Theme.T;
        var b = new Button
        {
            Text = text, FlatStyle = FlatStyle.Flat, Font = new Font("Nirmala UI", 9.5f), AutoSize = true, Height = S(30), Padding = new Padding(S(6), 0, S(6), 0),
            BackColor = primary ? t.Accent : t.Hover, ForeColor = primary ? Color.White : t.Fg, UseVisualStyleBackColor = false
        };
        b.FlatAppearance.BorderSize = 0;
        if (click != null) b.Click += click;
        return b;
    }

    // One-line text question. Returns null when cancelled.
    public static string Ask(Form owner, string title, string value)
    {
        var t = Theme.T;
        using (var f = new Form { Text = title, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, StartPosition = FormStartPosition.CenterParent, TopMost = owner.TopMost, BackColor = t.Bg, ForeColor = t.Fg, ClientSize = new Size(S(340), S(104)) })
        {
            var box = new TextBox { Text = value, Font = new Font("Nirmala UI", 12f), BackColor = t.Panel, ForeColor = t.Fg, BorderStyle = BorderStyle.FixedSingle, Location = new Point(S(14), S(14)), Width = S(312) };
            var ok = Button(L.T("OK", "ঠিক আছে"), true, null); ok.DialogResult = DialogResult.OK;
            var no = Button(L.T("Cancel", "বাতিল"), false, null); no.DialogResult = DialogResult.Cancel;
            f.Controls.AddRange(new Control[] { box, ok, no });
            ok.Location = new Point(f.ClientSize.Width - S(14) - ok.PreferredSize.Width, S(60));
            no.Location = new Point(ok.Left - S(8) - no.PreferredSize.Width, S(60));
            f.AcceptButton = ok; f.CancelButton = no;
            f.HandleCreated += delegate { Native.ThemeWindow(f.Handle, t); };
            f.Shown += delegate { box.SelectAll(); box.Focus(); };
            return f.ShowDialog(owner) == DialogResult.OK ? box.Text.Trim() : null;
        }
    }

    class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.T.Panel; } }
        public override Color ImageMarginGradientBegin { get { return Theme.T.Panel; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.T.Panel; } }
        public override Color ImageMarginGradientEnd { get { return Theme.T.Panel; } }
        public override Color MenuBorder { get { return Theme.T.Line; } }
        public override Color MenuItemBorder { get { return Theme.T.Hover; } }
        public override Color MenuItemSelected { get { return Theme.T.Hover; } }
        public override Color SeparatorDark { get { return Theme.T.Line; } }
        public override Color SeparatorLight { get { return Theme.T.Panel; } }
        public override Color CheckBackground { get { return Theme.T.Accent; } }
        public override Color CheckSelectedBackground { get { return Theme.T.Accent; } }
        public override Color ButtonSelectedBorder { get { return Theme.T.Accent; } }
    }
    class MenuRenderer : ToolStripProfessionalRenderer
    {
        public MenuRenderer() : base(new MenuColors()) { }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) { e.TextColor = Theme.T.Fg; base.OnRenderItemText(e); }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) { e.ArrowColor = Theme.T.Fg; base.OnRenderArrow(e); }
    }
}

// ---------------------------------------------------------------- teleprompter
class Prompter : Form
{
    readonly string text; readonly int words;
    public int Wpm; public float FontPx;
    List<string> lines = new List<string>();
    int lineH; double pos; bool playing; double countdown = 3;
    readonly Stopwatch clock = Stopwatch.StartNew(); double last;
    readonly Timer tick = new Timer { Interval = 15 };
    Font font;
    const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;

    public Prompter(string text, int wpm, float fontPx, Rectangle screen)
    {
        this.text = text.Replace("\r", "").Trim(); words = Math.Max(1, Bn.Words(text)); Wpm = wpm; FontPx = fontPx;
        Text = L.T("Teleprompter", "টেলিপ্রম্পটার"); FormBorderStyle = FormBorderStyle.None; StartPosition = FormStartPosition.Manual; Bounds = screen;
        TopMost = true; BackColor = Color.Black; DoubleBuffered = true; KeyPreview = true;
        SetStyle(ControlStyles.ResizeRedraw, true);
        tick.Tick += delegate { Step(); };
        Reflow(); playing = true; tick.Start();
    }

    double TotalHeight { get { return Math.Max(1, lines.Count * lineH); } }
    double PxPerSecond { get { return TotalHeight / (words * 60.0 / Wpm); } }

    void Reflow()
    {
        double part = pos / TotalHeight;
        if (font != null) font.Dispose();
        font = new Font("Nirmala UI", FontPx, FontStyle.Regular, GraphicsUnit.Pixel);
        lineH = (int)(FontPx * 1.6);
        int max = (int)(Width * 0.80); var big = new Size(int.MaxValue, int.MaxValue);
        lines = new List<string>();
        using (var g = CreateGraphics())
            foreach (var para in text.Split('\n', '\v'))
            {
                string cur = "";
                foreach (var w in para.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string next = cur == "" ? w : cur + " " + w;
                    if (cur != "" && TextRenderer.MeasureText(g, next, font, big, Flags).Width > max) { lines.Add(cur); cur = w; }
                    else cur = next;
                }
                lines.Add(cur);
            }
        pos = part * TotalHeight;
        Invalidate();
    }

    void Step()
    {
        double now = clock.Elapsed.TotalSeconds, dt = Math.Min(0.1, now - last); last = now;
        if (!playing) return;
        if (countdown > 0) { countdown -= dt; Invalidate(); return; }
        pos += PxPerSecond * dt;
        if (pos >= TotalHeight) { pos = TotalHeight; playing = false; }
        Invalidate();
    }

    public void Seek(double part) { countdown = 0; pos = Math.Max(0, Math.Min(1, part)) * TotalHeight; playing = false; Invalidate(); }
    void Shift(double px) { pos = Math.Max(0, Math.Min(TotalHeight, pos + px)); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics; int guide = (int)(Height * 0.34), x = Width / 10;
        for (int i = 0; i < lines.Count; i++)
        {
            int y = (int)Math.Round(guide + i * lineH - pos);
            if (y > Height || y + lineH < 0) continue;
            TextRenderer.DrawText(g, lines[i], font, new Point(x, y), y + lineH <= guide ? Color.FromArgb(95, 95, 95) : Color.White, Color.Black, Flags);
        }
        using (var b = new SolidBrush(Theme.T.Accent))
        {
            int s = lineH / 5, cy = guide + lineH / 2;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillPolygon(b, new[] { new Point(x / 2, cy - s), new Point(x / 2 + (int)(s * 1.6), cy), new Point(x / 2, cy + s) });
        }
        int barH = Ui.S(34); var bar = new Rectangle(0, Height - barH, Width, barH);
        g.FillRectangle(Brushes.Black, bar);
        using (var b = new SolidBrush(Theme.T.Accent)) g.FillRectangle(b, 0, Height - barH, (int)(Width * pos / TotalHeight), Math.Max(2, Ui.S(2)));
        int left = (int)Math.Round((TotalHeight - pos) / PxPerSecond);
        string info = (playing ? "" : L.T("Paused   |   ", "থেমে আছে   |   ")) + L.T("Left ", "বাকি ") + Bn.Num(left / 60) + ":" + Bn.Num((left % 60).ToString("00")) + L.T("   |   Speed ", "   |   গতি ") + Bn.Num(Wpm) +
                      L.T(" words/min   |   Space pause/play    ↑ ↓ speed    ← → back/forward    + − text size    Home restart    Esc close", " শব্দ/মিনিট   |   Space থামা/চলা    ↑ ↓ গতি    ← → আগে/পরে    + − অক্ষর    Home শুরু    Esc বন্ধ");
        using (var f = new Font("Nirmala UI", 10f)) TextRenderer.DrawText(g, info, f, bar, Color.FromArgb(150, 150, 150), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        if (countdown > 0)
            using (var f = new Font("Nirmala UI", Height / 5f, FontStyle.Bold, GraphicsUnit.Pixel))
                TextRenderer.DrawText(g, Bn.Num((int)Math.Ceiling(countdown)), f, new Rectangle(Width / 2, Height / 2, Width / 2, Height / 2 - barH), Theme.T.Accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    protected override bool ProcessCmdKey(ref Message m, Keys k)
    {
        switch (k & Keys.KeyCode)
        {
            case Keys.Escape: Close(); return true;
            case Keys.Space: if (pos >= TotalHeight) pos = 0; playing = !playing; countdown = 0; Invalidate(); return true;
            case Keys.Up: Wpm = Math.Min(300, Wpm + 5); Invalidate(); return true;
            case Keys.Down: Wpm = Math.Max(40, Wpm - 5); Invalidate(); return true;
            case Keys.Left: Shift(-lineH); return true;
            case Keys.Right: Shift(lineH); return true;
            case Keys.Home: pos = 0; countdown = 3; playing = true; Invalidate(); return true;
            case Keys.Oemplus: case Keys.Add: FontPx = Math.Min(200, FontPx + 6); Reflow(); return true;
            case Keys.OemMinus: case Keys.Subtract: FontPx = Math.Max(24, FontPx - 6); Reflow(); return true;
        }
        return base.ProcessCmdKey(ref m, k);
    }
    protected override void OnMouseWheel(MouseEventArgs e) { Shift(-e.Delta / 120.0 * lineH); base.OnMouseWheel(e); }
    protected override void Dispose(bool d) { if (d) { tick.Dispose(); if (font != null) font.Dispose(); } base.Dispose(d); }
}

// ---------------------------------------------------------------- main window
partial class FloatNotes : Form
{
    const string FontName = "Nirmala UI";
    const int BodyPt = 14, HeadPt = 21, HOTKEY_ID = 1;
    const uint CFM_BOLD = 1, CFM_ITALIC = 2, CFM_UNDERLINE = 4, CFM_BACKCOLOR = 0x04000000, CFM_FACE = 0x20000000, CFM_COLOR = 0x40000000, CFM_SIZE = 0x80000000;
    const int SCF_DEFAULT = 0, SCF_SELECTION = 1, SCF_ALL = 4;
    const short PFN_BULLET = 1, PFN_ARABIC = 2;
    static readonly int ShowMsg = Native.RegisterWindowMessage("FloatNotes.Show");
    static readonly Color HiInk = Color.FromArgb(20, 20, 21);      // text on a highlight stays dark in both themes
    static readonly Color[] HiColors = { Color.FromArgb(255, 224, 102), Color.FromArgb(150, 208, 255), Color.FromArgb(165, 230, 170), Color.FromArgb(255, 182, 206) };
    static string[] HiNames { get { return new[] { L.T("Yellow (to fix)", "হলুদ (ঠিক করতে হবে)"), L.T("Blue (footage here)", "নীল (ফুটেজ বসবে)"), L.T("Green", "সবুজ"), L.T("Pink", "গোলাপি") }; } }

    readonly string dir, backupDir, settingsFile;
    readonly Dictionary<string, string> cfg = new Dictionary<string, string>();
    readonly Dictionary<string, DateTime> lastSnap = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

    RichBox box = new RichBox();
    Panel pad = new Panel(), bar = new Panel(), side = new Panel(), find = new Panel();
    FlowLayoutPanel barLeft = new FlowLayoutPanel(), barRight = new FlowLayoutPanel();
    ListBox list = new ListBox();
    IconButton bList, bBold, bItalic, bUnder, bHead, bBullet, bNumber, bHi, bFind, bPrompt, bMore, bPin, bNew;
    TextBox findBox = new TextBox(), replBox = new TextBox();
    Label findInfo = new Label(), status = new Label(), saveInfo = new Label();
    List<Button> findButtons = new List<Button>();
    ToolTip tips = new ToolTip();
    Timer autosave = new Timer { Interval = 1500 }, recount = new Timer { Interval = 250 };

    string current;                 // path of the open note
    int savedLength;                // text length at last save, to spot big deletions
    bool dirty, loading, listBusy, saveFailed;
    int wpm = 130, hiIndex = 0; float zoom = 1f, promptPx = 64;

    public FloatNotes(string dataDir)
    {
        dir = dataDir; backupDir = Path.Combine(dir, "Backups"); settingsFile = Path.Combine(dir, "settings.ini");
        Directory.CreateDirectory(dir);
        using (var g = CreateGraphics()) Ui.Scale = g.DpiX / 96f;
        LoadSettings();
        BuildUi();
        ApplyTheme();
        RefreshList();
        OpenFirstNote();
    }

    // ================= settings
    string Cfg(string k, string def) { string v; return cfg.TryGetValue(k, out v) ? v : def; }
    int CfgInt(string k, int def) { int v; return int.TryParse(Cfg(k, ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : def; }

    void LoadSettings()
    {
        try
        {
            if (File.Exists(settingsFile))
                foreach (var l in File.ReadAllLines(settingsFile, Encoding.UTF8)) { int i = l.IndexOf('='); if (i > 0) cfg[l.Substring(0, i)] = l.Substring(i + 1); }
        }
        catch { }
        Theme.T = Cfg("theme", "dark") == "light" ? Theme.Light : Theme.Dark;
        L.Bangla = Cfg("lang", "en") == "bn";
        wpm = Math.Max(40, Math.Min(300, CfgInt("wpm", 130)));
        zoom = Math.Max(0.6f, Math.Min(3f, CfgInt("zoom", 100) / 100f));
        promptPx = Math.Max(24, Math.Min(200, CfgInt("promptPx", Ui.S(56))));
        hiIndex = Math.Max(0, Math.Min(3, CfgInt("highlight", 0)));
    }

    void SaveSettings()
    {
        var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        cfg["x"] = b.X.ToString(); cfg["y"] = b.Y.ToString(); cfg["w"] = b.Width.ToString(); cfg["h"] = b.Height.ToString();
        cfg["max"] = WindowState == FormWindowState.Maximized ? "1" : "0";
        cfg["theme"] = Theme.T.IsDark ? "dark" : "light"; cfg["lang"] = L.Bangla ? "bn" : "en"; cfg["wpm"] = wpm.ToString(); cfg["zoom"] = ((int)Math.Round(zoom * 100)).ToString();
        cfg["promptPx"] = ((int)promptPx).ToString(); cfg["highlight"] = hiIndex.ToString(); cfg["sidebar"] = side.Visible ? "1" : "0";
        cfg["top"] = TopMost ? "1" : "0"; cfg["opacity"] = ((int)Math.Round(Opacity * 100)).ToString(); cfg["last"] = current == null ? "" : Path.GetFileName(current);
        try { File.WriteAllLines(settingsFile, cfg.Select(p => p.Key + "=" + p.Value).ToArray(), new UTF8Encoding(false)); } catch { }
    }

    // ================= layout
    void BuildUi()
    {
        Text = "FloatNotes";
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        KeyPreview = true;
        MinimumSize = new Size(Ui.S(500), Ui.S(320));
        StartPosition = FormStartPosition.Manual;
        var wa = Screen.PrimaryScreen.WorkingArea;
        var def = new Rectangle(wa.Right - Ui.S(540), wa.Top + Ui.S(50), Ui.S(520), Ui.S(600));
        var want = new Rectangle(CfgInt("x", def.X), CfgInt("y", def.Y), CfgInt("w", def.Width), CfgInt("h", def.Height));
        // only reuse the old place if its title bar is still reachable on some screen
        var grip = new Rectangle(want.X + Ui.S(40), want.Y, Math.Max(1, want.Width - Ui.S(80)), Ui.S(30));
        bool ok = Screen.AllScreens.Any(s => { var i = Rectangle.Intersect(s.WorkingArea, grip); return i.Width >= Ui.S(100) && i.Height >= Ui.S(15); });
        Bounds = ok ? want : def;
        if (Cfg("max", "0") == "1") WindowState = FormWindowState.Maximized;
        TopMost = Cfg("top", "1") == "1";
        Opacity = Math.Max(30, Math.Min(100, CfgInt("opacity", 100))) / 100.0;

        // toolbar
        bar.Dock = DockStyle.Top; bar.Height = Ui.S(40); bar.Padding = new Padding(Ui.S(6), Ui.S(5), Ui.S(6), Ui.S(5));
        foreach (var f in new[] { barLeft, barRight }) { f.WrapContents = false; f.Margin = Padding.Empty; f.AutoSize = true; }
        barLeft.Dock = DockStyle.Left; barRight.Dock = DockStyle.Right;
        bar.Controls.Add(barLeft); bar.Controls.Add(barRight);
        bList = Btn(barLeft, "\uE700", null, "Note list (Ctrl+L)", "নোটের তালিকা (Ctrl+L)", delegate { ToggleSide(); });
        Gap(barLeft);
        bBold = Btn(barLeft, "\uE8DD", null, "Bold (Ctrl+B)", "বোল্ড (Ctrl+B)", delegate { ToggleChar(CFM_BOLD); });
        bItalic = Btn(barLeft, "\uE8DB", null, "Italic (Ctrl+I)", "ইটালিক (Ctrl+I)", delegate { ToggleChar(CFM_ITALIC); });
        bUnder = Btn(barLeft, "\uE8DC", null, "Underline (Ctrl+U)", "আন্ডারলাইন (Ctrl+U)", delegate { ToggleChar(CFM_UNDERLINE); });
        Gap(barLeft);
        bHead = Btn(barLeft, null, "H", "Heading (Ctrl+1)", "শিরোনাম (Ctrl+1)", delegate { ToggleHeading(); });
        bHead.Font = new Font("Segoe UI", 12f, FontStyle.Bold);
        bBullet = Btn(barLeft, "\uE8FD", null, "Bullet list (Ctrl+Shift+L)", "বুলেট তালিকা (Ctrl+Shift+L)", delegate { ToggleList(PFN_BULLET); });
        bNumber = Btn(barLeft, null, null, "Numbered list (Ctrl+Shift+N)", "নম্বর তালিকা (Ctrl+Shift+N)", delegate { ToggleList(PFN_ARABIC); });
        bNumber.NumberIcon = true;
        bHi = Btn(barLeft, "\uE7E6", null, "Highlight (Ctrl+Shift+H)", "হাইলাইট (Ctrl+Shift+H)", delegate { HighlightMenu().Show(bHi, new Point(0, bHi.Height)); });
        Gap(barLeft);
        Btn(barLeft, "\uE8E7", null, "Smaller text (Ctrl+-)", "লেখা ছোট (Ctrl+-)", delegate { ChangeSize(-1); });
        Btn(barLeft, "\uE8E8", null, "Larger text (Ctrl+=)", "লেখা বড় (Ctrl+=)", delegate { ChangeSize(1); });
        bFind = Btn(barRight, "\uE721", null, "Find (Ctrl+F), replace (Ctrl+H)", "খোঁজা (Ctrl+F), বদলানো (Ctrl+H)", delegate { if (find.Visible) HideFind(); else ShowFind(); });
        bPrompt = Btn(barRight, "\uE768", null, "Teleprompter (Ctrl+P)", "টেলিপ্রম্পটার (Ctrl+P)", delegate { StartPrompter(); });
        bPin = Btn(barRight, "\uE718", null, "Always on top (Ctrl+T)", "সবসময় উপরে (Ctrl+T)", delegate { TogglePin(); });
        bMore = Btn(barRight, "\uE712", null, "More", "আরও", delegate { var m = MoreMenu(); m.Show(bMore, new Point(bMore.Width - m.PreferredSize.Width, bMore.Height)); });

        // note list
        side.Dock = DockStyle.Left; side.Width = Ui.S(200); side.Visible = Cfg("sidebar", "0") == "1";
        bNew = new IconButton { Dock = DockStyle.Top, Height = Ui.S(38), Font = new Font(FontName, 10.5f) };
        Localize(delegate { bNew.Label = L.T("+  New note", "+  নতুন নোট"); bNew.Invalidate(); });
        bNew.Click += delegate { NewNote(); };
        tips.SetToolTip(bNew, "Ctrl+N");
        list.Dock = DockStyle.Fill; list.BorderStyle = BorderStyle.None; list.DrawMode = DrawMode.OwnerDrawFixed; list.ItemHeight = Ui.S(50); list.IntegralHeight = false;
        list.DrawItem += DrawNote;
        list.SelectedIndexChanged += delegate { if (!listBusy && list.SelectedItem != null) { OpenNote((string)list.SelectedItem); box.Focus(); } };
        list.DoubleClick += delegate { RenameNote(); };
        list.MouseUp += (s, e) =>
        {
            if (e.Button != MouseButtons.Right) return;
            int i = list.IndexFromPoint(e.Location); if (i < 0) return;
            list.SelectedIndex = i;
            var m = Ui.Menu(); m.Items.Add(L.T("Rename (F2)", "নাম বদলান (F2)"), null, delegate { RenameNote(); }); m.Items.Add(L.T("Older versions", "পুরনো ভার্সন"), null, delegate { ShowHistory(); });
            m.Items.Add(new ToolStripSeparator()); m.Items.Add(L.T("Delete", "মুছুন"), null, delegate { DeleteNote(); });
            m.Show(list, e.Location);
        };
        side.Controls.Add(list); side.Controls.Add(bNew);

        BuildFind();

        // editor
        box.Dock = DockStyle.Fill; box.BorderStyle = BorderStyle.None;
        box.Font = new Font(FontName, BodyPt);
        box.LanguageOption = 0;            // no auto font switching: Bangla stays in Nirmala UI
        box.DetectUrls = false; box.AcceptsTab = true; box.HideSelection = false; box.MaxLength = int.MaxValue;
        box.TextChanged += delegate { if (!loading) MarkDirty(); };
        box.SelectionChanged += delegate { if (loading) return; RefreshButtons(); recount.Stop(); recount.Start(); };
        pad.Dock = DockStyle.Fill; pad.Padding = new Padding(Ui.S(18), Ui.S(12), 0, 0);
        pad.Controls.Add(box);

        // status bar
        var foot = new Panel { Dock = DockStyle.Bottom, Height = Ui.S(28), Name = "foot", Padding = new Padding(Ui.S(12), 0, Ui.S(12), 0) };
        status.Dock = DockStyle.Fill; status.TextAlign = ContentAlignment.MiddleLeft; status.Font = new Font(FontName, 9.5f); status.Cursor = Cursors.Hand; status.AutoEllipsis = true;
        saveInfo.Dock = DockStyle.Right; saveInfo.TextAlign = ContentAlignment.MiddleRight; saveInfo.Font = status.Font; saveInfo.AutoSize = false; saveInfo.Width = Ui.S(110);
        status.Click += delegate { var m = Ui.Menu(); SpeedItems(m.Items); m.Show(status, new Point(0, -m.PreferredSize.Height)); };
        Localize(delegate { tips.SetToolTip(status, L.T("Click to change reading speed", "ক্লিক করে পড়ার গতি বদলান")); });
        foot.Controls.Add(status); foot.Controls.Add(saveInfo);

        Controls.Add(pad); Controls.Add(find); Controls.Add(side); Controls.Add(foot); Controls.Add(bar);

        autosave.Tick += delegate { autosave.Stop(); Save(); };
        recount.Tick += delegate { recount.Stop(); RefreshCount(); };
    }

    IconButton Btn(Control parent, string glyph, string label, string tip, string tipBn, EventHandler click)
    {
        var b = new IconButton { Glyph = glyph, Label = label, Size = new Size(Ui.S(30), Ui.S(30)), Margin = new Padding(0) };
        b.Click += (s, e) => { click(s, e); };
        Localize(delegate { tips.SetToolTip(b, L.T(tip, tipBn)); }); parent.Controls.Add(b);
        return b;
    }
    // texts that stay on screen are set through here, so a language switch can redo them
    readonly List<Action> texts = new List<Action>();
    void Localize(Action set) { set(); texts.Add(set); }

    void SwitchLanguage()
    {
        L.Bangla = !L.Bangla;
        foreach (var set in texts) set();
        list.Invalidate(); RefreshCount(); RefreshSaveInfo(); if (find.Visible) FindInfo();
        SaveSettings();
    }

    void Gap(Control parent) { parent.Controls.Add(new Panel { Size = new Size(Ui.S(7), 1), Margin = Padding.Empty }); }

    void ApplyTheme()
    {
        var t = Theme.T;
        BackColor = pad.BackColor = box.BackColor = t.Bg;
        foreach (Control c in new Control[] { bar, barLeft, barRight, side, list, find, status.Parent }) c.BackColor = t.Panel;
        status.ForeColor = findInfo.ForeColor = t.Dim;
        foreach (var b in new[] { findBox, replBox }) { b.BackColor = t.Bg; b.ForeColor = t.Fg; }
        foreach (var b in findButtons) { b.BackColor = t.Hover; b.ForeColor = t.Fg; }
        if (IsHandleCreated) Native.ThemeWindow(Handle, t);
        Native.ThemeScrollbars(box, t); Native.ThemeScrollbars(list, t);
        bHi.Stripe = HiColors[hiIndex];
        RefreshSaveInfo();
        Invalidate(true);
    }

    void SwitchTheme()
    {
        if (current == null) return;
        string rtf = ToStore(box.Rtf); int at = box.SelectionStart, len = box.SelectionLength;
        Theme.T = Theme.T.IsDark ? Theme.Light : Theme.Dark;
        ApplyTheme();
        ShowRtf(rtf);
        box.Select(at, len); box.ScrollToCaret();
        RefreshButtons();
    }

    void ToggleSide()
    {
        side.Visible = !side.Visible;
        // grow or shrink the window so the writing area keeps its width
        if (WindowState == FormWindowState.Normal)
        {
            int d = side.Visible ? side.Width : -side.Width; var wa = Screen.FromControl(this).WorkingArea;
            int w = Math.Max(MinimumSize.Width, Math.Min(wa.Width, Width + d));
            int x = Math.Max(wa.Left, Right - w);
            Bounds = new Rectangle(x, Top, w, Height);
        }
        RefreshButtons(); box.Focus();
    }

    void TogglePin() { TopMost = !TopMost; RefreshButtons(); }

    // ================= menus
    ContextMenuStrip MoreMenu()
    {
        var m = Ui.Menu();
        m.Items.Add(new ToolStripMenuItem(L.T("New note", "নতুন নোট"), null, delegate { NewNote(); }) { ShortcutKeyDisplayString = "Ctrl+N" });
        m.Items.Add(new ToolStripMenuItem(L.T("Rename note", "নোটের নাম বদলান"), null, delegate { RenameNote(); }) { ShortcutKeyDisplayString = "F2" });
        m.Items.Add(L.T("Older versions", "পুরনো ভার্সন"), null, delegate { ShowHistory(); });
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(new ToolStripMenuItem(L.T("Import a file", "ফাইল থেকে আনুন"), null, delegate { Import(); }) { ShortcutKeyDisplayString = "Ctrl+O" });
        m.Items.Add(new ToolStripMenuItem(L.T("Save a copy", "কপি সেভ করুন"), null, delegate { Export(); }) { ShortcutKeyDisplayString = "Ctrl+Shift+S" });
        m.Items.Add(L.T("Open notes folder", "নোটের ফোল্ডার খুলুন"), null, delegate { try { Process.Start("explorer.exe", "\"" + dir + "\""); } catch { } });
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(Theme.T.IsDark ? L.T("Light theme", "লাইট থিম") : L.T("Dark theme", "ডার্ক থিম"), null, delegate { SwitchTheme(); });
        var sp = new ToolStripMenuItem(L.T("Reading speed", "পড়ার গতি")); SpeedItems(sp.DropDownItems); m.Items.Add(sp);
        var op = new ToolStripMenuItem(L.T("Transparency", "স্বচ্ছতা"));
        foreach (int p in new[] { 100, 90, 80, 70, 60, 50 })
        {
            int v = p; var it = new ToolStripMenuItem(Bn.Num(p) + "%") { Checked = (int)Math.Round(Opacity * 100) == p };
            it.Click += delegate { Opacity = v / 100.0; }; op.DropDownItems.Add(it);
        }
        m.Items.Add(op);
        m.Items.Add(L.Bangla ? "English" : "বাংলা (Bangla)", null, delegate { SwitchLanguage(); });
        return m;
    }

    void SpeedItems(ToolStripItemCollection items)
    {
        foreach (int p in new[] { 90, 100, 110, 120, 130, 140, 150, 160, 180 })
        {
            int v = p; var it = new ToolStripMenuItem(L.Bangla ? "মিনিটে " + Bn.Num(p) + " শব্দ" : p + " words per minute") { Checked = wpm == p };
            it.Click += delegate { wpm = v; RefreshCount(); }; items.Add(it);
        }
    }

    ContextMenuStrip HighlightMenu()
    {
        var m = Ui.Menu(); m.ImageScalingSize = new Size(Ui.S(16), Ui.S(16));
        for (int i = 0; i < HiColors.Length; i++)
        {
            int k = i; var bmp = new Bitmap(16, 16); using (var g = Graphics.FromImage(bmp)) g.Clear(HiColors[i]);
            m.Items.Add(HiNames[i], bmp, delegate { hiIndex = k; bHi.Stripe = HiColors[k]; bHi.Invalidate(); Highlight(HiColors[k]); });
        }
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(L.T("Remove highlight", "হাইলাইট মুছুন"), null, delegate { Highlight(null); });
        return m;
    }

    // ================= formatting
    Native.CHARFORMAT2 NewChar() { return new Native.CHARFORMAT2 { cbSize = Marshal.SizeOf(typeof(Native.CHARFORMAT2)), szFaceName = "" }; }
    Native.CHARFORMAT2 GetChar() { var cf = NewChar(); Native.SendMessage(box.Handle, Native.EM_GETCHARFORMAT, (IntPtr)SCF_SELECTION, ref cf); return cf; }
    void SetChar(int scope, Native.CHARFORMAT2 cf) { Native.SendMessage(box.Handle, Native.EM_SETCHARFORMAT, (IntPtr)scope, ref cf); }
    static bool Has(Native.CHARFORMAT2 cf, uint flag) { return (cf.dwMask & flag) != 0 && (cf.dwEffects & flag) != 0; }

    void ToggleChar(uint flag)
    {
        var cf = NewChar(); cf.dwMask = flag; cf.dwEffects = Has(GetChar(), flag) ? 0 : flag;
        SetChar(SCF_SELECTION, cf); Formatted();
    }

    void Formatted() { MarkDirty(); RefreshButtons(); }

    static bool IsHeading(Native.CHARFORMAT2 cf) { return Has(cf, CFM_BOLD) && (cf.dwMask & CFM_SIZE) != 0 && cf.yHeight >= 20 * 20; }

    // Runs an action on the whole line(s) touched by the selection, then puts the selection back
    void OnLines(Action act)
    {
        int a = box.SelectionStart, n = box.SelectionLength; string t = box.Text;
        int from = a == 0 ? 0 : t.LastIndexOf('\n', a - 1) + 1, to = t.IndexOf('\n', Math.Max(a, n > 0 ? a + n - 1 : a)); if (to < 0) to = t.Length;
        bool was = loading; loading = true; box.Freeze();
        try { box.Select(from, to - from); act(); box.Select(a, n); }
        finally { box.Thaw(); loading = was; }
    }

    void SetHeading(bool on)
    {
        var cf = NewChar(); cf.dwMask = CFM_BOLD | CFM_SIZE; cf.dwEffects = on ? CFM_BOLD : 0; cf.yHeight = (on ? HeadPt : BodyPt) * 20;
        SetChar(SCF_SELECTION, cf);
    }

    void ToggleHeading() { bool on = !IsHeading(GetChar()); OnLines(delegate { SetHeading(on); }); Formatted(); }

    void Highlight(Color? c)
    {
        Action act = delegate
        {
            var cf = NewChar(); cf.dwMask = CFM_BACKCOLOR | CFM_COLOR;
            if (c == null) { cf.dwEffects = CFM_BACKCOLOR; cf.crTextColor = ColorTranslator.ToWin32(Theme.T.Fg); }
            else { cf.crBackColor = ColorTranslator.ToWin32(c.Value); cf.crTextColor = ColorTranslator.ToWin32(HiInk); }
            SetChar(SCF_SELECTION, cf);
        };
        if (box.SelectionLength == 0) OnLines(act); else act();     // nothing selected: the whole line
        Formatted();
    }

    void ToggleHighlight()
    {
        var cf = GetChar(); bool on = (cf.dwMask & CFM_BACKCOLOR) != 0 && (cf.dwEffects & CFM_BACKCOLOR) == 0;
        if (on) Highlight(null); else Highlight(HiColors[hiIndex]);
    }

    Native.PARAFORMAT2 NewPara() { return new Native.PARAFORMAT2 { cbSize = Marshal.SizeOf(typeof(Native.PARAFORMAT2)), rgxTabs = new int[32] }; }
    short CurrentList() { var pf = NewPara(); Native.SendMessage(box.Handle, Native.EM_GETPARAFORMAT, IntPtr.Zero, ref pf); return pf.wNumbering; }

    void ToggleList(short kind)
    {
        bool off = CurrentList() == kind; var pf = NewPara();
        pf.dwMask = 0x20 | 0x4 | 0x1 | 0x2000 | 0x4000 | 0x8000;     // numbering, offset, indent, style, tab, start
        pf.wNumbering = off ? (short)0 : kind; pf.dxStartIndent = off ? 0 : 200; pf.dxOffset = off ? 0 : 400;
        pf.wNumberingStyle = 0x200; pf.wNumberingStart = 1; pf.wNumberingTab = 400;      // "1." style
        Native.SendMessage(box.Handle, Native.EM_SETPARAFORMAT, IntPtr.Zero, ref pf);
        Formatted();
    }

    // With a selection: real size of that text. Without: zoom of the view only.
    void ChangeSize(int step)
    {
        if (box.SelectionLength > 0) { Native.SendMessage(box.Handle, Native.EM_SETFONTSIZE, (IntPtr)step, IntPtr.Zero); Formatted(); }
        else { zoom = (float)Math.Round(Math.Max(0.6, Math.Min(3, zoom + step * 0.1)), 2); ApplyZoom(); }
    }
    void ApplyZoom() { box.ZoomFactor = 1f; box.ZoomFactor = zoom; }

    void LineSpacing()
    {
        var pf = NewPara(); pf.dwMask = 0x100 | 0x80; pf.bLineSpacingRule = 5; pf.dyLineSpacing = 23; pf.dySpaceAfter = 80;   // 1.15 lines + 4pt
        Native.SendMessage(box.Handle, Native.EM_SETPARAFORMAT, IntPtr.Zero, ref pf);
    }

    // ================= status
    void MarkDirty()
    {
        if (loading || current == null) return;
        dirty = true; if (!autosave.Enabled) autosave.Start();
        recount.Stop(); recount.Start(); RefreshSaveInfo();
    }

    void RefreshSaveInfo()
    {
        saveInfo.ForeColor = saveFailed ? Color.FromArgb(240, 80, 80) : Theme.T.Dim;
        saveInfo.Text = saveFailed ? L.T("Not saved!", "সেভ হয়নি!") : dirty ? L.T("Saving…", "সেভ হচ্ছে…") : L.T("Saved", "সেভ হয়েছে");
    }

    void RefreshButtons()
    {
        var cf = GetChar(); short l = CurrentList();
        bBold.Checked = Has(cf, CFM_BOLD); bItalic.Checked = Has(cf, CFM_ITALIC); bUnder.Checked = Has(cf, CFM_UNDERLINE);
        bHead.Checked = IsHeading(cf); bBullet.Checked = l == PFN_BULLET; bNumber.Checked = l == PFN_ARABIC;
        bPin.Checked = TopMost; bList.Checked = side.Visible; bFind.Checked = find.Visible;
    }

    void RefreshCount()
    {
        bool sel = box.SelectionLength > 0; int n = Bn.Words(sel ? box.SelectedText : box.Text);
        status.Text = (sel ? L.T("Selected: ", "সিলেক্ট: ") : "") + Bn.Num(n) + L.T(n == 1 ? " word  •  " : " words  •  ", " শব্দ  •  ") + (n == 0 ? "" : L.T("about ", "প্রায় ")) + Bn.Duration(n, wpm);
    }

    // ================= note files
    static string Title(string path) { return Path.GetFileNameWithoutExtension(path); }

    string FreePath(string name)
    {
        string p = Path.Combine(dir, name + ".rtf");
        for (int i = 2; File.Exists(p); i++) p = Path.Combine(dir, name + " " + Bn.Num(i) + ".rtf");
        return p;
    }

    void RefreshList()
    {
        listBusy = true; list.BeginUpdate(); list.Items.Clear();
        foreach (var f in new DirectoryInfo(dir).GetFiles("*.rtf").Where(f => f.Extension.ToLowerInvariant() == ".rtf").OrderByDescending(f => f.LastWriteTime)) list.Items.Add(f.FullName);
        list.SelectedItem = current;
        list.EndUpdate(); listBusy = false;
    }

    void DrawNote(object s, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var t = Theme.T; string p = (string)list.Items[e.Index]; bool on = (e.State & DrawItemState.Selected) != 0;
        using (var b = new SolidBrush(t.Panel)) e.Graphics.FillRectangle(b, e.Bounds);
        var r = Rectangle.Inflate(e.Bounds, -Ui.S(6), -Ui.S(2));
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        if (on) using (var path = Ui.Round(r, Ui.S(6))) using (var b = new SolidBrush(t.Selected)) e.Graphics.FillPath(b, path);
        var f = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        using (var a = new Font(FontName, 10.5f)) TextRenderer.DrawText(e.Graphics, Title(p), a, new Rectangle(r.X + Ui.S(6), r.Y + Ui.S(3), r.Width - Ui.S(12), Ui.S(22)), t.Fg, f);
        using (var a = new Font(FontName, 8.25f)) TextRenderer.DrawText(e.Graphics, Bn.When(File.GetLastWriteTime(p)), a, new Rectangle(r.X + Ui.S(6), r.Y + Ui.S(24), r.Width - Ui.S(12), Ui.S(18)), t.Dim, f);
    }

    void OpenFirstNote()
    {
        string last = Path.Combine(dir, Cfg("last", "")), txt = Path.Combine(dir, "notes.txt");
        if (Cfg("last", "") != "" && list.Items.Contains(last)) OpenNote(last);
        else if (list.Items.Count > 0) OpenNote((string)list.Items[0]);
        else { NewNote(); if (File.Exists(txt)) box.InsertPlain(File.ReadAllText(txt, Encoding.UTF8)); }     // note from the very first version
    }

    // Dark/light text colour is a view matter: files always store it as black.
    static string MapColors(string rtf, Func<Color, Color> map)
    {
        int a = rtf.IndexOf("{\\colortbl"); if (a < 0) return rtf;
        int b = rtf.IndexOf('}', a); if (b < 0) return rtf;
        string tbl = Regex.Replace(rtf.Substring(a, b - a), @"\\red(\d+)\\green(\d+)\\blue(\d+)", m =>
        {
            var c = map(Color.FromArgb(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value)));
            return "\\red" + c.R + "\\green" + c.G + "\\blue" + c.B;
        });
        return rtf.Substring(0, a) + tbl + rtf.Substring(b);
    }
    static bool IsTextColor(Color c)
    {
        int v = c.ToArgb();
        return v == Theme.Dark.Fg.ToArgb() || v == Theme.Light.Fg.ToArgb() || v == Color.Black.ToArgb() || v == Color.FromArgb(235, 235, 235).ToArgb();   // last one: version 1 files
    }
    static string ToStore(string rtf) { return MapColors(rtf, c => IsTextColor(c) ? Color.Black : c); }
    static string ToView(string rtf) { return MapColors(rtf, c => IsTextColor(c) ? Theme.T.Fg : c); }

    void ShowRtf(string rtf) { ShowRtf(box, rtf, true); }

    void ShowRtf(RichBox target, string rtf, bool main)
    {
        var keep = box; bool was = loading; loading = true; target.Freeze(); box = target;
        try
        {
            target.Clear();
            var cf = NewChar(); cf.dwMask = CFM_BOLD | CFM_ITALIC | CFM_UNDERLINE | CFM_BACKCOLOR | CFM_FACE | CFM_COLOR | CFM_SIZE; cf.dwEffects = CFM_BACKCOLOR;
            cf.yHeight = BodyPt * 20; cf.szFaceName = FontName; cf.crTextColor = ColorTranslator.ToWin32(Theme.T.Fg);
            SetChar(SCF_DEFAULT, cf); SetChar(SCF_ALL, cf);
            if (rtf != null)
            {
                target.Rtf = ToView(rtf);
                if (rtf.IndexOf("generator Riched20", StringComparison.OrdinalIgnoreCase) < 0 && rtf.IndexOf("generator Msftedit", StringComparison.OrdinalIgnoreCase) < 0)
                {   // written by Word or another program: keep bold and lists, use our font and colours
                    cf.dwMask = CFM_BACKCOLOR | CFM_FACE | CFM_COLOR; SetChar(SCF_ALL, cf);
                }
                if (target.TextLength == 0) SetChar(SCF_ALL, cf);
            }
            target.SelectAll(); LineSpacing(); target.Select(0, 0);
            if (main) ApplyZoom();
            target.ClearUndo();
        }
        finally { box = keep; target.Thaw(); loading = was; }
    }

    bool OpenNote(string path)
    {
        if (path == current) return true;
        if (dirty && !Save()) { SelectInList(); return false; }
        string rtf;
        try { rtf = File.ReadAllText(path, Encoding.Default); }
        catch (Exception ex) { SelectInList(); Warn(L.T("Could not open the note.\n", "নোটটি খোলা যায়নি।\n") + ex.Message); return false; }
        try { ShowRtf(rtf.Trim('\0', ' ', '\r', '\n').Length == 0 ? null : rtf); }
        catch (ArgumentException)
        {   // damaged file: leave it untouched and go back to the note that was open
            string back = current; current = null;
            Warn(L.T("This file is damaged and cannot be read: ", "এই ফাইলটি নষ্ট, পড়া যাচ্ছে না: ") + Path.GetFileName(path) + L.T("\nThe file has not been changed.", "\nফাইলটি বদলানো হয়নি।"));
            if (back != null) OpenNote(back); else NewNote();
            return false;
        }
        SetCurrent(path);
        box.Select(box.TextLength, 0); box.ScrollToCaret();
        return true;
    }

    void SetCurrent(string path)
    {
        autosave.Stop(); current = path; dirty = false; saveFailed = false; savedLength = box.TextLength;
        Text = Title(path) + " - FloatNotes"; SelectInList(); RefreshSaveInfo(); RefreshButtons(); RefreshCount();
    }

    void SelectInList() { listBusy = true; list.SelectedItem = current; listBusy = false; }

    void NewNote()
    {
        if (dirty && !Save()) return;
        string p = FreePath(L.T("New note", "নতুন নোট"));
        ShowRtf(null);
        try { WriteAtomic(p, ToStore(box.Rtf)); } catch (Exception ex) { Warn(L.T("Could not create the note.\n", "নোট তৈরি হয়নি।\n") + ex.Message); }
        SetCurrent(p); RefreshList(); box.Focus();
    }

    static void WriteAtomic(string path, string rtf)
    {
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, rtf, Encoding.Default);
        if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
    }

    bool Save()
    {
        if (current == null) return true;
        autosave.Stop();
        try
        {
            DateTime at; bool due = !lastSnap.TryGetValue(current, out at) || DateTime.Now - at > TimeSpan.FromMinutes(5);
            if (due || box.TextLength < savedLength * 0.7) Snapshot(current);     // keep the old text before replacing it
            WriteAtomic(current, ToStore(box.Rtf));
            dirty = false; saveFailed = false; savedLength = box.TextLength;
            list.Invalidate();
        }
        catch { saveFailed = true; autosave.Start(); }      // keeps trying
        RefreshSaveInfo();
        return !saveFailed;
    }

    void RenameNote()
    {
        if (current == null) return;
        string name = Ui.Ask(this, L.T("Note name", "নোটের নাম"), Title(current));
        if (name != null) RenameTo(name);
        box.Focus();
    }

    void RenameTo(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, ' ');
        name = name.Trim(' ', '.'); if (name.Length > 100) name = name.Substring(0, 100).Trim();
        if (name == "" || name == Title(current)) return;
        if (dirty && !Save()) return;
        string old = current, to = Path.Combine(dir, name + ".rtf");
        if (File.Exists(to) && !string.Equals(old, to, StringComparison.OrdinalIgnoreCase)) { Warn(L.T("Another note already has this name.", "এই নামে আরেকটি নোট আছে।")); return; }
        try { File.Move(old, to); } catch (Exception ex) { Warn(L.T("Could not rename.\n", "নাম বদলানো যায়নি।\n") + ex.Message); return; }
        try
        {   // old versions follow the note
            string a = BackupsOf(old), b = BackupsOf(to);
            if (Directory.Exists(a) && !string.Equals(a, b, StringComparison.OrdinalIgnoreCase))
            {
                Directory.CreateDirectory(b);
                foreach (var f in Directory.GetFiles(a)) { string d = Path.Combine(b, Path.GetFileName(f)); if (!File.Exists(d)) File.Move(f, d); }
                if (Directory.GetFiles(a).Length == 0) Directory.Delete(a);
            }
        }
        catch { }
        current = to; Text = Title(to) + " - FloatNotes"; RefreshList();
    }

    void DeleteNote()
    {
        if (current == null) return;
        if (MessageBox.Show(this, L.T("Delete \"" + Title(current) + "\"?\nIt goes to the Recycle Bin, so you can get it back.", "\"" + Title(current) + "\" নোটটি মুছবেন?\nএটি Recycle Bin-এ যাবে, সেখান থেকে ফেরত আনা যাবে।"), "FloatNotes", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        if (dirty && !Save()) return;
        try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(current, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
        catch (Exception ex) { Warn(L.T("Could not delete.\n", "মোছা যায়নি।\n") + ex.Message); return; }
        current = null; dirty = false; RefreshList();
        if (list.Items.Count > 0) OpenNote((string)list.Items[0]); else NewNote();
    }

    void Import()
    {
        using (var d = new OpenFileDialog { Filter = "Notes|*.rtf;*.txt|All|*.*" })
            if (d.ShowDialog(this) == DialogResult.OK) ImportFile(d.FileName);
    }

    // The chosen file is copied into the notes; the original is never changed
    void ImportFile(string file)
    {
        if (dirty && !Save()) return;
        try
        {
            string raw = File.ReadAllText(file, Path.GetExtension(file).ToLowerInvariant() == ".rtf" ? Encoding.Default : Encoding.UTF8);
            bool rtf = raw.StartsWith("{\\rtf");
            string p = FreePath(Title(file));
            autosave.Stop(); current = null;
            ShowRtf(rtf ? raw : null);
            if (!rtf) box.InsertPlain(raw);
            WriteAtomic(p, ToStore(box.Rtf)); SetCurrent(p); RefreshList();
        }
        catch (Exception ex) { Warn(L.T("Could not import the file.\n", "ফাইলটি আনা যায়নি।\n") + ex.Message); if (current == null) { RefreshList(); if (list.Items.Count > 0) OpenNote((string)list.Items[0]); else NewNote(); } }
    }

    void Export()
    {
        using (var d = new SaveFileDialog { Filter = "Rich text (Word)|*.rtf|Plain text|*.txt", FileName = Title(current) })
            if (d.ShowDialog(this) == DialogResult.OK)
                try
                {
                    if (d.FileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)) File.WriteAllText(d.FileName, box.Text.Replace("\n", "\r\n"), new UTF8Encoding(true));
                    else File.WriteAllText(d.FileName, ToStore(box.Rtf), Encoding.Default);
                }
                catch (Exception ex) { Warn(L.T("Could not save the copy.\n", "কপি সেভ হয়নি।\n") + ex.Message); }
    }

    void Warn(string s) { MessageBox.Show(this, s, "FloatNotes", MessageBoxButtons.OK, MessageBoxIcon.Warning); }

    // ================= old versions
    string BackupsOf(string path) { return Path.Combine(backupDir, Title(path)); }
    const string Stamp = "yyyy-MM-dd_HH-mm-ss";
    static DateTime StampOf(string f) { DateTime t; return DateTime.TryParseExact(Title(f), Stamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) ? t : File.GetLastWriteTime(f); }
    List<string> Versions(string path)
    {
        string d = BackupsOf(path);
        return Directory.Exists(d) ? Directory.GetFiles(d, "*.rtf").OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal).ToList() : new List<string>();
    }

    // Copies the file on disk into the backups, named by the time that text was written
    void Snapshot(string path)
    {
        if (!File.Exists(path)) return;
        lastSnap[path] = DateTime.Now;
        var have = Versions(path); byte[] now = File.ReadAllBytes(path);
        if (have.Count > 0 && File.ReadAllBytes(have[0]).SequenceEqual(now)) return;
        Directory.CreateDirectory(BackupsOf(path));
        File.Copy(path, Path.Combine(BackupsOf(path), File.GetLastWriteTime(path).ToString(Stamp, CultureInfo.InvariantCulture) + ".rtf"), true);
        // newest 60 all stay; older than that, the last one of each day stays
        var days = new HashSet<DateTime>();
        foreach (var f in have.Skip(60)) if (!days.Add(StampOf(f).Date)) try { File.Delete(f); } catch { }
    }

    void ShowHistory()
    {
        if (current == null || (dirty && !Save())) return;
        var files = Versions(current); var t = Theme.T;
        if (files.Count == 0) { MessageBox.Show(this, L.T("This note has no older versions yet.\nThey are kept automatically as you edit.", "এই নোটের কোনো পুরনো ভার্সন এখনো নেই।\nলেখা বদলালে নিজে থেকেই জমা হবে।"), "FloatNotes"); return; }
        string pick = null;
        using (var f = HistoryForm(files, p => pick = p)) if (f.ShowDialog(this) != DialogResult.OK) pick = null;
        if (pick != null) Restore(pick);
        box.Focus();
    }

    Form HistoryForm(List<string> files, Action<string> picked)
    {
        var t = Theme.T;
        var f = new Form { Text = L.T("Older versions: ", "পুরনো ভার্সন: ") + Title(current), StartPosition = FormStartPosition.CenterParent, TopMost = TopMost, ShowInTaskbar = false, MinimizeBox = false, BackColor = t.Bg, ForeColor = t.Fg, ClientSize = new Size(Ui.S(720), Ui.S(480)), Icon = Icon };
        var names = new ListBox { Dock = DockStyle.Left, Width = Ui.S(210), BorderStyle = BorderStyle.None, BackColor = t.Panel, ForeColor = t.Fg, Font = new Font(FontName, 10.5f), IntegralHeight = false };
        var view = new RichBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = t.Bg, ReadOnly = true, LanguageOption = 0, DetectUrls = false };
        var hold = new Panel { Dock = DockStyle.Fill, Padding = new Padding(Ui.S(14), Ui.S(10), 0, 0) }; hold.Controls.Add(view);
        var foot = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = Ui.S(48), FlowDirection = FlowDirection.RightToLeft, BackColor = t.Panel, Padding = new Padding(Ui.S(8)) };
        var ok = Ui.Button(L.T("Restore this version", "এই ভার্সন ফেরত আনুন"), true, null); ok.DialogResult = DialogResult.OK;
        var no = Ui.Button(L.T("Cancel", "বাতিল"), false, null); no.DialogResult = DialogResult.Cancel;
        foot.Controls.Add(ok); foot.Controls.Add(no);
        f.Controls.Add(hold); f.Controls.Add(names); f.Controls.Add(foot); f.CancelButton = no;
        foreach (var p in files) names.Items.Add(Bn.When(StampOf(p)));
        names.SelectedIndexChanged += delegate
        {
            string p = files[names.SelectedIndex]; picked(p);
            try { ShowRtf(view, File.ReadAllText(p, Encoding.Default), false); } catch (Exception ex) { view.Text = ex.Message; }
        };
        f.Load += delegate { Native.ThemeWindow(f.Handle, t); Native.ThemeScrollbars(view, t); Native.ThemeScrollbars(names, t); names.SelectedIndex = 0; };
        return f;
    }

    void Restore(string version)
    {
        try
        {
            string rtf = File.ReadAllText(version, Encoding.Default);
            Snapshot(current);                                      // the present text becomes a version too
            ShowRtf(rtf); WriteAtomic(current, rtf); SetCurrent(current);
        }
        catch (Exception ex) { Warn(L.T("Could not restore.\n", "ফেরত আনা যায়নি।\n") + ex.Message); }
    }

    // ================= find and replace
    void BuildFind()
    {
        find.Dock = DockStyle.Top; find.Height = Ui.S(76); find.Visible = false;
        foreach (var b in new[] { findBox, replBox }) { b.BorderStyle = BorderStyle.FixedSingle; b.Font = new Font(FontName, 10.5f); b.Width = Ui.S(190); b.Left = Ui.S(74); }
        findBox.Top = Ui.S(8); replBox.Top = Ui.S(41);
        var label0 = new Label { AutoSize = true, Font = new Font(FontName, 9.5f), ForeColor = Color.Gray, Location = new Point(Ui.S(12), Ui.S(11)) };
        Localize(delegate { label0.Text = L.T("Find", "খুঁজুন"); }); find.Controls.Add(label0);
        var label1 = new Label { AutoSize = true, Font = new Font(FontName, 9.5f), ForeColor = Color.Gray, Location = new Point(Ui.S(12), Ui.S(44)) };
        Localize(delegate { label1.Text = L.T("Replace", "বদলে দিন"); }); find.Controls.Add(label1);
        find.Controls.Add(findBox); find.Controls.Add(replBox);
        Action<string, int, int, int, EventHandler> add = (text, x, y, w, act) =>
        {
            var b = Ui.Button(text, false, act); b.AutoSize = false; b.Padding = Padding.Empty; b.TabStop = false; b.Bounds = new Rectangle(Ui.S(x), Ui.S(y), Ui.S(w), Ui.S(28));
            findButtons.Add(b); find.Controls.Add(b);
        };
        add("▲", 272, 7, 30, delegate { FindNext(false); });
        add("▼", 306, 7, 30, delegate { FindNext(true); });
        add("", 272, 40, 64, delegate { ReplaceOne(); });
        var one = findButtons[findButtons.Count - 1]; Localize(delegate { one.Text = L.T("Replace", "বদলান"); });
        add("", 342, 40, 84, delegate { ReplaceAll(); });
        var all = findButtons[findButtons.Count - 1]; Localize(delegate { all.Text = L.T("Replace all", "সব বদলান"); });
        add("✕", 454, 7, 30, delegate { HideFind(); });
        findInfo.Bounds = new Rectangle(Ui.S(342), Ui.S(9), Ui.S(108), Ui.S(24)); findInfo.TextAlign = ContentAlignment.MiddleLeft; findInfo.Font = new Font(FontName, 9.5f);
        find.Controls.Add(findInfo);
        findBox.TextChanged += delegate { FindInfo(); };
    }

    void ShowFind()
    {
        string s = box.SelectedText; if (s != "" && s.Length < 80 && s.IndexOf('\n') < 0) findBox.Text = s;
        find.Visible = true; findBox.Focus(); findBox.SelectAll(); FindInfo(); RefreshButtons();
    }
    void HideFind() { find.Visible = false; box.Focus(); RefreshButtons(); }

    List<Match> Matches() { return findBox.Text == "" ? new List<Match>() : Bn.FindPattern(findBox.Text).Matches(box.Text).Cast<Match>().ToList(); }

    void FindInfo()
    {
        var all = Matches(); int at = all.FindIndex(m => m.Index == box.SelectionStart && m.Length == box.SelectionLength);
        findInfo.Text = findBox.Text == "" ? "" : all.Count == 0 ? L.T("Not found", "পাওয়া যায়নি") : (at >= 0 ? Bn.Num(at + 1) + " / " : "") + Bn.Num(all.Count) + L.T("", "টি");
    }

    void FindNext(bool forward)
    {
        var all = Matches();
        if (all.Count > 0)
        {
            int from = box.SelectionStart;
            var m = forward ? all.FirstOrDefault(x => x.Index >= from + box.SelectionLength) ?? all[0] : all.LastOrDefault(x => x.Index < from) ?? all[all.Count - 1];
            box.Select(m.Index, m.Length); box.ScrollToCaret();
        }
        FindInfo();
    }

    void ReplaceOne()
    {
        if (Matches().Any(m => m.Index == box.SelectionStart && m.Length == box.SelectionLength)) { box.InsertPlain(replBox.Text); MarkDirty(); }
        FindNext(true);
    }

    void ReplaceAll()
    {
        var all = Matches(); if (all.Count == 0) { FindInfo(); return; }
        if (!Save()) return;
        try { Snapshot(current); } catch { }                 // one-click way back through L.T("Older versions", "পুরনো ভার্সন")
        bool was = loading; loading = true; box.Freeze();
        try { for (int i = all.Count - 1; i >= 0; i--) { box.Select(all[i].Index, all[i].Length); box.InsertPlain(replBox.Text); } }
        finally { box.Thaw(); loading = was; }
        MarkDirty(); findInfo.Text = Bn.Num(all.Count) + L.T(" replaced", "টি বদলেছে");
    }

    // ================= teleprompter
    void StartPrompter()
    {
        string s = box.SelectionLength > 0 ? box.SelectedText : box.Text;
        if (Bn.Words(s) == 0) { MessageBox.Show(this, L.T("Write something first, then start the teleprompter.", "আগে কিছু লিখুন, তারপর টেলিপ্রম্পটার চালান।"), "FloatNotes"); return; }
        if (dirty) Save();
        using (var p = new Prompter(s, wpm, promptPx, Screen.FromControl(this).Bounds)) { p.ShowDialog(this); wpm = p.Wpm; promptPx = p.FontPx; }
        RefreshCount(); box.Focus();
    }

    // ================= window and keys
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.RegisterHotKey(Handle, HOTKEY_ID, 1 | 2, (uint)Keys.N);      // Alt + Ctrl
        Native.ThemeWindow(Handle, Theme.T);
    }
    protected override void OnShown(EventArgs e) { base.OnShown(e); box.Focus(); box.ScrollToCaret(); }

    void BringUp() { Show(); if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); box.Focus(); }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_HOTKEY && (int)m.WParam == HOTKEY_ID && CanFocusNow())
        {
            if (Visible && WindowState != FormWindowState.Minimized && ContainsFocus) { if (dirty) Save(); Hide(); } else BringUp();
        }
        else if (m.Msg == ShowMsg && ShowMsg != 0 && CanFocusNow()) BringUp();
        base.WndProc(ref m);
    }
    bool CanFocusNow() { return !Visible || Enabled && OwnedForms.Length == 0; }     // not while a dialog or the prompter is open

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (HandleKey(e)) { e.SuppressKeyPress = true; e.Handled = true; }
        base.OnKeyDown(e);
    }

    bool HandleKey(KeyEventArgs e)
    {
        Keys k = e.KeyCode; bool c = e.Control && !e.Alt, sh = e.Shift, ed = box.Focused;
        if (k == Keys.F3) { if (!find.Visible) ShowFind(); FindNext(!sh); return true; }
        if (k == Keys.F2) { RenameNote(); return true; }
        if (k == Keys.Escape && find.Visible) { HideFind(); return true; }
        if (k == Keys.Enter && findBox.Focused) { FindNext(!sh); return true; }
        if (k == Keys.Enter && replBox.Focused) { ReplaceOne(); return true; }
        if (k == Keys.Enter && ed && !e.Control && IsHeading(GetChar()) && AtLineEnd()) { BeginInvoke((Action)(delegate { SetHeading(false); RefreshButtons(); })); return false; }
        if (ed && (c && k == Keys.V || sh && k == Keys.Insert))
        {   // paste as plain text so web pages do not bring their own fonts and colours
            try { if (Clipboard.ContainsText()) { box.InsertPlain(Clipboard.GetText()); box.ScrollToCaret(); } } catch (ExternalException) { }
            return true;
        }
        if (!c) return false;
        if (sh)
            switch (k)
            {
                case Keys.S: Export(); return true;
                case Keys.L: ToggleList(PFN_BULLET); return true;
                case Keys.N: ToggleList(PFN_ARABIC); return true;
                case Keys.H: ToggleHighlight(); return true;
                case Keys.Oemplus: ChangeSize(1); return true;
            }
        else
            switch (k)
            {
                case Keys.N: NewNote(); return true;
                case Keys.L: ToggleSide(); return true;
                case Keys.F: ShowFind(); return true;
                case Keys.H: ShowFind(); return true;
                case Keys.P: StartPrompter(); return true;
                case Keys.S: Save(); return true;
                case Keys.O: Import(); return true;
                case Keys.T: TogglePin(); return true;
                case Keys.B: ToggleChar(CFM_BOLD); return true;
                case Keys.I: ToggleChar(CFM_ITALIC); return true;
                case Keys.U: ToggleChar(CFM_UNDERLINE); return true;
                case Keys.D1: case Keys.NumPad1: ToggleHeading(); return true;
                case Keys.Oemplus: case Keys.Add: ChangeSize(1); return true;
                case Keys.OemMinus: case Keys.Subtract: ChangeSize(-1); return true;
                case Keys.OemOpenBrackets: Opacity = Math.Max(0.3, Opacity - 0.1); return true;
                case Keys.OemCloseBrackets: Opacity = Math.Min(1.0, Opacity + 0.1); return true;
                case Keys.E: case Keys.R: case Keys.J: case Keys.D2: case Keys.D5: return ed;     // hidden RichEdit alignment keys: ignore
            }
        return false;
    }

    bool AtLineEnd() { int i = box.SelectionStart + box.SelectionLength; string t = box.Text; return i >= t.Length || t[i] == '\n'; }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (dirty && !Save() && e.CloseReason == CloseReason.UserClosing &&
            MessageBox.Show(this, L.T("Your latest text is not saved. Close anyway?", "শেষ লেখাটুকু সেভ হয়নি। তবুও বন্ধ করবেন?"), "FloatNotes", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) e.Cancel = true;
        if (!e.Cancel) { autosave.Dispose(); recount.Dispose(); SaveSettings(); Native.UnregisterHotKey(Handle, HOTKEY_ID); }
        base.OnFormClosing(e);
    }

    internal static void Prepare()
    {
        Native.SetProcessDPIAware(); Native.AllowDarkControls();
        Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
    }

    [STAThread]
    static void Main()
    {
        bool first;
        using (new Mutex(true, "FloatNotes.SingleInstance", out first))
        {
            if (!first) { Native.PostMessage((IntPtr)0xFFFF, ShowMsg, IntPtr.Zero, IntPtr.Zero); return; }      // already running: show that window
            Prepare();
            Application.Run(new FloatNotes(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "FloatNotes")));
        }
    }
}
