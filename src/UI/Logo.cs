using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

namespace GSP;

/// <summary>GSP logo: a pixel-art server rack (navy cabinet, four drive bays, cyan lights), drawn on a 32x32 grid.</summary>
public static class Logo
{
    const int N = 32;
    static Bitmap? grid;

    static Color C(string hex) => ColorTranslator.FromHtml(hex);

    /// <summary>The 32x32 pixel art itself.</summary>
    static Bitmap Grid()
    {
        if (grid != null) return grid;
        var px = new Color?[N, N];
        void Set(int x, int y, Color c) { if (x >= 0 && y >= 0 && x < N && y < N) px[x, y] = c; }
        void Rect(int x0, int y0, int x1, int y1, Color c) { for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) Set(x, y, c); }

        Color top = C("#5C79B8"), topLit = C("#7896D6"), side = C("#25345A"), sideDark = C("#1E2B4B"),
              frame = C("#3A5288"), frameLit = C("#4C66A2"), frameDark = C("#2E4373"), inside = C("#0E1119"),
              unitDark = C("#2F333B"), unitDarkLit = C("#40454F"), unitLight = C("#6A707C"), unitLightLit = C("#8A909C"),
              vent = C("#14161B"), led = C("#3FE6FF"), ledGlow = C("#1F8FA8");

        int fx0 = 5, fx1 = 21, fy0 = 8, fy1 = 30, depth = 5;

        // Top: rows climb up and right
        for (int j = 1; j <= depth; j++) Rect(fx0 + j, fy0 - j, fx1 + j, fy0 - j, j == 1 ? topLit : top);
        // Side: columns climb as they go right
        for (int i = 1; i <= depth; i++) Rect(fx1 + i, fy0 - i + 1, fx1 + i, fy1 - i, i == depth ? sideDark : side);

        // Front frame + recess
        Rect(fx0, fy0, fx1, fy1, frame);
        Rect(fx0, fy0, fx1, fy0, frameLit);
        Rect(fx0, fy0, fx0, fy1, frameLit);
        Rect(fx0, fy1, fx1, fy1, frameDark);
        Rect(fx0 + 2, fy0 + 2, fx1 - 2, fy1 - 2, inside);

        // Four drive bays, dark / light / dark / light
        int[] bays = [fy0 + 3, fy0 + 8, fy0 + 13, fy0 + 18];
        for (int b = 0; b < bays.Length; b++)
        {
            int y = bays[b];
            bool light = b % 2 == 1;
            Color body = light ? unitLight : unitDark, lit = light ? unitLightLit : unitDarkLit;
            Rect(fx0 + 3, y, fx1 - 3, y + 3, body);
            Rect(fx0 + 3, y, fx1 - 3, y, lit);                       // top edge highlight
            Rect(fx0 + 3, y + 1, fx0 + 3, y + 3, vent);              // handle
            for (int vx = fx0 + 6; vx <= fx1 - 6; vx += 2)          // vent grid: two rows of square holes
            {
                Set(vx, y + 1, vent);
                Set(vx, y + 2, vent);
            }
            Set(fx1 - 4, y + 1, led);
            Set(fx1 - 4, y + 2, ledGlow);
        }

        // Outline everything in a dark ink
        var ink = C("#0B1020");
        var outline = new List<(int, int)>();
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                if (px[x, y] != null) continue;
                bool near = (x > 0 && px[x - 1, y] != null) || (x < N - 1 && px[x + 1, y] != null) ||
                            (y > 0 && px[x, y - 1] != null) || (y < N - 1 && px[x, y + 1] != null);
                if (near) outline.Add((x, y));
            }
        foreach (var (x, y) in outline) px[x, y] = ink;

        var bmp = new Bitmap(N, N, PixelFormat.Format32bppArgb);
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
                bmp.SetPixel(x, y, px[x, y] ?? Color.Transparent);
        return grid = bmp;
    }

    /// <summary>Crisp at multiples of 32 (nearest neighbor); other sizes are scaled down from a bigger crisp copy.</summary>
    public static void Draw(Graphics g, RectangleF r)
    {
        int size = (int)Math.Round(Math.Min(r.Width, r.Height));
        using var bmp = Render(size);
        var state = g.Save();
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(bmp, new RectangleF(r.X, r.Y, size, size));
        g.Restore(state);
    }

    public static Bitmap Render(int size)
    {
        var src = Grid();
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        g.PixelOffsetMode = PixelOffsetMode.Half;
        if (size % N == 0)
        {
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.DrawImage(src, new Rectangle(0, 0, size, size));
        }
        else
        {
            int big = (size / N + 1) * N * 2;
            using var crisp = new Bitmap(big, big, PixelFormat.Format32bppArgb);
            using (var cg = Graphics.FromImage(crisp))
            {
                cg.InterpolationMode = InterpolationMode.NearestNeighbor;
                cg.PixelOffsetMode = PixelOffsetMode.Half;
                cg.DrawImage(src, new Rectangle(0, 0, big, big));
            }
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(crisp, new Rectangle(0, 0, size, size));
        }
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
