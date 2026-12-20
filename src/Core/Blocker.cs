using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace GSP;

/// <summary>Blocks and unblocks servers: Windows Firewall rules tied to the game exe, plus the hosts file for ping beacons.</summary>
public static class Blocker
{
    public static bool IsAdmin => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    /// <summary>Allows the servers in allowedIds, blocks every other one. Returns how many servers got blocked.</summary>
    public static int Apply(GameEntry g, List<Server> servers, HashSet<string> allowedIds)
    {
        if (!File.Exists(g.ExePath)) throw new InvalidOperationException("Can't find the game exe. Remove the game and add it again.");
        var allowed = servers.Where(s => allowedIds.Contains(s.Id)).ToList();
        var blocked = servers.Where(s => !allowedIds.Contains(s.Id)).ToList();
        if (allowed.Count == 0) throw new InvalidOperationException("Pick at least one server to play on.");

        Unblock(g, save: false);
        if (blocked.Count > 0)
        {
            var keep = allowed.SelectMany(s => s.Ranges).Select(Addr.Normalize).OfType<string>().ToHashSet();
            var ranges = blocked.SelectMany(s => s.Ranges).Select(Addr.Normalize).OfType<string>().Where(r => !keep.Contains(r)).Distinct().ToList();
            Firewall.Add(g, ranges);
            var keepHosts = allowed.SelectMany(s => s.Hosts).ToHashSet(StringComparer.OrdinalIgnoreCase);
            Hosts.Set(g.Id, g.Name, blocked.SelectMany(s => s.Hosts).Where(h => !keepHosts.Contains(h)).Distinct(StringComparer.OrdinalIgnoreCase).ToList());
            g.Allowed = allowed.Select(s => s.Id).ToList();
            g.AllowedNames = allowed.Select(s => s.Name).ToList();
        }
        AppSettings.Current.Save();
        return blocked.Count;
    }

    public static void Unblock(GameEntry g, bool save = true)
    {
        Firewall.Remove(g.Id);
        Hosts.Set(g.Id, g.Name, []);
        g.Allowed.Clear();
        g.AllowedNames.Clear();
        if (save) AppSettings.Current.Save();
    }

    /// <summary>Removes every rule and hosts line GSP ever made, for every game.</summary>
    public static void UnblockEverything()
    {
        Firewall.RemoveAll();
        Hosts.RemoveAll();
        foreach (var g in AppSettings.Current.Games) { g.Allowed.Clear(); g.AllowedNames.Clear(); }
        AppSettings.Current.Save();
    }

    /// <summary>Someone deleted the rules by hand (or another tool did)? Then the game isn't locked anymore.</summary>
    public static void SyncState()
    {
        try
        {
            var live = Firewall.GameIds();
            bool changed = false;
            foreach (var g in AppSettings.Current.Games.Where(g => g.Locked && !live.Contains(g.Id) && !Hosts.Has(g.Id)))
            { g.Allowed.Clear(); g.AllowedNames.Clear(); changed = true; }
            if (changed) AppSettings.Current.Save();
        }
        catch { }
    }
}

public static class Firewall
{
    public const string Group = "GSP";
    const int Chunk = 1000;   // addresses per rule, well under the firewall's limit

    static dynamic Policy() => Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2")!)!;
    static string Tag(string gameId) => "gsp:" + gameId;

    public static void Add(GameEntry g, List<string> ranges)
    {
        if (ranges.Count == 0) return;
        var policy = Policy();
        var chunks = ranges.Chunk(Chunk).ToList();
        for (int i = 0; i < chunks.Count; i++)
            foreach (var (dir, word) in g.Kind == NetKind.Overwatch ? new[] { (2, "out") } : new[] { (2, "out"), (1, "in") })   // Overwatch: outgoing only, like dropship
            {
                dynamic r = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule")!)!;
                r.Name = $"GSP - {g.Name} - block {i + 1} ({word})";
                r.Description = Tag(g.Id) + " Made by GSP (Game Server Picker). Unblock in GSP to remove.";
                r.Grouping = Group;
                r.ApplicationName = g.ExePath;
                r.Protocol = 256;          // any
                r.Direction = dir;         // 1 in, 2 out
                r.Action = 0;              // block
                r.Profiles = 0x7FFFFFFF;   // all profiles
                r.RemoteAddresses = string.Join(",", chunks[i]);
                r.Enabled = true;
                policy.Rules.Add(r);
            }
    }

