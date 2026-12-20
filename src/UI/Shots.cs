using System.Drawing.Imaging;

namespace GSP;

/// <summary>--screenshot out.png [main|empty|disclaimer|unknown|custom]: draws a window off-screen to a PNG. Point GSP_DATA at a scratch folder first.</summary>
static class Shots
{
    public static int Take(string path, string what)
    {
        Form form = what switch
        {
            "disclaimer" => new MessageDialog("Before you start", Program.Disclaimer, null, "Exit", "I understand"),
            "unknown" => new UnknownGameDialog(Environment.ProcessPath!),
            "custom" => new CustomServersDialog(new GameEntry()),
            "settings" => new SettingsDialog(),
            "update" => new MessageDialog("Update Available!", "GSP v0.1.1 is out. You have v0.1.0.", null, "Later", "Update now"),
            _ => new MainForm(),
        };
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-20000, -20000);
        form.ShowInTaskbar = false;

        void Save()
        {
            Application.DoEvents();
            // DrawToBitmap draws the whole window with its frame: draw it all, then crop to the client area
            using var full = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(full, new Rectangle(Point.Empty, form.Size));
            var origin = form.PointToScreen(Point.Empty);
            var client = new Rectangle(origin.X - form.Left, origin.Y - form.Top, form.ClientSize.Width, form.ClientSize.Height);
            using var bmp = full.Clone(client, full.PixelFormat);
            bmp.Save(path, ImageFormat.Png);
            form.Close();
        }

        if (form is MainForm main && AppSettings.Current.Games.Count > 0)
        {
            main.LoadDone += () => main.BeginInvoke(async () => { await Task.Delay(400); Save(); });
            var guard = new System.Windows.Forms.Timer { Interval = 30000 };
            guard.Tick += (_, _) => { guard.Stop(); Save(); };
            guard.Start();
        }
        else form.Shown += (_, _) => form.BeginInvoke(Save);
        Application.Run(form);
        return 0;
    }
}
