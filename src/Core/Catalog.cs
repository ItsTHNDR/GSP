namespace GSP;

/// <summary>A game GSP knows. Exes = file names that mean this game. Main = where the real game exe sits, relative to a launcher.</summary>
public sealed record KnownGame(string Id, string Name, string[] Exes, NetKind Kind, int AppId, bool Experimental, string[] Main, string Network);

public static class Catalog
{
    public static readonly KnownGame[] All =
    [
        new("deadlock", "Deadlock", ["deadlock.exe", "project8.exe"], NetKind.SteamRelays, 1422450, false,
            [@"game\bin\win64\deadlock.exe"], "Valve relays"),
        new("cs2", "Counter-Strike 2", ["cs2.exe"], NetKind.SteamRelays, 730, false,
            [@"game\bin\win64\cs2.exe"], "Valve relays"),
        new("dota2", "Dota 2", ["dota2.exe"], NetKind.SteamRelays, 570, false,
            [@"game\bin\win64\dota2.exe"], "Valve relays"),
        new("tf2", "Team Fortress 2", ["tf_win64.exe", "tf.exe"], NetKind.SteamRelays, 440, false,
            ["tf_win64.exe"], "Valve relays"),
        new("overwatch", "Overwatch", ["Overwatch.exe", "Overwatch Launcher.exe"], NetKind.Overwatch, 2357570, true,
            ["Overwatch.exe", @"_retail_\Overwatch.exe"], "Blizzard + cloud"),
        new("dbd", "Dead by Daylight", ["DeadByDaylight-Win64-Shipping.exe", "DeadByDaylight.exe"], NetKind.GameLift, 381210, true,
            [@"DeadByDaylight\Binaries\Win64\DeadByDaylight-Win64-Shipping.exe"], "AWS GameLift"),
    ];

    public static KnownGame? ById(string? id) => id == null ? null : All.FirstOrDefault(g => g.Id == id);

    public static KnownGame? Match(string exePath)
    {
        var file = Path.GetFileName(exePath);
        return All.FirstOrDefault(g => g.Exes.Any(e => e.Equals(file, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Picked a launcher? Point at the real game exe, since the firewall rules are tied to it.</summary>
    public static string MainExe(KnownGame game, string picked)
    {
        if (Path.GetFileName(picked).Equals(game.Exes[0], StringComparison.OrdinalIgnoreCase)) return picked;
        var dir = Path.GetDirectoryName(picked)!;
        foreach (var rel in game.Main)
        {
            var p = Path.Combine(dir, rel);
            if (File.Exists(p)) return p;
        }
        return picked;
    }

    public static string NetworkName(GameEntry g) => g.Known?.Network ?? g.Kind switch
    {
        NetKind.SteamRelays => "Valve relays",
        NetKind.GameLift => "AWS GameLift",
        NetKind.Overwatch => "Blizzard + cloud",
        _ => "Custom servers",
    };

    public static GameEntry NewEntry(KnownGame k, string exe) => new()
    {
        Name = k.Name, CatalogId = k.Id, Kind = k.Kind, SteamAppId = k.Kind == NetKind.SteamRelays ? k.AppId : 0,
        ExePath = MainExe(k, exe),
    };
}