    static List<(string Name, string Desc)> Ours()
    {
        var list = new List<(string, string)>();
        foreach (dynamic r in Policy().Rules)
        {
            string? grouping = r.Grouping;
            if (grouping != Group) continue;
            list.Add(((string)r.Name, (string?)r.Description ?? ""));
        }
        return list;
    }

    public static HashSet<string> GameIds() =>
        Ours().Select(r => r.Desc.StartsWith("gsp:") ? r.Desc[4..].Split(' ')[0] : "").Where(s => s.Length > 0).ToHashSet();

    public static int Count(string gameId) => Ours().Count(r => r.Desc.StartsWith(Tag(gameId) + " "));

    public static void Remove(string gameId) => RemoveWhere(d => d.StartsWith(Tag(gameId) + " "));
    public static void RemoveAll() => RemoveWhere(_ => true);

    static void RemoveWhere(Func<string, bool> match)
    {
        var rules = Policy().Rules;
        foreach (var name in Ours().Where(r => match(r.Desc)).Select(r => r.Name).Distinct())
            rules.Remove(name);   // removes every rule with this name
    }
}

/// <summary>Our lines in the hosts file sit between "# GSP begin id" and "# GSP end id", so we only ever touch our own.</summary>
public static class Hosts
{
    public static string FilePath => Environment.GetEnvironmentVariable("GSP_HOSTS")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");

    public static bool Has(string gameId) => File.Exists(FilePath) && File.ReadAllText(FilePath).Contains($"# GSP begin {gameId}");

    public static void Set(string gameId, string gameName, List<string> names)
    {
        var text = File.Exists(FilePath) ? File.ReadAllText(FilePath) : "";
        var next = Rewrite(text, gameId, gameName, names);
        if (next == text) return;
        Write(next);
    }

    public static void RemoveAll()
    {
        if (!File.Exists(FilePath)) return;
        var text = File.ReadAllText(FilePath);
        var next = StripAll(text);
        if (next != text) Write(next);
    }

    /// <summary>Pure text change, so it can be tested without touching the real file.</summary>
    public static string Rewrite(string text, string gameId, string gameName, List<string> names)
    {
        var lines = Lines(text);
        var outLines = new List<string>();
        bool skip = false;
        foreach (var l in lines)
        {
            if (l.Trim() == $"# GSP begin {gameId}") { skip = true; continue; }
            if (skip && l.Trim() == $"# GSP end {gameId}") { skip = false; continue; }
            if (!skip) outLines.Add(l);
        }
        while (outLines.Count > 0 && outLines[^1].Trim().Length == 0) outLines.RemoveAt(outLines.Count - 1);
        if (names.Count > 0)
        {
            outLines.Add("");
            outLines.Add($"# GSP begin {gameId}");
            outLines.Add($"# {gameName}: servers blocked by GSP. Unblock in GSP to remove.");
            foreach (var n in names) outLines.Add($"0.0.0.0 {n}");
            outLines.Add($"# GSP end {gameId}");
        }
        return string.Join("\r\n", outLines) + "\r\n";
    }

    public static string StripAll(string text)
    {
        var outLines = new List<string>();
        bool skip = false;
        foreach (var l in Lines(text))
        {
            var t = l.Trim();
            if (t.StartsWith("# GSP begin ")) { skip = true; continue; }
            if (skip && t.StartsWith("# GSP end ")) { skip = false; continue; }
            if (!skip) outLines.Add(l);
        }
        while (outLines.Count > 0 && outLines[^1].Trim().Length == 0) outLines.RemoveAt(outLines.Count - 1);
        return string.Join("\r\n", outLines) + "\r\n";
    }

    static string[] Lines(string text) => text.Replace("\r\n", "\n").Split('\n');

    static void Write(string text)
    {
        // Antivirus sometimes holds the file for a moment
        for (int i = 0; ; i++)
        {
            try { File.WriteAllText(FilePath, text, new UTF8Encoding(false)); break; }
            catch (IOException) when (i < 5) { Thread.Sleep(300); }
        }
        try { DnsFlushResolverCache(); } catch { }
    }

