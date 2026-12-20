using System.Drawing.Drawing2D;

namespace GSP;

/// <summary>Base for custom-painted controls: double buffered, anti-aliased.</summary>
public abstract class PaintedControl : Control
{
    protected Color Bg = Theme.Window;

    protected PaintedControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                 ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Theme.Window;
    }

    protected Graphics Prep(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        return g;
    }
}

public sealed class FlatButton : PaintedControl
{
    public bool Primary { get; init; }
    public bool Danger { get; init; }
    public string? Glyph { get; set; }
    /// <summary>Small accent dot in the corner (update out).</summary>
    public bool Dot { get; set; }
    public Color Surface { get => Bg; set { Bg = value; BackColor = value; } }
    bool hover, down;

    public FlatButton() { Cursor = Cursors.Hand; Font = Theme.Button; }

    public Size Measure()
    {
        if (string.IsNullOrEmpty(Text)) return new(this.S(38), this.S(38));
        int w = TextRenderer.MeasureText(Text, Font).Width + this.S(36);
        if (Glyph != null) w += this.S(24);
        return new(w, this.S(38));
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = down = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        Color bg, fg;
        if (Primary)
        {
            bg = !Enabled ? Theme.AccentDisabled : down ? Theme.AccentButtonDown : hover ? Theme.AccentButtonHover : Theme.AccentButton;
            fg = Enabled ? Color.White : Theme.TextMuted;
        }
        else
        {
            bg = !Enabled ? Theme.Card : down ? Theme.ButtonDown : hover ? Theme.ButtonHover : Theme.ButtonBg;
            fg = !Enabled ? Theme.TextMuted : Danger ? Theme.Critical : Theme.TextPrimary;
        }
        Theme.FillRound(g, bg, new RectangleF(0, 0, Width - 1, Height - 1), this.S(9));
        if (Dot)
        {
            float d = this.S(8);
            var dr = new RectangleF(Width - d - this.S(3), this.S(3), d, d);
            using (var ring = new SolidBrush(bg)) g.FillEllipse(ring, RectangleF.Inflate(dr, this.S(2), this.S(2)));
            using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, dr);
        }
        if (Glyph == null) { Theme.Text(g, Text, Font, fg, ClientRectangle, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); return; }
        if (string.IsNullOrEmpty(Text)) { Theme.Glyph(g, Glyph, fg, ClientRectangle); return; }
        int textW = TextRenderer.MeasureText(Text, Font).Width;
        int x = (Width - (this.S(26) + textW)) / 2;
        Theme.Glyph(g, Glyph, fg, new Rectangle(x, 0, this.S(20), Height));
        Theme.Text(g, Text, Font, fg, new Rectangle(x + this.S(26), 0, textW + this.S(4), Height), TextFormatFlags.VerticalCenter);
    }
}

/// <summary>Draws a check box, ticked or not.</summary>
public static class Check
{
    public static void Draw(Graphics g, Rectangle r, bool on, Control c)
    {
        if (on)
        {
            Theme.FillRound(g, Theme.Accent, r, c.S(5));
            using var pen = new Pen(Color.White, c.S(2f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, [
                new PointF(r.X + r.Width * 0.24f, r.Y + r.Height * 0.52f),
                new PointF(r.X + r.Width * 0.43f, r.Y + r.Height * 0.70f),
                new PointF(r.X + r.Width * 0.77f, r.Y + r.Height * 0.32f)]);
        }
        else
        {
            using var path = Theme.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), c.S(5));
            using var pen = new Pen(Theme.CheckBorder, c.S(1.5f));
            g.DrawPath(pen, path);
        }
    }
}

/// <summary>Scroll state shared by the painted lists: wheel, and a thin thumb you can drag.</summary>
public abstract class ScrollList : PaintedControl
{
    protected int Offset;
    protected abstract int ContentHeight { get; }
    protected virtual int Top0 => 0;
    int ViewH => Height - Top0;
    int MaxOffset => Math.Max(0, ContentHeight - ViewH);
    int dragFrom = -1, dragOffset;

