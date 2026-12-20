using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace GSP;

/// <summary>Every color and font the UI uses. Same dark look as LightningTune, with GSP's own accent.</summary>
public static class Theme
{
    public static readonly Color Window = Hex("#141414");
    public static readonly Color Sidebar = Hex("#191919");
    public static readonly Color Card = Hex("#1E1E1E");
    public static readonly Color CardHover = Hex("#262626");
    public static readonly Color Selected = Hex("#2A2A33");
    public static readonly Color Divider = Hex("#2A2A2A");
    public static readonly Color Field = Hex("#242424");
    public static readonly Color ButtonBg = Hex("#2A2A2A");
    public static readonly Color ButtonHover = Hex("#343434");
    public static readonly Color ButtonDown = Hex("#242424");
    public static readonly Color CheckBorder = Hex("#5A5A5A");
    public static readonly Color TextPrimary = Hex("#EFEFEF");
    public static readonly Color TextSecondary = Hex("#9C9C9C");
    public static readonly Color TextMuted = Hex("#6E6E6E");
    public static readonly Color Accent = Hex("#7C8CFF");
    public static readonly Color AccentButton = Hex("#4F5BD5");
    public static readonly Color AccentButtonHover = Hex("#5D69E3");
    public static readonly Color AccentButtonDown = Hex("#424CB8");
    public static readonly Color AccentDisabled = Hex("#2C3056");
    public static readonly Color Good = Hex("#22B573");
    public static readonly Color Warning = Hex("#FBB315");
    public static readonly Color Critical = Hex("#E5484D");

    static readonly string Family = Pick("Segoe UI Variable Display", "Segoe UI");
    static readonly string FamilyText = Pick("Segoe UI Variable Text", "Segoe UI");

    public static readonly Font Title = new(Family, 18f, FontStyle.Bold);
    public static readonly Font Big = new(Family, 14f, FontStyle.Bold);
    public static readonly Font Name = new(FamilyText, 10.5f, FontStyle.Bold);
    public static readonly Font Body = new(FamilyText, 9.5f);
    public static readonly Font Small = new(FamilyText, 9f);
    public static readonly Font Button = new(FamilyText, 10f, FontStyle.Bold);
    public static readonly Font Section = new(FamilyText, 8.5f, FontStyle.Bold);
    public static readonly Font Mono = new("Consolas", 9.5f);
    public static readonly Font Icons = new(Pick("Segoe Fluent Icons", "Segoe MDL2 Assets"), 12f);

    public const string GlyphAdd = "\uE710";
    public const string GlyphRefresh = "\uE72C";
    public const string GlyphDelete = "\uE74D";
    public const string GlyphSearch = "\uE721";
    public const string GlyphEdit = "\uE70F";
    public const string GlyphUnlock = "\uE785";
    public const string GlyphLock = "\uE72E";
    public const string GlyphFolder = "\uE838";
    public const string GlyphDownload = "\uE896";
    public const string GlyphSettings = "\uE713";

    static string Pick(params string[] names)
    {
        var installed = FontFamily.Families.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return names.FirstOrDefault(installed.Contains) ?? "Segoe UI";
    }

    public static Color Hex(string hex) => ColorTranslator.FromHtml(hex);

    public static int S(this Control c, float v) => (int)Math.Round(v * c.DeviceDpi / 96f);

    public static Color PingColor(int? ms) => ms is null or < 0 ? TextMuted : ms < 70 ? Good : ms < 130 ? Warning : Critical;
    public static string PingText(int? ms) => ms is null ? "…" : ms < 0 ? "—" : ms + " ms";

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void FillRound(Graphics g, Color c, RectangleF r, float radius)
    {
        using var path = Round(r, radius);
        using var b = new SolidBrush(c);
        g.FillPath(b, path);
    }

    public static void Text(Graphics g, string s, Font f, Color c, Rectangle r, TextFormatFlags flags = 0) =>
        TextRenderer.DrawText(g, s, f, r, c, flags | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);

    public static void Glyph(Graphics g, string glyph, Color c, Rectangle r) =>
        TextRenderer.DrawText(g, glyph, Icons, r, c, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding |
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);

    /// <summary>A small rounded tag like "Experimental". Returns its width.</summary>
    public static int Pill(Graphics g, string text, Color fg, Color bg, int x, int y, Control c)
    {
        int w = TextRenderer.MeasureText(text, Section).Width + c.S(14), h = c.S(22);
        FillRound(g, bg, new RectangleF(x, y, w, h), h / 2f);
        Text(g, text, Section, fg, new Rectangle(x, y, w, h), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        return w;
    }

    public static Color Mix(Color a, Color b, float t) =>
        Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string? app, string? idList);

    /// <summary>Dark title bar in the window color (Windows 11).</summary>
    public static void TitleBar(IntPtr hwnd)
    {
        int on = 1;
        DwmSetWindowAttribute(hwnd, 20, ref on, 4);
        int caption = ColorTranslator.ToWin32(Window);
        DwmSetWindowAttribute(hwnd, 35, ref caption, 4);
        DwmSetWindowAttribute(hwnd, 34, ref caption, 4);
    }

    public static void Scrollbars(Control c) { if (c.IsHandleCreated) SetWindowTheme(c.Handle, "DarkMode_Explorer", null); }
}
