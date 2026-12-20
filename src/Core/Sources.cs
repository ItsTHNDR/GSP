using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace GSP;

/// <summary>Builds a game's server list.</summary>
public static class Sources
{
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };
    static Sources() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("GSP/1.0");

    public static Task<List<Server>> Load(GameEntry g) => g.Kind switch
    {
        NetKind.SteamRelays => SteamRelays(g.SteamAppId),
        NetKind.GameLift => GameLift(),
        NetKind.Overwatch => Overwatch(),
        _ => Task.FromResult(Custom(g)),
    };

    /// <summary>Downloads a list, keeps a copy so it still works offline. Falls back to the copy when the download fails.</summary>
    static async Task<string> Cached(string url, string file, TimeSpan maxAge)
    {
        var dir = Path.Combine(AppSettings.Folder, "cache");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, file);
        if (File.Exists(path) && DateTime.UtcNow - File.GetLastWriteTimeUtc(path) < maxAge) return await File.ReadAllTextAsync(path);
        try
        {
            var text = await Http.GetStringAsync(url);
            using (JsonDocument.Parse(text)) { }   // only keep it if it's real JSON
            await File.WriteAllTextAsync(path, text);
            return text;
        }
        catch when (File.Exists(path)) { return await File.ReadAllTextAsync(path); }
    }

    // ---------- Valve relays (Deadlock, CS2, Dota 2, TF2 and other Steam games on Valve's network) ----------

    public static async Task<List<Server>> SteamRelays(int appId)
    {
        var json = await Cached($"https://api.steampowered.com/ISteamApps/GetSDRConfig/v1/?appid={appId}", $"sdr_{appId}.json", TimeSpan.FromHours(6));
        return ParseSdr(json);
    }

    public static List<Server> ParseSdr(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var list = new List<Server>();
        if (!doc.RootElement.TryGetProperty("pops", out var pops)) return list;
        foreach (var pop in pops.EnumerateObject())
        {
            if (!pop.Value.TryGetProperty("relays", out var relays) || relays.GetArrayLength() == 0) continue;
            var ips = relays.EnumerateArray().Select(r => r.TryGetProperty("ipv4", out var ip) ? ip.GetString() : null)
                .OfType<string>().Distinct().ToList();
            if (ips.Count == 0) continue;
            var desc = pop.Value.TryGetProperty("desc", out var d) ? d.GetString() ?? pop.Name : pop.Name;
            // "Amsterdam (Netherlands)" -> Amsterdam / Netherlands
            string name = desc, place = "";
            int p = desc.IndexOf(" (", StringComparison.Ordinal);
            if (p > 0 && desc.EndsWith(')')) { name = desc[..p]; place = desc[(p + 2)..^1]; }
            list.Add(new Server
            {
                Id = pop.Name, Name = name, Place = (place.Length > 0 ? place + " · " : "") + pop.Name.ToUpperInvariant(),
                PingHost = ips[0], Ranges = ips,
            });
        }
        return list;
    }

    // ---------- AWS GameLift (Dead by Daylight and other GameLift games) ----------

    /// <summary>The game pings each region's beacon and picks the best. A dead beacon = the region gets skipped.</summary>
    public static readonly (string Region, string Name, string Place)[] GameLiftRegions =
    [
        ("us-east-1", "N. Virginia", "USA East"), ("us-east-2", "Ohio", "USA East"),
        ("us-west-1", "N. California", "USA West"), ("us-west-2", "Oregon", "USA West"),
        ("ca-central-1", "Montreal", "Canada"), ("sa-east-1", "São Paulo", "Brazil"),
        ("eu-central-1", "Frankfurt", "Germany"), ("eu-west-1", "Ireland", "Ireland"),
        ("eu-west-2", "London", "United Kingdom"), ("eu-west-3", "Paris", "France"),
        ("eu-north-1", "Stockholm", "Sweden"), ("me-south-1", "Bahrain", "Bahrain"),
        ("ap-south-1", "Mumbai", "India"),
        ("ap-east-1", "Hong Kong", "Hong Kong"), ("ap-northeast-1", "Tokyo", "Japan"),
        ("ap-northeast-2", "Seoul", "South Korea"), ("ap-southeast-1", "Singapore", "Singapore"),
        ("ap-southeast-2", "Sydney", "Australia"), ("af-south-1", "Cape Town", "South Africa"),
    ];

    public static async Task<List<Server>> GameLift()
    {
        var tasks = GameLiftRegions.Select(async r =>
        {
            string[] hosts = [$"gamelift.{r.Region}.amazonaws.com", $"gamelift-ping.{r.Region}.api.aws"];
            var ips = new List<string>();
            foreach (var h in hosts) ips.AddRange(await Resolve(h));
            // The ping beacon echoes UDP on port 7770 (what the game itself pings); it ignores normal pings.
            // Use its real IP: while blocked, DNS answers 0.0.0.0 from our hosts lines.
            var beacon = (await Resolve(hosts[1])).FirstOrDefault(a => !a.Contains(':')) ?? hosts[1];
            return new Server
            {
                Id = r.Region, Name = r.Name, Place = $"{r.Place} · {r.Region}",
                PingHost = $"udp://{beacon}:7770", Hosts = [.. hosts], Ranges = ips.Distinct().ToList(),
            };
        });
        return [.. await Task.WhenAll(tasks)];
    }

    static readonly object DnsLock = new();

    /// <summary>IPs of a host. While our hosts block is on, DNS answers 0.0.0.0, so the last real answer is kept on disk.</summary>
    static async Task<List<string>> Resolve(string host)
    {
        var path = Path.Combine(AppSettings.Folder, "cache", "dns.json");
        List<string> ips;
        try { ips = (await Dns.GetHostAddressesAsync(host)).Where(a => !a.Equals(IPAddress.Any) && !a.Equals(IPAddress.IPv6Any)).Select(a => a.ToString()).ToList(); }
        catch { ips = []; }
        lock (DnsLock)
        {
            Dictionary<string, List<string>> map;
            try { map = File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(path)) ?? [] : []; }
            catch { map = []; }
            if (ips.Count == 0) return map.TryGetValue(host, out var old) ? old : [];
            map[host] = ips;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(map));
            return ips;
        }
    }

    // ---------- Overwatch: one row per datacenter (the same split dropship uses) ----------

    /// <summary>
    /// Each datacenter is either Blizzard's own IPs or one Google Cloud region. Ping = an IP inside it that answers pings;
    /// Approx = when that IP doesn't answer (shown with a ~): a nearby AWS region pinged over TCP, or a nearby IP on the same network.
    /// </summary>
    sealed record OwDc(string Code, string Name, string Country, string Ping, string Approx, string[] Blizzard, string? Gcp);

    static readonly OwDc[] OwDcs =
    [
        new("ams1", "Netherlands", "AMS1", "137.221.78.60", "eu-central-1", ["64.224.26.0/23"], null),
        new("gen1", "Finland", "GEN1", "34.88.0.1", "eu-north-1", [], "europe-north1"),
        new("gmec2", "Saudi Arabia", "GMEC2", "34.166.0.84", "34.1.32.1", [], "me-central2"),   // fallback: Google Doha, same network path as Dammam
        new("gsg1", "Singapore", "GSG1", "34.1.128.4", "ap-southeast-1", [], "asia-southeast1"),
        new("gtk1", "Japan", "GTK1", "34.84.0.0", "ap-northeast-1", [], "asia-northeast1"),
        new("tpe1", "Taiwan", "TPE1", "34.80.0.0", "ap-east-1", ["5.42.160.0/22", "5.42.164.0/22"], null),
        new("syd2", "Australia", "SYD2", "34.40.128.34", "ap-southeast-2", ["158.115.196.0/23"], null),
        new("ord1", "USA Central", "ORD1", "8.34.210.23", "us-east-2", ["64.224.0.0/21", "24.105.40.0/21"], null),
        new("gue4", "USA East", "GUE4", "8.228.65.52", "us-east-1", [], "us-east4"),
        new("las1", "USA Southwest", "LAS1", "34.16.128.42", "us-west-1", ["64.224.24.0/23"], null),
        new("gbr1", "Brazil", "GBR1", "34.39.128.0", "sa-east-1", [], "southamerica-east1"),
    ];

    public static async Task<List<Server>> Overwatch()
    {
        var gcp = CloudRanges.Gcp(await Cached("https://www.gstatic.com/ipranges/cloud.json", "gcp.json", TimeSpan.FromDays(1)));
        return OwDcs.Select(d => new Server
        {
            Id = d.Code, Name = d.Name, Place = d.Country, PingHost = d.Ping,
            PingApprox = d.Approx.Contains('.') ? d.Approx : $"tcp://dynamodb.{d.Approx}.amazonaws.com:443",
            Ranges = d.Blizzard.Concat(d.Gcp != null && gcp.TryGetValue(d.Gcp, out var l) ? l : []).Distinct().ToList(),
        }).ToList();
    }

    // ---------- Your own list ----------

    public static List<Server> Custom(GameEntry g) => g.Custom.Select((c, i) =>
    {
        var addrs = Addr.Split(c.Addresses);
        return new Server
        {
            Id = "c" + i + ":" + c.Name, Name = c.Name, Place = addrs.Count == 1 ? addrs[0] : $"{addrs.Count} addresses",
            PingHost = addrs.FirstOrDefault(a => IPAddress.TryParse(a, out _)) ?? addrs.FirstOrDefault(a => !a.Contains('/') && !a.Contains('-') && !IPAddress.TryParse(a, out _)),
            Ranges = addrs.Where(a => Addr.Normalize(a) != null).ToList(),
            Hosts = addrs.Where(a => Addr.Normalize(a) == null && a.Contains('.')).ToList(),   // names go to the hosts file
        };
    }).ToList();
}