    protected void Clamp() => Offset = Math.Clamp(Offset, 0, MaxOffset);

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        Offset -= e.Delta / 120 * this.S(48);
        Clamp();
        Invalidate();
        base.OnMouseWheel(e);
    }

    protected override void OnResize(EventArgs e) { Clamp(); base.OnResize(e); }
    protected override void OnMouseEnter(EventArgs e) { Focus(); base.OnMouseEnter(e); }

    Rectangle Thumb()
    {
        if (MaxOffset == 0) return Rectangle.Empty;
        int h = Math.Max(this.S(30), ViewH * ViewH / ContentHeight);
        int y = Top0 + (ViewH - h) * Offset / MaxOffset;
        return new Rectangle(Width - this.S(7), y, this.S(4), h);
    }

    protected bool ThumbMouseDown(MouseEventArgs e)
    {
        var t = Thumb();
        if (t.IsEmpty || e.X < Width - this.S(14)) return false;
        dragFrom = e.Y; dragOffset = Offset;
        Capture = true;
        return true;
    }

    protected bool ThumbMouseMove(MouseEventArgs e)
    {
        if (dragFrom < 0) return false;
        var t = Thumb();
        int track = ViewH - t.Height;
        if (track > 0) { Offset = dragOffset + (e.Y - dragFrom) * MaxOffset / track; Clamp(); Invalidate(); }
        return true;
    }

    protected override void OnMouseUp(MouseEventArgs e) { dragFrom = -1; Capture = false; base.OnMouseUp(e); }

    protected void DrawThumb(Graphics g)
    {
        var t = Thumb();
        if (!t.IsEmpty) Theme.FillRound(g, Theme.ButtonHover, t, t.Width / 2f);
    }
}

/// <summary>Sidebar list of your games: icon, name, lock state.</summary>
public sealed class GameList : ScrollList
{
    public List<GameEntry> Games = [];
    public int Selected = -1;
    public event Action? SelectedChanged;
    int hover = -1;
    int RowH => this.S(60);
    static readonly Dictionary<string, Bitmap?> Icons = new(StringComparer.OrdinalIgnoreCase);

    public GameList() { Bg = Theme.Sidebar; BackColor = Bg; }

    protected override int ContentHeight => Games.Count * RowH;

    public static Bitmap? IconFor(string exe)
    {
        if (Icons.TryGetValue(exe, out var b)) return b;
        try { using var ic = File.Exists(exe) ? Icon.ExtractAssociatedIcon(exe) : null; b = ic?.ToBitmap(); }
        catch { b = null; }
        return Icons[exe] = b;
    }

    public static void DrawIcon(Graphics g, GameEntry game, Rectangle r, Control c)
    {
        var bmp = IconFor(game.ExePath);
        if (bmp != null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(bmp, r);
            return;
        }
        Theme.FillRound(g, Theme.ButtonHover, r, c.S(8));
        Theme.Text(g, game.Name.Length > 0 ? game.Name[..1].ToUpperInvariant() : "?", Theme.Name, Theme.TextPrimary, r,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        int pad = this.S(10);
        for (int i = 0; i < Games.Count; i++)
        {
            int y = i * RowH - Offset;
            if (y + RowH < 0 || y > Height) continue;
            var game = Games[i];
            var row = new Rectangle(pad, y + this.S(3), Width - pad * 2, RowH - this.S(6));
            if (i == Selected) Theme.FillRound(g, Theme.Selected, row, this.S(10));
            else if (i == hover) Theme.FillRound(g, Theme.CardHover, row, this.S(10));
            int ic = this.S(32);
            DrawIcon(g, game, new Rectangle(row.X + this.S(10), row.Y + (row.Height - ic) / 2, ic, ic), this);
            int tx = row.X + this.S(52);
            int tw = row.Right - tx - this.S(10);
            Theme.Text(g, game.Name, Theme.Name, Theme.TextPrimary, new Rectangle(tx, row.Y + this.S(7), tw, this.S(22)));
            string status = !game.Locked ? "All servers" : game.AllowedNames.Count == 1 ? game.AllowedNames[0] : $"{game.AllowedNames.Count} servers";
            var sc = game.Locked ? Theme.Accent : Theme.TextMuted;
            if (game.Locked)
            {
                int d = this.S(7);
                using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, tx, row.Y + this.S(35), d, d);
                Theme.Text(g, status, Theme.Small, sc, new Rectangle(tx + d + this.S(6), row.Y + this.S(29), tw - d - this.S(6), this.S(20)));
            }
            else Theme.Text(g, status, Theme.Small, sc, new Rectangle(tx, row.Y + this.S(29), tw, this.S(20)));
        }
        DrawThumb(g);
    }

    int RowAt(int y) { int i = (y + Offset) / RowH; return i >= 0 && i < Games.Count ? i : -1; }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (ThumbMouseMove(e)) return;
        int h = RowAt(e.Y);
        if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (ThumbMouseDown(e)) return;
        int i = RowAt(e.Y);
        if (i >= 0 && i != Selected) { Selected = i; Invalidate(); SelectedChanged?.Invoke(); }
        base.OnMouseDown(e);
    }

    public void Reload() { Clamp(); Invalidate(); }
}

