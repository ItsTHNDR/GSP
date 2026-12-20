using System.Diagnostics;

namespace GSP;

public sealed class MainForm : Form
{
    readonly GameList games = new();
    readonly ServerList list = new();
    readonly FlatButton add = new() { Text = "Add Game", Glyph = Theme.GlyphAdd, Primary = true };
    readonly FlatButton find = new() { Text = "Find my games", Glyph = Theme.GlyphSearch };
    readonly FlatButton unblockAll = new() { Text = "Unblock everything", Danger = true };
    readonly FlatButton refresh = new() { Text = "Ping", Glyph = Theme.GlyphRefresh };
    readonly FlatButton best = new() { Text = "Pick best" };
    readonly FlatButton none = new() { Text = "Clear" };
    readonly FlatButton edit = new() { Glyph = Theme.GlyphEdit };
    readonly FlatButton remove = new() { Glyph = Theme.GlyphDelete };
    readonly FlatButton unblock = new() { Text = "Unblock", Glyph = Theme.GlyphUnlock };
    readonly FlatButton apply = new() { Text = "Play on selected", Glyph = Theme.GlyphLock, Primary = true };
    readonly FlatButton emptyAdd = new() { Text = "Add Game", Glyph = Theme.GlyphAdd, Primary = true };
    readonly FlatButton update = new() { Glyph = Theme.GlyphDownload };
    readonly FlatButton settings = new() { Glyph = Theme.GlyphSettings };
    readonly ToolTip tips = new();
    ReleaseInfo? newRelease;
    bool updating;

    GameEntry? game;
    List<Server> servers = [];
    CancellationTokenSource? pingCts;
    string status = "";
    Color statusColor = Theme.TextSecondary;
    bool busy;
    int loadVersion;

    int SideW => this.S(270);
    int HeadH => this.S(96);
    int FootH => this.S(78);
    AppSettings Cfg => AppSettings.Current;

    public MainForm()
    {
        Text = "GSP - Game Server Picker";
        Icon = AppIcon.Get() ?? Icon;
        BackColor = Theme.Window;
        ForeColor = Theme.TextPrimary;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(this.S(860), this.S(560));
        ClientSize = new Size(this.S(1120), this.S(720));

        foreach (var b in new[] { add, find, unblockAll, update, settings }) b.Surface = Theme.Sidebar;
        Controls.AddRange([games, list, add, find, unblockAll, refresh, best, none, edit, remove, unblock, apply, emptyAdd, update, settings]);
        tips.SetToolTip(settings, "Settings");
        settings.Click += (_, _) => { using var d = new SettingsDialog(); d.ShowDialog(this); };
        tips.SetToolTip(update, "Check for updates");
        update.Click += (_, _) => _ = CheckUpdate(manual: true);
        if (Program.StartNote != null) SetStatus(Program.StartNote, Program.StartNote.StartsWith("Updated") ? Theme.Good : Theme.Warning);

        games.Games = Cfg.Games;
        games.SelectedChanged += () => Select(games.Selected);
        list.TickedChanged += UpdateButtons;
        add.Click += (_, _) => AddGame();
        emptyAdd.Click += (_, _) => AddGame();
        find.Click += (_, _) => FindGames();
        unblockAll.Click += (_, _) => UnblockEverything();
        refresh.Click += (_, _) => _ = PingNow();
        best.Click += (_, _) => PickBest();
        none.Click += (_, _) => { list.Ticked.Clear(); list.Invalidate(); UpdateButtons(); };
        edit.Click += (_, _) => EditCustom();
        remove.Click += (_, _) => RemoveGame();
        unblock.Click += (_, _) => UnblockGame();
        apply.Click += (_, _) => ApplyGame();

        int start = Math.Max(0, Cfg.Games.FindIndex(g => g.Id == Cfg.LastGame));
        if (Cfg.Games.Count > 0) { games.Selected = start; Select(start); }
        else ShowEmpty();
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.TitleBar(Handle); }

