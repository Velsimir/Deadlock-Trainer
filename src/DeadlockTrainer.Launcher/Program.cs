using System.Drawing.Imaging;

namespace DeadlockTrainer.Launcher;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var renderFrom = ArgumentAfter(args, "--render-gameinfo");
        var renderTo = ArgumentAfter(args, "--out");
        if (renderFrom != null && renderTo != null)
        {
            File.WriteAllText(renderTo, GameInfoPatcher.Render(File.ReadAllText(renderFrom)));
            return;
        }

        var settings = LauncherSettings.Load();
        var form = new LauncherForm(settings);

        var screenshot = ArgumentAfter(args, "--screenshot");
        if (screenshot != null)
        {
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-4000, -4000);
            form.ShowInTaskbar = false;
            form.Show();
            Application.DoEvents();
            using var bitmap = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
            bitmap.Save(screenshot, ImageFormat.Png);
            form.Dispose();
            return;
        }

        var launch = ArgumentAfter(args, "--launch");
        var mode = launch == null ? null : TrainingMode.Find(launch);
        if (mode is { Available: true }) form.StartAutomatically(mode);

        Application.Run(form);
    }

    static string? ArgumentAfter(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