/// <summary>The server table: tick the ones you want to play on.</summary>
public sealed class ServerList : ScrollList
{
    public List<Server> Servers = [];
    public HashSet<string> Ticked = [];
    /// <summary>Allowed by the current lock (empty = nothing locked).</summary>
    public HashSet<string> Live = [];
    public string Empty = "";
    public event Action? TickedChanged;
    int hover = -1;
    int RowH => this.S(52);
    int HeadH => this.S(34);
    protected override int Top0 => HeadH;
    protected override int ContentHeight => Servers.Count * RowH;

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prep(e);
        int pingW = this.S(80), statusW = this.S(110), pad = this.S(14);
        // Header
        Theme.Text(g, "SERVER", Theme.Section, Theme.TextMuted, new Rectangle(pad + this.S(36), 0, this.S(200), HeadH), TextFormatFlags.VerticalCenter);
        Theme.Text(g, "STATUS", Theme.Section, Theme.TextMuted, new Rectangle(Width - pad - pingW - statusW, 0, statusW, HeadH), TextFormatFlags.VerticalCenter);
        Theme.Text(g, "PING", Theme.Section, Theme.TextMuted, new Rectangle(Width - pad - pingW, 0, pingW - this.S(6), HeadH), TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
        using (var p = new Pen(Theme.Divider)) g.DrawLine(p, 0, HeadH - 1, Width, HeadH - 1);

        if (Servers.Count == 0)
        {
            Theme.Text(g, Empty, Theme.Body, Theme.TextSecondary, new Rectangle(0, HeadH, Width, this.S(80)), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        g.SetClip(new Rectangle(0, HeadH, Width, Height - HeadH));
        for (int i = 0; i < Servers.Count; i++)
        {
            int y = HeadH + i * RowH - Offset;
            if (y + RowH < HeadH || y > Height) continue;
            var s = Servers[i];
            var row = new Rectangle(0, y, Width - this.S(10), RowH);
            if (i == hover) Theme.FillRound(g, Theme.CardHover, new RectangleF(row.X, row.Y + 2, row.Width, row.Height - 4), this.S(8));
            int cb = this.S(18);
            Check.Draw(g, new Rectangle(pad, y + (RowH - cb) / 2, cb, cb), Ticked.Contains(s.Id), this);
            int tx = pad + this.S(36), tw = row.Width - tx - pingW - statusW - pad;
            Theme.Text(g, s.Name, Theme.Name, Theme.TextPrimary, new Rectangle(tx, y + this.S(7), tw, this.S(22)));
            Theme.Text(g, s.Place, Theme.Small, Theme.TextSecondary, new Rectangle(tx, y + this.S(27), tw, this.S(18)));

            if (Live.Count > 0)
            {
                bool allowed = Live.Contains(s.Id);
                Theme.Pill(g, allowed ? "Allowed" : "Blocked", allowed ? Theme.Good : Theme.Critical,
                    Theme.Mix(Theme.Window, allowed ? Theme.Good : Theme.Critical, 0.16f), Width - pad - pingW - statusW, y + (RowH - this.S(22)) / 2, this);
            }
            Theme.Text(g, (s.Approx && s.Ping > 0 ? "~" : "") + Theme.PingText(s.Ping), Theme.Name, Theme.PingColor(s.Ping),
                new Rectangle(Width - pad - pingW, y, pingW - this.S(6), RowH), TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            if (i < Servers.Count - 1)
                using (var p = new Pen(Theme.Divider)) g.DrawLine(p, pad, y + RowH - 1, row.Right - pad, y + RowH - 1);
        }
        g.ResetClip();
        DrawThumb(g);
    }

    int RowAt(int y) { if (y < HeadH) return -1; int i = (y - HeadH + Offset) / RowH; return i >= 0 && i < Servers.Count ? i : -1; }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (ThumbMouseMove(e)) return;
        int h = RowAt(e.Y);
        if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (ThumbMouseDown(e)) return;
        int i = RowAt(e.Y);
        if (i >= 0)
        {
            var id = Servers[i].Id;
            if (!Ticked.Remove(id)) Ticked.Add(id);
            Invalidate();
            TickedChanged?.Invoke();
        }
        base.OnMouseDown(e);
    }

    public void Reset() { Offset = 0; Invalidate(); }
}

/// <summary>Dark text box with a matching border.</summary>
public sealed class Field : Panel
{
    public readonly TextBox Box = new() { BorderStyle = BorderStyle.None, BackColor = Theme.Field, ForeColor = Theme.TextPrimary, Font = Theme.Body };

    public Field(bool multiline = false)
    {
        BackColor = Theme.Field;
        Padding = new Padding(10, 8, 6, 6);
        Box.Multiline = multiline;
        if (multiline) { Box.ScrollBars = ScrollBars.Vertical; Box.Font = Theme.Mono; Box.AcceptsReturn = true; }
        Box.Dock = DockStyle.Fill;
        Controls.Add(Box);
        Box.HandleCreated += (_, _) => Theme.Scrollbars(Box);
    }

    #pragma warning disable CS8765
    public override string Text { get => Box.Text; set => Box.Text = value ?? ""; }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var p = new Pen(Theme.Divider);
        e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
    }
}
