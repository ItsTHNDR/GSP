namespace GSP;

/// <summary>Base for GSP's dark dialogs.</summary>
public abstract class DarkDialog : Form
{
    protected const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;
    protected override bool ShowWithoutActivation => Program.Shooting;

    protected DarkDialog()
    {
        Text = "GSP";
        Icon = AppIcon.Get() ?? Icon;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Window;
        ForeColor = Theme.TextPrimary;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.TitleBar(Handle); }

    protected int TextH(string s, Font f, int w) => TextRenderer.MeasureText(s, f, new Size(w, int.MaxValue), Wrap).Height;

    /// <summary>Buttons right-aligned along the bottom, last one rightmost.</summary>
    protected void ButtonsRow(int bottomPad, params FlatButton[] buttons)
    {
        int x = ClientSize.Width - bottomPad;
        foreach (var b in buttons.Reverse())
        {
            b.Size = b.Measure();
            x -= b.Width;
            b.Location = new Point(x, ClientSize.Height - bottomPad - b.Height);
            x -= this.S(10);
            Controls.Add(b);
        }
    }
}

/// <summary>Title, text, optional amber warning, and buttons. Result = index of the button clicked (-1 = closed).</summary>
public sealed class MessageDialog : DarkDialog
{
    readonly string title, body;
    readonly string? warning;
    readonly int bodyH, warnH;
    public int Choice { get; private set; } = -1;

    public MessageDialog(string title, string body, string? warning, params string[] buttons)
    {
        this.title = title; this.body = body; this.warning = warning;
        int p = this.S(24);
        int width = body.Length + (warning?.Length ?? 0) > 140 ? this.S(540) : this.S(450);
        width = Math.Max(width, TextRenderer.MeasureText(title, Theme.Title).Width + p * 2 + this.S(8));
        int w = width - p * 2;
        bodyH = TextH(body, Theme.Body, w);
        warnH = warning == null ? 0 : TextH(warning, Theme.Body, w - this.S(16)) + this.S(14);
        ClientSize = new Size(width, this.S(64) + bodyH + warnH + this.S(28) + this.S(38) + p);
        var btns = buttons.Select((t, i) =>
        {
            var b = new FlatButton { Text = t, Primary = i == buttons.Length - 1 };
            int idx = i;
            b.Click += (_, _) => { Choice = idx; DialogResult = DialogResult.OK; Close(); };
            return b;
        }).ToArray();
        ButtonsRow(p, btns);
    }

    public static int Show(IWin32Window? owner, string title, string body, string? warning, params string[] buttons)
    {
        using var d = new MessageDialog(title, body, warning, buttons);
        d.ShowDialog(owner);
        return d.Choice;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int p = this.S(24), w = ClientSize.Width - p * 2;
        Theme.Text(g, title, Theme.Title, Theme.TextPrimary, new Rectangle(p, this.S(20), w, this.S(34)));
        TextRenderer.DrawText(g, body, Theme.Body, new Rectangle(p, this.S(64), w, bodyH), Theme.TextSecondary, Wrap);
        if (warning != null)
        {
            int d = this.S(8), y = this.S(64) + bodyH + this.S(14);
            using (var b = new SolidBrush(Theme.Warning)) g.FillEllipse(b, p, y + this.S(6), d, d);
            TextRenderer.DrawText(g, warning, Theme.Body, new Rectangle(p + d + this.S(8), y, w - d - this.S(8), warnH), Theme.TextPrimary, Wrap);
        }
    }
}

/// <summary>A game GSP doesn't know: name it and say how it finds servers.</summary>
public sealed class UnknownGameDialog : DarkDialog
{
    sealed record Option(NetKind Kind, string Title, string Desc);
    static readonly Option[] Options =
    [
        new(NetKind.SteamRelays, "Valve relays", "Steam games that use Valve's relay network. Needs the Steam app id."),
        new(NetKind.GameLift, "AWS GameLift", "Games that pick a region by pinging Amazon GameLift."),
        new(NetKind.Custom, "My own list", "You type the servers: a name and its IPs or ranges."),
    ];