/// <summary>Public IP range lists Google and Amazon publish, by region.</summary>
public static class CloudRanges
{
    public static Dictionary<string, List<string>> Gcp(string json)
    {
        var map = new Dictionary<string, List<string>>();
        using var doc = JsonDocument.Parse(json);
        foreach (var p in doc.RootElement.GetProperty("prefixes").EnumerateArray())
        {
            var scope = p.TryGetProperty("scope", out var s) ? s.GetString() : null;
            var net = p.TryGetProperty("ipv4Prefix", out var v4) ? v4.GetString() : p.TryGetProperty("ipv6Prefix", out var v6) ? v6.GetString() : null;
            if (scope == null || net == null) continue;
            (map.TryGetValue(scope, out var l) ? l : map[scope] = []).Add(net);
        }
        return map;
    }

    /// <summary>EC2 ranges only (game servers run there); not every AWS service.</summary>
    public static Dictionary<string, List<string>> Aws(string json)
    {
        var map = new Dictionary<string, List<string>>();
        using var doc = JsonDocument.Parse(json);
        void Read(string arr, string field)
        {
            if (!doc.RootElement.TryGetProperty(arr, out var a)) return;
            foreach (var p in a.EnumerateArray())
            {
                if (p.GetProperty("service").GetString() != "EC2") continue;
                var region = p.GetProperty("region").GetString()!;
                (map.TryGetValue(region, out var l) ? l : map[region] = []).Add(p.GetProperty(field).GetString()!);
            }
        }
        Read("prefixes", "ip_prefix");
        Read("ipv6_prefixes", "ipv6_prefix");
        return map;
    }
}

