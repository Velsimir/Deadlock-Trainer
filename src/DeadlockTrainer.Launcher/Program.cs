using System.Drawing.Imaging;

namespace DeadlockTrainer.Launcher;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        var renderFrom = ArgumentAfter(args, "--render-gameinfo");
        var renderTo = ArgumentAfter(args, "--out");
        if (renderFrom != null && renderTo != null)
        {
            File.WriteAllText(renderTo, GameInfoPatcher.Render(File.ReadAllText(renderFrom)));
            return 0;
        }

        SelfUpdate.CleanupOld();
        var settings = LauncherSettings.Load();

        if (args.Contains("--setup")) return Headless(settings, "setup", () => SetupAsync(settings));
        if (args.Contains("--uninstall")) return Headless(settings, "uninstall", () => UninstallAsync(settings));
        if (args.Contains("--check-update")) return Headless(settings, "check-update", () => UpdateAsync(settings, args.Contains("--apply")));

        var form = new LauncherForm(settings);

        var screenshot = ArgumentAfter(args, "--screenshot");
        if (screenshot != null)
        {
            form.Offline = true;
            form.StartPosition = FormStartPosition.Manual;
            form.Location = new Point(-4000, -4000);
            form.ShowInTaskbar = false;
            form.Show();
            Application.DoEvents();
            using var bitmap = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
            bitmap.Save(screenshot, ImageFormat.Png);
            form.Dispose();
            return 0;
        }

        var launch = ArgumentAfter(args, "--launch");
        var mode = launch == null ? null : TrainingMode.Find(launch);
        if (mode is { Available: true }) form.StartAutomatically(mode);

        Application.Run(form);
        return 0;
    }

    static int Headless(LauncherSettings settings, string name, Func<Task> work)
    {
        try
        {
            Task.Run(work).GetAwaiter().GetResult();
            LauncherLog.Line(settings, $"{name}: ok");
            return 0;
        }
        catch (Exception e)
        {
            LauncherLog.Line(settings, $"{name}: ошибка — {e.Message}");
            return 1;
        }
    }

    static async Task SetupAsync(LauncherSettings settings)
    {
        var install = new GameInstall(settings);
        await install.PrepareAsync(_ => true, text => LauncherLog.Line(settings, "setup: " + text), CancellationToken.None);
        if (settings.PatchGameInfo && GameInfoPatcher.EnsurePatched(settings.DeadlockDir))
        {
            install.MarkGameInfoPatched();
            LauncherLog.Line(settings, "setup: в gameinfo.gi добавлен блок Deadworks");
        }
        LauncherLog.Line(settings, $"setup: игра {settings.DeadlockDir}, данные {settings.DataDir}, Deadworks {(install.DeadworksTag.Length > 0 ? install.DeadworksTag : "поставлен не лаунчером")}");
    }

    static Task UninstallAsync(LauncherSettings settings)
    {
        foreach (var item in new GameInstall(settings).Uninstall()) LauncherLog.Line(settings, "uninstall: " + item);
        return Task.CompletedTask;
    }

    static async Task UpdateAsync(LauncherSettings settings, bool apply)
    {
        var release = await SelfUpdate.CheckAsync(settings, CancellationToken.None);
        LauncherLog.Line(settings, release == null ? $"check-update: новее {SelfUpdate.CurrentText} ничего нет (репозиторий «{settings.UpdateRepo}»)" : $"check-update: доступно {release.Tag}, сейчас {SelfUpdate.CurrentText}");
        if (release != null && apply) await SelfUpdate.ApplyAsync(release, text => LauncherLog.Line(settings, "check-update: " + text), CancellationToken.None);
    }

    static string? ArgumentAfter(string[] args, string name)
    {
        var index = Array.IndexOf(args, name);
        return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
    }
}