    /// <summary>"Unblock when GSP closes": undo every block, unless we're only closing to update or restart as admin.</summary>
    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel || Program.Restarting || Program.Shooting || !Cfg.UnblockOnClose || !Cfg.Games.Any(g => g.Locked)) return;
        if (!Blocker.IsAdmin)
        {
            if (e.CloseReason == CloseReason.UserClosing &&
                MessageDialog.Show(this, "Blocks stay on", "GSP isn't running as admin, so it can't unblock your games. Open it as admin, or hit Unblock everything.", null, "Close anyway", "Stay open") == 1)
                e.Cancel = true;
            return;
        }
        try { Blocker.UnblockEverything(); }
        catch (Exception ex)
        {
            if (e.CloseReason == CloseReason.UserClosing &&
                MessageDialog.Show(this, "Couldn't unblock", ex.Message, null, "Close anyway", "Stay open") == 1)
                e.Cancel = true;
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!Program.Shooting) _ = CheckUpdate(manual: false);   // every launch
    }

    // ---------------- Updates ----------------

    async Task CheckUpdate(bool manual)
    {
        if (updating) return;
        if (newRelease == null)
        {
            try { newRelease = await Updater.CheckAsync(); }
            catch (Exception ex)
            {
                if (manual) MessageDialog.Show(this, "Couldn't check", ex.Message, null, "OK");
                return;
            }
        }
        update.Dot = newRelease != null;
        update.Invalidate();
        tips.SetToolTip(update, newRelease != null ? $"Update to v{newRelease.Version.ToString(3)}" : "Check for updates");
        if (newRelease == null)
        {
            if (manual) MessageDialog.Show(this, "You're up to date", $"GSP {Updater.CurrentText} is the latest.", null, "OK");
            return;
        }
        var to = "v" + newRelease.Version.ToString(3);
        if (MessageDialog.Show(this, "Update Available!", $"GSP {to} is out. You have {Updater.CurrentText}.", null, "Later", "Update now") == 1)
            await InstallUpdate(newRelease);
    }

    async Task InstallUpdate(ReleaseInfo rel)
    {
        updating = true;
        update.Enabled = false;
        try
        {
            var progress = new Progress<int>(p => SetStatus($"Downloading update… {p}%"));
            var file = await Updater.DownloadAsync(rel, progress);
            SetStatus("Installing update…");
            Updater.Install(file);
            Program.Restarting = true;
            Application.Exit();
        }
        catch (Exception ex)
        {
            SetStatus("Update failed", Theme.Critical);
            MessageDialog.Show(this, "Update failed", ex.Message, null, "OK");
            updating = false;
            update.Enabled = true;
        }
    }

    // ---------------- Layout + paint ----------------

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        int p = this.S(16), side = SideW;
        int bw = side - p * 2, bh = this.S(38);
        unblockAll.SetBounds(p, ClientSize.Height - p - bh, bw, bh);
        find.SetBounds(p, unblockAll.Top - this.S(8) - bh, bw, bh);
        add.SetBounds(p, find.Top - this.S(8) - bh, bw, bh);
        games.SetBounds(0, this.S(84), side, add.Top - this.S(12) - this.S(84));
        int ub = this.S(28);
        update.SetBounds(side - p - ub, this.S(28), ub, ub);
        settings.SetBounds(update.Left - this.S(4) - ub, this.S(28), ub, ub);

        int x = side + this.S(28), right = ClientSize.Width - this.S(28);
        remove.SetBounds(right - bh, this.S(26), bh, bh);
        edit.SetBounds(remove.Left - this.S(8) - bh, this.S(26), bh, bh);

        int ty = HeadH + this.S(4);
        refresh.Size = refresh.Measure(); best.Size = best.Measure(); none.Size = none.Measure();
        refresh.Location = new Point(x, ty);
        best.Location = new Point(refresh.Right + this.S(8), ty);
        none.Location = new Point(best.Right + this.S(8), ty);

        int fy = ClientSize.Height - FootH + (FootH - bh) / 2;
        apply.Size = apply.Measure(); unblock.Size = unblock.Measure();
        apply.Location = new Point(right - apply.Width, fy);
        unblock.Location = new Point(apply.Left - this.S(8) - unblock.Width, fy);

        int ly = ty + bh + this.S(14);
        list.SetBounds(x - this.S(4), ly, right - x + this.S(8), ClientSize.Height - FootH - ly);

        emptyAdd.Size = emptyAdd.Measure();
        emptyAdd.Location = new Point(side + (ClientSize.Width - side - emptyAdd.Width) / 2, ClientSize.Height / 2 + this.S(30));
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        int side = SideW, p = this.S(16);
        using (var b = new SolidBrush(Theme.Sidebar)) g.FillRectangle(b, 0, 0, side, ClientSize.Height);
        int logo = this.S(40);
        Logo.Draw(g, new RectangleF(p + this.S(4), this.S(22), logo, logo));
        Theme.Text(g, "GSP", Theme.Big, Theme.TextPrimary, new Rectangle(p + logo + this.S(16), this.S(18), side, this.S(28)));
        Theme.Text(g, "Game Server Picker", Theme.Small, Theme.TextSecondary, new Rectangle(p + logo + this.S(16), this.S(44), side, this.S(20)));

        int x = side + this.S(28), right = ClientSize.Width - this.S(28);
        if (game == null)
        {
            Theme.Text(g, "No games yet", Theme.Title, Theme.TextPrimary, new Rectangle(side, ClientSize.Height / 2 - this.S(50), ClientSize.Width - side, this.S(36)), TextFormatFlags.HorizontalCenter);
            Theme.Text(g, "Add a game's exe, or let GSP find the ones it knows.", Theme.Body, Theme.TextSecondary,
                new Rectangle(side, ClientSize.Height / 2 - this.S(8), ClientSize.Width - side, this.S(24)), TextFormatFlags.HorizontalCenter);
            return;
        }

        // Header: icon, name, path, tags
        int ic = this.S(48);
        GameList.DrawIcon(g, game, new Rectangle(x, this.S(22), ic, ic), this);
        int tx = x + ic + this.S(16), tw = edit.Visible ? edit.Left - tx - this.S(12) : remove.Left - tx - this.S(12);
        int nameW = Math.Min(TextRenderer.MeasureText(game.Name, Theme.Title).Width, tw);
        Theme.Text(g, game.Name, Theme.Title, Theme.TextPrimary, new Rectangle(tx, this.S(16), nameW, this.S(34)));
        int px = tx + nameW + this.S(8), py = this.S(24);
        px += Theme.Pill(g, Catalog.NetworkName(game), Theme.Accent, Theme.Mix(Theme.Window, Theme.Accent, 0.16f), px, py, this) + this.S(6);
        if (game.Experimental) Theme.Pill(g, "Experimental", Theme.Warning, Theme.Mix(Theme.Window, Theme.Warning, 0.14f), px, py, this);
        Theme.Text(g, game.ExePath, Theme.Small, Theme.TextMuted, new Rectangle(tx, this.S(52), tw, this.S(20)));

        // Status next to the toolbar
        int sx = none.Right + this.S(16);
        Theme.Text(g, status, Theme.Body, statusColor, new Rectangle(sx, none.Top, right - sx, none.Height), TextFormatFlags.VerticalCenter | TextFormatFlags.Right);

        // Footer: disclaimer
        int fy = ClientSize.Height - FootH;
        using (var pen = new Pen(Theme.Divider)) g.DrawLine(pen, side, fy, ClientSize.Width, fy);
        int d = this.S(8);
        using (var b = new SolidBrush(Theme.Warning)) g.FillEllipse(b, x, fy + (FootH - d) / 2, d, d);
        int dw = unblock.Left - x - this.S(30);
        TextRenderer.DrawText(g, "Use at your own risk. Blocking servers could break a game's rules and get your account banned.",
            Theme.Small, new Rectangle(x + d + this.S(10), fy, dw, FootH), Theme.TextSecondary,
            TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
    }

    void SetStatus(string text, Color? c = null) { status = text; statusColor = c ?? Theme.TextSecondary; Invalidate(); }

    void ShowEmpty()
    {
        game = null;
        servers = [];
        foreach (Control c in new Control[] { list, refresh, best, none, edit, remove, unblock, apply }) c.Visible = false;
        emptyAdd.Visible = true;
        Invalidate();
    }

    // ---------------- Selecting a game + loading servers ----------------

    async void Select(int index)
    {
        if (index < 0 || index >= Cfg.Games.Count) { ShowEmpty(); return; }
        pingCts?.Cancel();
        game = Cfg.Games[index];
        Cfg.LastGame = game.Id;
        try { Cfg.Save(); } catch { }
        foreach (Control c in new Control[] { list, refresh, best, none, remove, unblock, apply }) c.Visible = true;
        edit.Visible = game.Kind == NetKind.Custom;
        emptyAdd.Visible = false;
        servers = [];
        list.Servers = servers;
        list.Ticked = [.. game.Allowed];
        list.Live = [.. game.Allowed];
        list.Empty = "Loading servers…";
        list.Reset();
        SetStatus("");
        UpdateButtons();
        Invalidate();

        int v = ++loadVersion;
        var g = game;
        try
        {
            var loaded = await Task.Run(() => Sources.Load(g));
            if (v != loadVersion) return;
            servers = loaded.OrderBy(s => s.Name).ToList();
            list.Servers = servers;
            list.Empty = "No servers found for this game.";
            list.Ticked.IntersectWith(servers.Select(s => s.Id));
            list.Invalidate();
            UpdateButtons();
            await PingNow();
        }
        catch (Exception ex)
        {
            if (v != loadVersion) return;
            list.Empty = "Couldn't load the server list. Check your internet and hit Ping.";
            list.Invalidate();
            SetStatus(ex.Message, Theme.Critical);
        }
        finally { if (v == loadVersion) LoadDone?.Invoke(); }
    }

    /// <summary>Screenshots wait for this.</summary>
    public event Action? LoadDone;

    async Task PingNow()
    {
        if (game == null) return;
        if (servers.Count == 0) { Select(games.Selected); return; }
        pingCts?.Cancel();
        var cts = pingCts = new CancellationTokenSource();
        foreach (var s in servers) s.Ping = null;
        list.Invalidate();
        SetStatus("Pinging…");
        refresh.Enabled = false;
        await Pinger.PingAll(servers, _ => BeginInvoke(() => list.Invalidate()), cts.Token);
        if (cts.IsCancellationRequested) return;
        refresh.Enabled = true;
        servers = servers.OrderBy(s => s.Ping is null or < 0 ? int.MaxValue : s.Ping).ThenBy(s => s.Name).ToList();
        list.Servers = servers;
        list.Invalidate();
        var bestOne = servers.FirstOrDefault(s => s.Ping > 0);
        SetStatus(bestOne == null ? "No replies" : $"Best: {bestOne.Name} ({bestOne.Ping} ms)");
    }

    void PickBest()
    {
        var bestOne = servers.Where(s => s.Ping > 0).OrderBy(s => s.Ping).FirstOrDefault();
        if (bestOne == null) return;
        list.Ticked = [bestOne.Id];
        list.Invalidate();
        UpdateButtons();
    }

    void UpdateButtons()
    {
        bool g = game != null;
        apply.Enabled = g && !busy && list.Ticked.Count > 0 && servers.Count > 0 && list.Ticked.Count < servers.Count
            && !(game!.Locked && list.Ticked.SetEquals(game.Allowed));
        unblock.Enabled = g && !busy && game!.Locked;
        int t = list.Ticked.Count;
        apply.Text = t == 1 ? $"Play on {servers.FirstOrDefault(s => list.Ticked.Contains(s.Id))?.Name ?? "selected"}" : t > 1 ? $"Play on {t} servers" : "Play on selected";
        apply.Size = apply.Measure();
        PerformLayout();
    }

    // ---------------- Actions ----------------

    bool NeedAdmin()
    {
        if (Blocker.IsAdmin) return false;
        if (MessageDialog.Show(this, "Needs admin", "Blocking servers changes Windows Firewall and the hosts file, which needs admin rights.", null, "Cancel", "Run as admin") == 1)
            Program.RelaunchAsAdmin(this);
        return true;
    }

    bool GameRunning(GameEntry g)
    {
        try { return Process.GetProcessesByName(Path.GetFileNameWithoutExtension(g.ExePath)).Length > 0; }
        catch { return false; }
    }

    async void ApplyGame()
    {
        if (game == null || NeedAdmin()) return;
        var g = game;
        var ticked = list.Ticked.ToHashSet();
        busy = true; UpdateButtons();
        SetStatus("Blocking…");
        try
        {
            int n = await Task.Run(() => Blocker.Apply(g, servers, ticked));
            list.Live = [.. g.Allowed];
            list.Invalidate();
            games.Invalidate();
            SetStatus($"Blocked {n} server{(n == 1 ? "" : "s")}", Theme.Good);
            if (GameRunning(g))
                MessageDialog.Show(this, "Restart the game", $"{g.Name} is running. Restart it so it picks from the servers you allowed.", null, "OK");
        }
        catch (Exception ex) { SetStatus("Failed", Theme.Critical); MessageDialog.Show(this, "Couldn't block", ex.Message, null, "OK"); }
        finally { busy = false; UpdateButtons(); }
    }

    async void UnblockGame()
    {
        if (game == null || NeedAdmin()) return;
        var g = game;
        busy = true; UpdateButtons();
        try
        {
            await Task.Run(() => Blocker.Unblock(g));
            list.Live = [];
            list.Invalidate();
            games.Invalidate();
            SetStatus("All servers allowed", Theme.Good);
        }
        catch (Exception ex) { MessageDialog.Show(this, "Couldn't unblock", ex.Message, null, "OK"); }
        finally { busy = false; UpdateButtons(); }
    }

    void UnblockEverything()
    {
        if (MessageDialog.Show(this, "Unblock everything?", "Removes every firewall rule and hosts line GSP made, for all games.", null, "Cancel", "Unblock") != 1) return;
        if (NeedAdmin()) return;
        try
        {
            Blocker.UnblockEverything();
            list.Live = [];
            list.Invalidate();
            games.Invalidate();
            SetStatus("Everything unblocked", Theme.Good);
            UpdateButtons();
        }
        catch (Exception ex) { MessageDialog.Show(this, "Couldn't unblock", ex.Message, null, "OK"); }
    }

    void AddGame()
    {
        using var dlg = new OpenFileDialog { Title = "Pick the game's exe", Filter = "Games (*.exe)|*.exe", CheckFileExists = true };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var exe = dlg.FileName;
        GameEntry? entry;
        var known = Catalog.Match(exe);
        if (known != null) entry = Catalog.NewEntry(known, exe);
        else
        {
            using var u = new UnknownGameDialog(exe);
            if (u.ShowDialog(this) != DialogResult.OK) return;
            entry = u.Result;
        }
        if (entry == null) return;
        var same = Cfg.Games.FindIndex(g => g.ExePath.Equals(entry.ExePath, StringComparison.OrdinalIgnoreCase));
        if (same >= 0) { games.Selected = same; games.Invalidate(); Select(same); return; }
        Cfg.Games.Add(entry);
        Cfg.Save();
        games.Selected = Cfg.Games.Count - 1;
        games.Reload();
        Select(games.Selected);
    }

    void FindGames()
    {
        var found = Steam.FindInstalled();
        int added = 0;
        foreach (var (k, exe) in found)
        {
            if (Cfg.Games.Any(g => g.ExePath.Equals(exe, StringComparison.OrdinalIgnoreCase) || g.CatalogId == k.Id)) continue;
            Cfg.Games.Add(Catalog.NewEntry(k, exe));
            added++;
        }
        if (added > 0)
        {
            Cfg.Save();
            games.Reload();
            if (game == null) { games.Selected = 0; Select(0); }
        }
        MessageDialog.Show(this, added > 0 ? $"Added {added} game{(added == 1 ? "" : "s")}" : "Nothing new",
            added > 0 ? "Found: " + string.Join(", ", found.Select(f => f.Game.Name)) + "."
                      : found.Count > 0 ? "The games GSP knows are already in your list." : "Didn't find any of the games GSP knows. Use Add Game to pick an exe.",
            null, "OK");
    }

    void EditCustom()
    {
        if (game == null) return;
        using var c = new CustomServersDialog(game);
        if (c.ShowDialog(this) != DialogResult.OK) return;
        Cfg.Save();
        Select(games.Selected);
    }

    void RemoveGame()
    {
        if (game == null) return;
        var g = game;
        if (MessageDialog.Show(this, $"Remove {g.Name}?", g.Locked ? "Its servers get unblocked first." : "You can add it again any time.", null, "Cancel", "Remove") != 1) return;
        if (g.Locked)
        {
            if (NeedAdmin()) return;
            try { Blocker.Unblock(g, save: false); }
            catch (Exception ex) { MessageDialog.Show(this, "Couldn't unblock", ex.Message, null, "OK"); return; }
        }
        Cfg.Games.Remove(g);
        Cfg.Save();
        games.Selected = Math.Min(games.Selected, Cfg.Games.Count - 1);
        games.Reload();
        if (games.Selected >= 0) Select(games.Selected); else ShowEmpty();
    }
}