    readonly Field name = new();
    readonly Field appId = new();
    int picked;
    readonly int optTop, optH;
    public GameEntry? Result { get; private set; }
    readonly string exe;

    public UnknownGameDialog(string exe)
    {
        this.exe = exe;
        int p = this.S(24), w = this.S(480);
        optH = this.S(58);
        ClientSize = new Size(w + p * 2, 10);
        string product = "";
        try { product = System.Diagnostics.FileVersionInfo.GetVersionInfo(exe).ProductName?.Trim() ?? ""; } catch { }
        name.Text = product.Length > 0 ? product : Path.GetFileNameWithoutExtension(exe);
        name.SetBounds(p, this.S(110), w, this.S(34));
        Controls.Add(name);
        optTop = this.S(176);
        int idTop = optTop + Options.Length * (optH + this.S(8)) + this.S(4);
        int id = Steam.AppIdFor(exe);
        appId.Text = id > 0 ? id.ToString() : "";
        appId.SetBounds(p + this.S(120), idTop, this.S(140), this.S(34));
        Controls.Add(appId);
        ClientSize = new Size(w + p * 2, idTop + this.S(34) + this.S(30) + this.S(38) + p);
        var cancel = new FlatButton { Text = "Cancel" };
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        var ok = new FlatButton { Text = "Add Game", Primary = true };
        ok.Click += (_, _) => Done();
        ButtonsRow(p, cancel, ok);
        picked = id > 0 ? 0 : 2;
        UpdateId();
    }

    void UpdateId() { appId.Visible = Options[picked].Kind == NetKind.SteamRelays; Invalidate(); }

    void Done()
    {
        var kind = Options[picked].Kind;
        int id = 0;
        if (kind == NetKind.SteamRelays && (!int.TryParse(appId.Text.Trim(), out id) || id <= 0))
        {
            MessageDialog.Show(this, "App id needed", "Type the game's Steam app id. It's the number in the game's Steam store link.", null, "OK");
            return;
        }
        var g = new GameEntry { Name = name.Text.Trim().Length > 0 ? name.Text.Trim() : Path.GetFileNameWithoutExtension(exe), ExePath = exe, Kind = kind, SteamAppId = id };
        if (kind == NetKind.Custom)
        {
            using var c = new CustomServersDialog(g);
            if (c.ShowDialog(this) != DialogResult.OK) return;
        }
        Result = g;
        DialogResult = DialogResult.OK;
        Close();
    }

    Rectangle OptRect(int i) => new(this.S(24), optTop + i * (optH + this.S(8)), ClientSize.Width - this.S(48), optH);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        for (int i = 0; i < Options.Length; i++)
            if (OptRect(i).Contains(e.Location)) { picked = i; UpdateId(); }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        Cursor = Enumerable.Range(0, Options.Length).Any(i => OptRect(i).Contains(e.Location)) ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int p = this.S(24), w = ClientSize.Width - p * 2;
        Theme.Text(g, "New game", Theme.Title, Theme.TextPrimary, new Rectangle(p, this.S(20), w, this.S(34)));
        Theme.Text(g, "GSP doesn't know this one yet. Tell it how the game finds servers.", Theme.Body, Theme.TextSecondary, new Rectangle(p, this.S(56), w, this.S(22)));
        Theme.Text(g, "NAME", Theme.Section, Theme.TextMuted, new Rectangle(p, this.S(88), w, this.S(18)));
        Theme.Text(g, "NETWORK", Theme.Section, Theme.TextMuted, new Rectangle(p, this.S(154), w, this.S(18)));
        for (int i = 0; i < Options.Length; i++)
        {
            var r = OptRect(i);
            bool on = i == picked;
            Theme.FillRound(g, on ? Theme.Selected : Theme.Card, r, this.S(10));
            if (on) using (var path = Theme.Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), this.S(10))) using (var pen = new Pen(Theme.Accent, this.S(1.5f))) g.DrawPath(pen, path);
            int d = this.S(16);
            var c = new Rectangle(r.X + this.S(14), r.Y + (r.Height - d) / 2, d, d);
            using (var pen = new Pen(on ? Theme.Accent : Theme.CheckBorder, this.S(1.5f))) g.DrawEllipse(pen, c);
            if (on) using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, Rectangle.Inflate(c, -this.S(4), -this.S(4)));
            Theme.Text(g, Options[i].Title, Theme.Name, Theme.TextPrimary, new Rectangle(r.X + this.S(42), r.Y + this.S(8), r.Width - this.S(52), this.S(22)));
            Theme.Text(g, Options[i].Desc, Theme.Small, Theme.TextSecondary, new Rectangle(r.X + this.S(42), r.Y + this.S(30), r.Width - this.S(52), this.S(20)));
        }
        if (appId.Visible)
            Theme.Text(g, "Steam app id", Theme.Body, Theme.TextSecondary, new Rectangle(p, appId.Top, this.S(116), appId.Height), TextFormatFlags.VerticalCenter);
    }
}

