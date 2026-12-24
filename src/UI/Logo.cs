using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace GSP;

/// <summary>GSP logo: a server with one bay picked, white on a rounded navy tile (same style as Encore and LightningTune).</summary>
public static class Logo
{
    static Color C(string hex) => ColorTranslator.FromHtml(hex);

    static readonly Color TileTop = C("#4C66A2"), TileBottom = C("#1E2B4B"), Picked = C("#25345A");
    static Bitmap? last;

    /// <summary>White with a bit of the picked navy in it.</summary>
    static Color Tint(double a) => Color.FromArgb((int)(255 + (Picked.R - 255) * a), (int)(255 + (Picked.G - 255) * a), (int)(255 + (Picked.B - 255) * a));

    public static void Draw(Graphics g, RectangleF r)
    {
        int size = (int)Math.Round(Math.Min(r.Width, r.Height));
        if (last?.Width != size) { last?.Dispose(); last = Render(size); }
        g.DrawImage(last, new Rectangle((int)Math.Round(r.X), (int)Math.Round(r.Y), size, size));
    }

    /// <summary>Drawn 8 times bigger on a 100x100 grid, then scaled down.</summary>
    public static Bitmap Render(int size)
    {
        int big = size * 8;
        using var server = new Bitmap(big, big, PixelFormat.Format32bppArgb);
        using (var g = Canvas(server))
        {
            if (size < 28) SmallServer(g, size); else Server(g);
        }

        using var all = new Bitmap(big, big, PixelFormat.Format32bppArgb);
        using (var g = Canvas(all))
        {
            float m = size >= 32 ? 3 : 0;   // a hair of margin at bigger sizes
            using var tile = Round(m, m, 100 - 2 * m, 100 - 2 * m, 23);
            using var b = new LinearGradientBrush(new RectangleF(-1, -1, 102, 102), TileTop, TileBottom, 70f);
            g.FillPath(b, tile);
            g.ResetTransform();
            g.PixelOffsetMode = PixelOffsetMode.Default;
            g.DrawImage(server, new Rectangle(0, 0, big, big));
        }

        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        using (var ia = new ImageAttributes())
        {
            ia.SetWrapMode(WrapMode.TileFlipXY);   // no see-through line at the edges
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(all, new Rectangle(0, 0, size, size), 0, 0, big, big, GraphicsUnit.Pixel, ia);
        }
        return bmp;
    }

    static Graphics Canvas(Bitmap bmp)
    {
        var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.ScaleTransform(bmp.Width / 100f, bmp.Height / 100f);
        return g;
    }

    /// <summary>Four bays, the second one picked.</summary>
    static void Server(Graphics g)
    {
        const float depth = 12.5f, w = 44, h = 52, x = 50 - (w + depth) / 2, y = 50 - (h - depth) / 2;
        Box(g, x, y, w, h, depth, 5, 2.2f);

        const float bay = 8.6f, gap = (h - 4 * bay) / 5;
        for (int i = 0; i < 4; i++)
        {
            float by = y + gap + i * (bay + gap);
            Fill(g, i == 1 ? Picked : Tint(0.32), x + 5, by, w - 10, bay, 2.6f);
            g.FillEllipse(Brushes.White, x + w - 12.4f, by + bay / 2 - 2.1f, 4.2f, 4.2f);
        }
    }

    /// <summary>Tray and title bar sizes: three bays on whole pixels, or they get blurry.</summary>
    static void SmallServer(Graphics g, int size)
    {
        float px = 100f / size;
        int left = (int)MathF.Round(size * 0.22f), wide = (int)MathF.Round(size * 0.66f) - left, depth = (int)MathF.Round(size * 0.12f);
        int bay = size < 24 ? 1 : 2, mid = size < 20 ? 2 : 3, high = 4 + 2 * bay + mid;   // one pixel around and between the bays
        int top = (size - high - depth) / 2 + depth;

        Box(g, left * px, top * px, wide * px, high * px, depth * px, 0, 0);
        void Bay(int down, int tall, Color c) => Fill(g, c, (left + 1) * px, (top + down) * px, (wide - 2) * px, tall * px, 0);
        Bay(1, bay, Tint(0.42));
        Bay(2 + bay, mid, Picked);
        Bay(3 + bay + mid, bay, Tint(0.42));
    }

    /// <summary>A box seen from the front, going back up and right. gap = the see-through line between its faces.</summary>
    static void Box(Graphics g, float x, float y, float w, float h, float depth, float r, float gap)
    {
        // Outline of the whole box: the front, the same shape moved back, and what's between them
        using var body = new GraphicsPath(FillMode.Winding);
        using (var front = Round(x, y, w, h, r)) body.AddPath(front, false);
        using (var back = Round(x + depth, y - depth, w, h, r)) body.AddPath(back, false);
        float k = r * (1 - MathF.Sqrt(0.5f));
        body.AddPolygon(new PointF[] { new(x + k, y + k), new(x + k + depth, y + k - depth), new(x + w - k + depth, y + h - k - depth), new(x + w - k, y + h - k) });

        using (var side = new SolidBrush(Tint(0.40))) g.FillPath(side, body);

        // The top is everything above the line from the front's top right corner to the back's
        float e = x + w + y;
        var state = g.Save();
        using (var above = new GraphicsPath())
        {
            above.AddPolygon(new PointF[] { new(-100, -100), new(e + 100, -100), new(-100, e + 100) });
            g.SetClip(above);
            using var top = new SolidBrush(Tint(0.14));
            g.FillPath(top, body);
        }
        g.Restore(state);

        if (gap > 0)
        {
            g.CompositingMode = CompositingMode.SourceCopy;
            Fill(g, Color.Transparent, x - gap, y - gap, w + 2 * gap, h + 2 * gap, r + gap);
            using (var cut = new Pen(Color.Transparent, gap)) g.DrawLine(cut, x + w - 1, y + 1, x + w + depth + 4, y - depth - 4);
            g.CompositingMode = CompositingMode.SourceOver;
        }
        Fill(g, Color.White, x, y, w, h, r);
    }

    static void Fill(Graphics g, Color c, float x, float y, float w, float h, float r)
    {
        using var b = new SolidBrush(c);
        using var p = Round(x, y, w, h, r);
        g.FillPath(b, p);
    }

    static GraphicsPath Round(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath();
        if (r <= 0) { p.AddRectangle(new RectangleF(x, y, w, h)); return p; }
        float d = 2 * r;
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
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
        using (var light = new SolidBrush(Color.FromArgb(0xF3, 0xF3, 0xF3))) g.FillRectangle(light, 560, 0, 200, 320);
        int x = 20;
        foreach (var sz in sizes) { using var b = Render(sz); g.DrawImageUnscaled(b, x, 290 - sz); x += sz + 20; }
        int lx = 580;
        foreach (var sz in new[] { 48, 32, 16 }) { using var b = Render(sz); g.DrawImageUnscaled(b, lx, 290 - sz); lx += sz + 14; }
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
