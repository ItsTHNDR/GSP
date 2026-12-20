using System.Diagnostics;

namespace GSP;

static class Program
{
    /// <summary>Taking a --screenshot: no admin prompt, no focus stealing.</summary>
    public static bool Shooting;

    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        if (args.Length >= 3 && args[0] == "--make-icon") { Logo.WriteIco(args[1]); Logo.WritePreview(args[2]); return 0; }
#if SELFTEST
        if (args.Length >= 2 && args[0] == "--selftest") return SelfTest.Run(args[1]);
#endif
        if (args.Length >= 2 && args[0] == "--screenshot") { Shooting = true; return Shots.Take(args[1], args.Length > 2 ? args[2] : "main"); }

        // Firewall and hosts changes need admin: ask once at start
        if (args.Contains("--update-now")) return UpdateNow();

        if (args.Contains("--updated")) StartNote = $"Updated to {Updater.CurrentText}";
        if (args.Contains("--update-failed")) StartNote = "Update failed, still on " + Updater.CurrentText;

        if (!Blocker.IsAdmin && !args.Contains("--elevated"))
        {
            try
            {
                var pass = string.Join(" ", args.Where(a => a is "--updated" or "--update-failed").Append("--elevated"));
                Process.Start(new ProcessStartInfo(Environment.ProcessPath!, pass) { UseShellExecute = true, Verb = "runas" })?.Dispose();
                return 0;
            }
            catch { /* said no: run without admin, Apply will ask again */ }
        }

        if (!AppSettings.Current.AcceptedDisclaimer)
        {
            if (MessageDialog.Show(null, "Before you start", Disclaimer, null, "Exit", "I understand") != 1) return 0;
            AppSettings.Current.AcceptedDisclaimer = true;
            AppSettings.Current.Save();
        }

        Blocker.SyncState();
        Application.Run(new MainForm());
        return 0;
    }

    /// <summary>Shown in the status line when the window opens (after an update).</summary>
    public static string? StartNote;

    /// <summary>Closing only to update or relaunch as admin: keep the blocks.</summary>
    public static bool Restarting;

    /// <summary>--update-now: check, download and swap without the window (testing).</summary>
    static int UpdateNow()
    {
        var rel = Updater.CheckAsync().GetAwaiter().GetResult();
        if (rel == null) return 1;
        Updater.Install(Updater.DownloadAsync(rel).GetAwaiter().GetResult());
        return 0;
    }

    public const string Disclaimer =
        "GSP picks your game server by blocking the other ones with Windows Firewall and the hosts file. It doesn't touch game files or memory.\n\n" +
        "Game companies don't support this. Blocking servers could break a game's rules, cause disconnects or leaver penalties, and could get your account banned. Use it at your own risk.";

    public static void RelaunchAsAdmin(Form owner)
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas" })?.Dispose();
            Restarting = true;
            Application.Exit();
        }
        catch { }
    }
}