    [DllImport("dnsapi.dll")] static extern bool DnsFlushResolverCache();
}

public static class Pinger
{
    /// <summary>Pings every server (best of 3), a few at a time. Calls back as each one finishes.</summary>
    public static async Task PingAll(IEnumerable<Server> servers, Action<Server> done, CancellationToken ct = default)
    {
        using var gate = new SemaphoreSlim(12);
        var tasks = servers.Select(async s =>
        {
            await gate.WaitAsync(ct);
            try
            {
                s.Approx = false;
                int ms = await PingOne(s.PingHost);
                if (ms < 0 && s.PingApprox != null) { ms = await PingOne(s.PingApprox); s.Approx = ms > 0; }
                s.Ping = ms;
            }
            finally { gate.Release(); }
            if (!ct.IsCancellationRequested) done(s);
        });
        try { await Task.WhenAll(tasks); } catch (OperationCanceledException) { }
    }

    public static async Task<int> PingOne(string? host)
    {
        if (string.IsNullOrEmpty(host)) return -1;
        if (host.StartsWith("tcp://")) return await TcpPing(host[6..]);
        if (host.StartsWith("udp://")) return await UdpPing(host[6..]);
        IPAddress? ip;
        if (!IPAddress.TryParse(host, out ip))
        {
            try
            {
                var all = await Dns.GetHostAddressesAsync(host);
                ip = all.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? all.FirstOrDefault();
            }
            catch { return -1; }
        }
        if (ip == null) return -1;
        int best = int.MaxValue;
        using var p = new Ping();
        for (int i = 0; i < 3; i++)
        {
            try
            {
                var r = await p.SendPingAsync(ip, 1200);
                if (r.Status == IPStatus.Success) best = Math.Min(best, (int)r.RoundtripTime);
            }
            catch { }
        }
        return best == int.MaxValue ? -1 : Math.Max(best, 1);
    }

    static async Task<(IPAddress? Ip, int Port)> Target(string hostPort)
    {
        int colon = hostPort.LastIndexOf(':');
        if (colon < 0 || !int.TryParse(hostPort[(colon + 1)..], out var port)) return (null, 0);
        var host = hostPort[..colon];
        if (IPAddress.TryParse(host, out var direct)) return (direct, port);
        try
        {
            var all = await Dns.GetHostAddressesAsync(host);
            var ip = all.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? all.FirstOrDefault();
            return (ip == null || ip.Equals(IPAddress.Any) ? null : ip, port);
        }
        catch { return (null, 0); }
    }

    /// <summary>Round trip of a UDP echo (GameLift ping beacons echo on port 7770), best of 3.</summary>
    static async Task<int> UdpPing(string hostPort)
    {
        var (ip, port) = await Target(hostPort);
        if (ip == null) return -1;
        int best = int.MaxValue;
        using var udp = new UdpClient(ip.AddressFamily);
        try { udp.Connect(ip, port); } catch { return -1; }
        for (int i = 0; i < 3; i++)
        {
            var payload = System.Text.Encoding.ASCII.GetBytes("gsp-ping-" + i);
            var sw = Stopwatch.StartNew();
            try
            {
                await udp.SendAsync(payload);
                using var cts = new CancellationTokenSource(1500);
                await udp.ReceiveAsync(cts.Token);
                best = Math.Min(best, (int)sw.ElapsedMilliseconds);
            }
            catch { }
        }
        return best == int.MaxValue ? -1 : Math.Max(best, 1);
    }

    /// <summary>Time of a TCP handshake (one round trip), best of 3. For hosts that drop ICMP pings.</summary>
    static async Task<int> TcpPing(string hostPort)
    {
        var (ip, port) = await Target(hostPort);
        if (ip == null) return -1;
        int best = int.MaxValue;
        for (int i = 0; i < 3; i++)
        {
            using var sock = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            using var cts = new CancellationTokenSource(1500);
            var sw = Stopwatch.StartNew();
            try
            {
                await sock.ConnectAsync(ip, port, cts.Token);
                best = Math.Min(best, (int)sw.ElapsedMilliseconds);
            }
            catch { }
        }
        return best == int.MaxValue ? -1 : Math.Max(best, 1);
    }
}
