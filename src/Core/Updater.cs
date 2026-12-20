using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;

namespace GSP;

public sealed record ReleaseInfo(Version Version, string Tag, string Url, long Size, string? Sha256);

/// <summary>
/// Checks GSP's GitHub releases, downloads a newer GSP.exe, checks it, and swaps it in
/// with a small hidden PowerShell helper that waits for the app to close.
/// </summary>
public static class Updater
{
    public const string Repo = "ItsTHNDR/GSP", AssetName = "GSP.exe";
    static readonly HttpClient http = MakeClient();

    static HttpClient MakeClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("GSP-Updater");
        c.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return c;
    }

    /// <summary>This build's version. GSP_PRETEND_VERSION overrides it (testing only).</summary>
    public static Version Current =>
        Environment.GetEnvironmentVariable("GSP_PRETEND_VERSION") is { } fake && Version.TryParse(fake, out var v) ? Norm(v)
        : Norm(Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0));

    public static string CurrentText => "v" + Current.ToString(3);

    static Version Norm(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));

    public static Version? ParseTag(string tag) =>
        Version.TryParse(tag.TrimStart('v', 'V').Split('-', '+')[0], out var v) ? Norm(v) : null;

    /// <summary>Reads the latest release from the GitHub API JSON. Only trusts downloads from this repo.</summary>
    public static ReleaseInfo? Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var tag = root.GetProperty("tag_name").GetString() ?? "";
        if (ParseTag(tag) is not { } ver) return null;
        foreach (var a in root.GetProperty("assets").EnumerateArray())
        {
            if (!string.Equals(a.GetProperty("name").GetString(), AssetName, StringComparison.OrdinalIgnoreCase)) continue;
            var url = a.GetProperty("browser_download_url").GetString() ?? "";
            if (!url.StartsWith($"https://github.com/{Repo}/releases/download/", StringComparison.OrdinalIgnoreCase)) return null;
            string? sha = a.TryGetProperty("digest", out var d) && d.GetString() is { } s && s.StartsWith("sha256:") ? s[7..].ToLowerInvariant() : null;
            return new ReleaseInfo(ver, tag, url, a.GetProperty("size").GetInt64(), sha);
        }
        return null;
    }

    /// <summary>The newer release, or null if this is the latest.</summary>
    public static async Task<ReleaseInfo?> CheckAsync()
    {
        var json = await http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest");
        var rel = Parse(json) ?? throw new InvalidOperationException("The latest release has no GSP.exe");
        return rel.Version > Current ? rel : null;
    }

    static string UpdateFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GSP", "update");

    /// <summary>Downloads the release exe and checks size, sha256 and version. Returns the file path.</summary>
    public static async Task<string> DownloadAsync(ReleaseInfo rel, IProgress<int>? progress = null)
    {
        Directory.CreateDirectory(UpdateFolder);
        foreach (var old in Directory.GetFiles(UpdateFolder)) try { File.Delete(old); } catch { }
        var path = Path.Combine(UpdateFolder, $"GSP-{rel.Tag}.exe");
        var part = path + ".part";

        using (var resp = await http.GetAsync(rel.Url, HttpCompletionOption.ResponseHeadersRead))
        {
            resp.EnsureSuccessStatusCode();
            await using var src = await resp.Content.ReadAsStreamAsync();
            await using var dst = File.Create(part);
            var buf = new byte[81920];
            long done = 0;
            int n, last = -1;
            while ((n = await src.ReadAsync(buf)) > 0)
            {
                await dst.WriteAsync(buf.AsMemory(0, n));
                done += n;
                int pct = rel.Size > 0 ? (int)(done * 100 / rel.Size) : 0;
                if (pct != last) { last = pct; progress?.Report(pct); }
            }
        }

        string? why = Verify(part, rel);
        if (why != null) { File.Delete(part); throw new InvalidDataException(why); }
        File.Move(part, path, true);
        return path;
    }

    /// <summary>Null if the file is the exe the release promised.</summary>
    public static string? Verify(string file, ReleaseInfo rel)
    {
        if (new FileInfo(file).Length != rel.Size) return "Download was incomplete";
        if (rel.Sha256 != null)
        {
            using var fs = File.OpenRead(file);
            if (Convert.ToHexStringLower(SHA256.HashData(fs)) != rel.Sha256) return "Download didn't match the release (checksum)";
        }
        var info = FileVersionInfo.GetVersionInfo(file);
        if (!Version.TryParse(info.FileVersion, out var fv) || Norm(fv) != rel.Version) return "Downloaded file has the wrong version";
        return null;
    }

    /// <summary>
    /// Wait for the app to close, put the new exe in place (via a temp name so a failed copy never leaves a broken exe),
    /// then start it. If the swap fails, the old version starts again.
    /// </summary>
    public static string HelperScript(int pid, string newExe, string target)
    {
        static string Q(string s) => "'" + s.Replace("'", "''") + "'";
        return $$"""
            $new = {{Q(newExe)}}; $me = {{Q(target)}}; $tmp = $me + '.new'; $ok = $false
            Wait-Process -Id {{pid}} -Timeout 60 -ErrorAction SilentlyContinue
            for ($i = 0; $i -lt 20 -and -not $ok; $i++) {
              try { Copy-Item -LiteralPath $new -Destination $tmp -Force -ErrorAction Stop; Move-Item -LiteralPath $tmp -Destination $me -Force -ErrorAction Stop; $ok = $true }
              catch { Start-Sleep -Milliseconds 500 }
            }
            Remove-Item -LiteralPath $tmp -ErrorAction SilentlyContinue
            if ($ok) { Remove-Item -LiteralPath $new -ErrorAction SilentlyContinue }
            Start-Process -FilePath $me -ArgumentList $(if ($ok) { '--updated' } else { '--update-failed' })
            """;
    }

    /// <summary>Starts the hidden helper that swaps in newExe once this app closes. The caller then closes the app.</summary>
    public static void Install(string newExe, string? target = null, int? waitForPid = null)
    {
        target ??= Environment.ProcessPath ?? throw new InvalidOperationException("Can't find the running exe");
        var dir = Path.GetDirectoryName(target)!;
        var probe = Path.Combine(dir, ".gsp-write-test");   // make sure we can write there before closing
        File.WriteAllText(probe, "");
        File.Delete(probe);

        var script = HelperScript(waitForPid ?? Environment.ProcessId, newExe, target);
        var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(script));
        Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -EncodedCommand {encoded}")
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir,
        })?.Dispose();
    }
}