/// <summary>Type your own servers, one per line: "Name: 1.2.3.4, 5.6.7.0/24".</summary>
public sealed class CustomServersDialog : DarkDialog
{
    readonly Field box = new(multiline: true);
    readonly GameEntry game;

    public CustomServersDialog(GameEntry g)
    {
        game = g;
        int p = this.S(24), w = this.S(520);
        box.SetBounds(p, this.S(112), w, this.S(230));
        box.Text = string.Join("\r\n", g.Custom.Select(c => $"{c.Name}: {c.Addresses}"));
        Controls.Add(box);
        ClientSize = new Size(w + p * 2, this.S(112) + this.S(230) + this.S(24) + this.S(38) + p);
        var cancel = new FlatButton { Text = "Cancel" };
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        var ok = new FlatButton { Text = "Save", Primary = true };
        ok.Click += (_, _) => Save();
        ButtonsRow(p, cancel, ok);
    }

    void Save()
    {
        var list = new List<CustomServer>();
        var bad = new List<string>();
        foreach (var raw in box.Text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            int c = line.IndexOf(':');
            // IPv6 has colons too, so the name is only what comes before ": " or the first colon when no space follows it
            int sep = line.IndexOf(": ", StringComparison.Ordinal);
            if (sep < 0) sep = c;
            if (sep <= 0) { bad.Add(line); continue; }
            var name = line[..sep].Trim();
            var addrs = Addr.Split(line[(sep + 1)..]);
            if (addrs.Count == 0) { bad.Add(line); continue; }
            list.Add(new CustomServer { Name = name, Addresses = string.Join(", ", addrs) });
        }
        if (list.Count < 2)
        {
            MessageDialog.Show(this, "Need two servers", "Add at least two lines, so there's something to pick between.", null, "OK");
            return;
        }
        if (bad.Count > 0)
        {
            MessageDialog.Show(this, "Couldn't read some lines", "Use Name: address, address\n\n" + string.Join("\n", bad.Take(5)), null, "OK");
            return;
        }
        game.Custom = list;
        DialogResult = DialogResult.OK;
        Close();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        int p = this.S(24), w = ClientSize.Width - p * 2;
        Theme.Text(g, "Servers", Theme.Title, Theme.TextPrimary, new Rectangle(p, this.S(20), w, this.S(34)));
        TextRenderer.DrawText(g, "One server per line: a name, a colon, then IPs, ranges or CIDRs. Host names go to the hosts file.\nExample:  Europe: 185.60.112.0/22, 5.42.168.0-5.42.175.255",
            Theme.Body, new Rectangle(p, this.S(58), w, this.S(46)), Theme.TextSecondary, Wrap);
    }
}

/// <summary>GSP's settings: switches you flip on or off.</summary>
public sealed class SettingsDialog : DarkDialog
{
    sealed record Option(string Title, string Desc, Func<bool> Get, Action<bool> Set);
    readonly Option[] options;
    readonly int rowTop, rowH, moreTop;

