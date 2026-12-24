using System.Text.Json;
using System.Text.Json.Serialization;

namespace GSP;

/// <summary>How a game finds its servers, so we know what to block.</summary>
public enum NetKind { SteamRelays, GameLift, Overwatch, Custom }

/// <summary>One server (or region) you can allow or block.</summary>
public sealed class Server
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string Place { get; init; } = "";
    /// <summary>IP or host name we ping. Null = no known ping target.</summary>
    public string? PingHost { get; init; }
    /// <summary>Used when PingHost doesn't answer: a nearby host (tcp://host:port pings by TCP connect). Shown with a ~.</summary>
    public string? PingApprox { get; init; }
    [JsonIgnore] public bool Approx { get; set; }
    /// <summary>Firewall remote addresses: IPs, CIDRs or a-b ranges.</summary>
    public List<string> Ranges { get; init; } = [];
    /// <summary>Host names sent nowhere in the hosts file while blocked.</summary>
    public List<string> Hosts { get; init; } = [];

    /// <summary>Last ping in ms. Null = not pinged yet, -1 = no reply.</summary>
    [JsonIgnore] public int? Ping { get; set; }
}

public sealed class CustomServer
{
    public string Name { get; set; } = "";
    /// <summary>IPs, CIDRs or ranges, comma separated.</summary>
    public string Addresses { get; set; } = "";
}

/// <summary>A game you added.</summary>
public sealed class GameEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..10];
    public string Name { get; set; } = "";
    public string ExePath { get; set; } = "";
    public string? CatalogId { get; set; }
    public NetKind Kind { get; set; }
    public int SteamAppId { get; set; }
    public List<CustomServer> Custom { get; set; } = [];
    /// <summary>Server ids allowed by the last Apply. Empty = nothing blocked.</summary>
    public List<string> Allowed { get; set; } = [];
    /// <summary>Names of the allowed servers, for the sidebar.</summary>
    public List<string> AllowedNames { get; set; } = [];

    [JsonIgnore] public bool Locked => Allowed.Count > 0;
    [JsonIgnore] public KnownGame? Known => Catalog.ById(CatalogId);
    /// <summary>Not a game GSP knows, and not on Valve relays: nobody tested it.</summary>
    [JsonIgnore] public bool Experimental => Known == null && Kind != NetKind.SteamRelays;
}

public sealed class AppSettings
{
    public bool AcceptedDisclaimer { get; set; }
    /// <summary>Remove every block when GSP closes (not when it closes to update or restart as admin).</summary>
    public bool UnblockOnClose { get; set; }
    public List<GameEntry> Games { get; set; } = [];
    public string? LastGame { get; set; }

    static AppSettings? current;
    public static AppSettings Current => current ??= Load();

    /// <summary>%APPDATA%\GSP, or GSP_DATA for tests and screenshots.</summary>
    public static string Folder
    {
        get
        {
            var dir = Environment.GetEnvironmentVariable("GSP_DATA")
                ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GSP");
            Directory.CreateDirectory(dir);
            return dir;
        }
    }

    static string FilePath => Path.Combine(Folder, "settings.json");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    static AppSettings Load()
    {
        try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json) ?? new(); }
        catch { }
        return new();
    }

    public void Save()
    {
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, FilePath, true);
    }
}