/// <summary>Checks addresses before they reach the firewall, which rejects a whole rule over one bad entry.</summary>
public static class Addr
{
    public static List<string> Split(string text) =>
        text.Split([',', ';', '\n', '\r', ' ', '\t'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    /// <summary>A clean IP, CIDR or a-b range, or null if it isn't one.</summary>
    public static string? Normalize(string s)
    {
        s = s.Trim();
        int dash = s.IndexOf('-');
        if (dash > 0)
        {
            if (IPAddress.TryParse(s[..dash], out var a) && IPAddress.TryParse(s[(dash + 1)..], out var b) && a.AddressFamily == b.AddressFamily)
                return $"{a}-{b}";
            return null;
        }
        int slash = s.IndexOf('/');
        if (slash > 0)
        {
            if (!IPAddress.TryParse(s[..slash], out var ip) || !int.TryParse(s[(slash + 1)..], out var bits)) return null;
            int max = ip.AddressFamily == AddressFamily.InterNetworkV6 ? 128 : 32;
            return bits >= 0 && bits <= max ? $"{ip}/{bits}" : null;
        }
        return IPAddress.TryParse(s, out var single) && s.Contains(single.AddressFamily == AddressFamily.InterNetworkV6 ? ':' : '.') ? single.ToString() : null;
    }
}