    public SettingsDialog()
    {
        var cfg = AppSettings.Current;
        options =
        [
            new("Unblock when GSP closes", "Every game goes back to normal when you close GSP.",
                () => cfg.UnblockOnClose, v => cfg.UnblockOnClose = v),
        ];
        int p = this.S(24);
        rowTop = this.S(70);
        rowH = this.S(64);
        moreTop = rowTop + options.Length * (rowH + this.S(8)) + this.S(14);
        ClientSize = new Size(this.S(480), moreTop + this.S(28) + MoreApp.All.Length * (rowH + this.S(8)) + this.S(16) + this.S(38) + p);
        for (int i = 0; i < MoreApp.All.Length; i++)
        {
            var app = MoreApp.All[i];
            var get = new FlatButton { Text = "Get", Surface = Theme.Card };
            get.Size = get.Measure();
            var r = MoreRow(i);
            get.Location = new Point(r.Right - this.S(14) - get.Width, r.Y + (r.Height - get.Height) / 2);
            get.Click += (_, _) => { if (!app.Open()) MessageDialog.Show(this, "Couldn't open the browser", app.Page, null, "OK"); };
            Controls.Add(get);
        }
        var done = new FlatButton { Text = "Done", Primary = true };
        done.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        ButtonsRow(p, done);
    }

    Rectangle Row(int i) => new(this.S(24), rowTop + i * (rowH + this.S(8)), ClientSize.Width - this.S(48), rowH);
    Rectangle MoreRow(int i) => new(this.S(24), moreTop + this.S(28) + i * (rowH + this.S(8)), ClientSize.Width - this.S(48), rowH);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        for (int i = 0; i < options.Length; i++)
            if (Row(i).Contains(e.Location))
            {
                options[i].Set(!options[i].Get());
                try { AppSettings.Current.Save(); } catch { }
                Invalidate();
            }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        Cursor = Enumerable.Range(0, options.Length).Any(i => Row(i).Contains(e.Location)) ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int p = this.S(24), w = ClientSize.Width - p * 2;
        Theme.Text(g, "Settings", Theme.Title, Theme.TextPrimary, new Rectangle(p, this.S(20), w, this.S(34)));
        Theme.Text(g, "GSP " + Updater.CurrentText, Theme.Small, Theme.TextMuted, new Rectangle(p, this.S(24), w, this.S(28)), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        for (int i = 0; i < options.Length; i++)
        {
            var r = Row(i);
            Theme.FillRound(g, Theme.Card, r, this.S(10));
            int sw = this.S(40), sh = this.S(22);
            var track = new Rectangle(r.Right - this.S(14) - sw, r.Y + (r.Height - sh) / 2, sw, sh);
            bool on = options[i].Get();
            Theme.FillRound(g, on ? Theme.Accent : Theme.ButtonHover, track, sh / 2f);
            int k = sh - this.S(6);
            using (var b = new SolidBrush(Color.White))
                g.FillEllipse(b, on ? track.Right - k - this.S(3) : track.X + this.S(3), track.Y + this.S(3), k, k);
            int tw = track.X - r.X - this.S(28);
            Theme.Text(g, options[i].Title, Theme.Name, Theme.TextPrimary, new Rectangle(r.X + this.S(14), r.Y + this.S(10), tw, this.S(22)));
            Theme.Text(g, options[i].Desc, Theme.Small, Theme.TextSecondary, new Rectangle(r.X + this.S(14), r.Y + this.S(33), tw, this.S(20)));
        }
        Theme.Text(g, "MORE FROM ITSTHNDR", Theme.Section, Theme.TextMuted, new Rectangle(p, moreTop, w, this.S(18)));
        for (int i = 0; i < MoreApp.All.Length; i++)
        {
            var r = MoreRow(i);
            var app = MoreApp.All[i];
            Theme.FillRound(g, Theme.Card, r, this.S(10));
            int size = this.S(36), tx = r.X + this.S(14) + size + this.S(14), tw = r.Right - this.S(100) - tx;
            g.DrawImage(app.Icon(size), new Rectangle(r.X + this.S(14), r.Y + (r.Height - size) / 2, size, size));
            Theme.Text(g, app.Name, Theme.Name, Theme.TextPrimary, new Rectangle(tx, r.Y + this.S(10), tw, this.S(22)));
            Theme.Text(g, app.About, Theme.Small, Theme.TextSecondary, new Rectangle(tx, r.Y + this.S(33), tw, this.S(20)));
        }
    }
}
