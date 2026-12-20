using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace GSP;

/// <summary>Finds Steam libraries, installed games and a game's app id.</summary>
public static partial class Steam
{
    public static List<string> Libraries()
    {
        var libs = new List<string>();
        try
        {
            var root = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
                ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
            if (root == null) return libs;
            root = root.Replace('/', '\\');
            libs.Add(root);
            var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
                foreach (Match m in PathLine().Matches(File.ReadAllText(vdf)))
                    libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        }
        catch { }
        return libs.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Install folder of an app id, from its appmanifest.</summary>
    public static string? InstallDir(int appId)
    {
        foreach (var lib in Libraries())
        {
            var acf = Path.Combine(lib, "steamapps", $"appmanifest_{appId}.acf");
            if (!File.Exists(acf)) continue;
            var m = InstallDirLine().Match(File.ReadAllText(acf));
            if (!m.Success) continue;
            var dir = Path.Combine(lib, "steamapps", "common", m.Groups[1].Value);
            if (Directory.Exists(dir)) return dir;
        }
        return null;
    }

    /// <summary>For an exe inside steamapps\common\X, the app id whose manifest says installdir X. 0 = not a Steam game.</summary>
    public static int AppIdFor(string exePath)
    {
        try
        {
            var full = Path.GetFullPath(exePath);
            var i = full.IndexOf(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return 0;
            var apps = full[..(i + @"\steamapps".Length)];
            var rest = full[(i + @"\steamapps\common\".Length)..];
            var folder = rest.Split('\\')[0];
            foreach (var acf in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                var text = File.ReadAllText(acf);
                var m = InstallDirLine().Match(text);
                if (m.Success && m.Groups[1].Value.Equals(folder, StringComparison.OrdinalIgnoreCase))
                {
                    var id = AppIdLine().Match(text);
                    if (id.Success) return int.Parse(id.Groups[1].Value);
                }
            }
        }
        catch { }
        return 0;
    }

    /// <summary>Known games installed on this PC (Steam, plus Battle.net's Overwatch folder).</summary>
    public static List<(KnownGame Game, string Exe)> FindInstalled()
    {
        var found = new List<(KnownGame, string)>();
        foreach (var k in Catalog.All)
        {
            var dir = InstallDir(k.AppId);
            string? exe = dir == null ? null : k.Main.Select(r => Path.Combine(dir, r)).FirstOrDefault(File.Exists);
            if (exe == null && k.Id == "overwatch")
            {
                var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
                exe = new[] { Path.Combine(pf, "Overwatch", "_retail_", "Overwatch.exe"), Path.Combine(pf, "Overwatch", "Overwatch.exe") }.FirstOrDefault(File.Exists);
            }
            if (exe != null) found.Add((k, exe));
        }
        return found;
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")] private static partial Regex PathLine();
    [GeneratedRegex("\"installdir\"\\s+\"([^\"]+)\"")] private static partial Regex InstallDirLine();
    [GeneratedRegex("\"appid\"\\s+\"(\\d+)\"")] private static partial Regex AppIdLine();
}
