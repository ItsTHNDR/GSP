using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace GSP;

/// <summary>GSP logo: an indigo tile with a white map pin and signal waves.</summary>
public static class Logo
{
    static readonly Color TileTop = ColorTranslator.FromHtml("#7C8CFF"), TileBottom = ColorTranslator.FromHtml("#3F3FC2");

    public static void Draw(Graphics g, RectangleF r)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        float s = r.Width;
        using (var path = Theme.Round(r, s * 0.22f))
        using (var b = new LinearGradientBrush(r, TileTop, TileBottom, 90f))
            g.FillPath(b, path);

        // Pin: circle head + point, with a hole
        float cx = r.X + s * 0.42f, cy = r.Y + s * 0.42f, rad = s * 0.2f;
        using var pin = new GraphicsPath();
        pin.AddArc(cx - rad, cy - rad, rad * 2, rad * 2, 150, 240);
        pin.AddLine(cx + rad * 0.87f, cy + rad * 0.5f, cx, r.Y + s * 0.84f);
        pin.CloseFigure();
        if (s >= 32)
        {
            using var sp = (GraphicsPath)pin.Clone();
            using var m = new Matrix(); m.Translate(s * 0.02f, s * 0.03f); sp.Transform(m);
            using var sb = new SolidBrush(Color.FromArgb(55, 0, 0, 0));
            g.FillPath(sb, sp);
        }
        using (var w = new SolidBrush(Color.White)) g.FillPath(w, pin);
        float hole = rad * 0.45f;
        using (var hb = new SolidBrush(Color.FromArgb(0x55, 0x5F, 0xE0))) g.FillEllipse(hb, cx - hole, cy - hole, hole * 2, hole * 2);

        // Signal waves top right
        if (s >= 20)
        {
            using var pen = new Pen(Color.White, Math.Max(1.5f, s * 0.055f)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            float ox = r.X + s * 0.58f, oy = r.Y + s * 0.30f;
            g.DrawArc(pen, ox - s * 0.04f, oy - s * 0.14f, s * 0.22f, s * 0.22f, -60, 90);
            if (s >= 28) { pen.Color = Color.FromArgb(200, 255, 255, 255); g.DrawArc(pen, ox - s * 0.06f, oy - s * 0.26f, s * 0.40f, s * 0.40f, -60, 90); }
        }
    }

    public static Bitmap Render(int size)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        float m = size >= 32 ? size * 0.03f : 0;
        Draw(g, new RectangleF(m, m, size - 2 * m - 0.5f, size - 2 * m - 0.5f));
        return bmp;
    }

    public static void WriteIco(string path)
    {
        int[] sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256];
        var frames = sizes.Select(sz => { using var b = Render(sz); using var ms = new MemoryStream(); b.Save(ms, ImageFormat.Png); return ms.ToArray(); }).ToList();
        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);
        w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
        int offset = 6 + 16 * sizes.Length;
        for (int i = 0; i < sizes.Length; i++)
        {
            w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i])); w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
            w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
            w.Write(frames[i].Length); w.Write(offset);
            offset += frames[i].Length;
        }
        foreach (var f in frames) w.Write(f);
    }

    public static void WritePreview(string path)
    {
        int[] sizes = [256, 128, 64, 48, 32, 24, 16];
        using var sheet = new Bitmap(760, 320);
        using var g = Graphics.FromImage(sheet);
        g.Clear(Color.FromArgb(0x14, 0x14, 0x14));
        int x = 20;
        foreach (var sz in sizes) { using var b = Render(sz); g.DrawImageUnscaled(b, x, 290 - sz); x += sz + 20; }
        sheet.Save(path, ImageFormat.Png);
    }
}

public static class AppIcon
{
    static Icon? icon;
    public static Icon? Get()
    {
        if (icon != null) return icon;
        try
        {
            using var s = typeof(AppIcon).Assembly.GetManifestResourceStream("app.ico");
            if (s != null) icon = new Icon(s);
        }
        catch { }
        return icon;
    }
}
