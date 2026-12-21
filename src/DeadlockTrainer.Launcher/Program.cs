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

        if (args.Contains("--stats")) return Headless(settings, "stats", () => StatsAsync(settings));

        var rulesTo = ArgumentAfter(args, "--stats-rules");
        if (rulesTo != null)
        {
            new StatsRules().Save(rulesTo);
            return 0;
        }

        var itemsShot = ArgumentAfter(args, "--screenshot-items");
        if (itemsShot != null)
        {
            var report = StatsService.ReadReport(settings.DataDir);
            if (report == null) return 1;
            var lane = int.TryParse(ArgumentAfter(args, "--lane"), out var number) ? number : 0;
            var advice = report.Advice.FirstOrDefault(a => a.Kind == AdviceKind.Survival && a.Lane == lane);
            return Capture(advice == null ? SurvivalForm.Overall(settings, report) : SurvivalForm.ForLane(settings, advice, report.SnapshotSeconds), itemsShot);
        }

        var form = new LauncherForm(settings);

        var statsShot = ArgumentAfter(args, "--screenshot-stats");
        if (statsShot != null)
        {
            form.Offline = true;
            form.ShowStats();
            return Capture(form, statsShot);
        }

        var screenshot = ArgumentAfter(args, "--screenshot");
        if (screenshot != null)
        {
            form.Offline = true;
            return Capture(form, screenshot);
        }

        var launch = ArgumentAfter(args, "--launch");
        var mode = launch == null ? null : TrainingMode.Find(launch);
        if (mode is { Available: true }) form.StartAutomatically(mode, ArgumentAfter(args, "--location") ?? "");

        Application.Run(form);
        return 0;
    }

    static int Capture(Form form, string path)
    {
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-4000, -4000);
        form.ShowInTaskbar = false;
        form.Show();
        Application.DoEvents();
        using var bitmap = new Bitmap(form.Width, form.Height);
        form.DrawToBitmap(bitmap, new Rectangle(Point.Empty, form.Size));
        bitmap.Save(path, ImageFormat.Png);
        form.Dispose();
        return 0;
    }

    static async Task StatsAsync(LauncherSettings settings)
    {
        var report = await StatsService.RunAsync(settings, StatsRules.Load(), _ => { }, CancellationToken.None);
        void Line(string text) => LauncherLog.Line(settings, "stats: " + text);
        Line($"матчей {report.Matches}, с подробностями {report.Detailed}; винрейт {report.All.Wins}/{report.All.Matches}, рейтинг {report.Ranked.Wins}/{report.Ranked.Matches}, обычные {report.Normal.Wins}/{report.Normal.Matches}");
        Line($"КДА {report.Kills:0.0}/{report.Deaths:0.0}/{report.Assists:0.0} = {report.Kda:0.00}; меткость по героям {report.HeroAccuracy:0.0}%, в голову {report.HeadshotShare:0.0}%, к срезу {report.EarlyAccuracy:0.0}%");
        foreach (var lane in report.Lanes)
            Line($"{lane.Name}: матчей {lane.Matches}, побед {lane.Wins}, души {lane.SoulsAhead}, урон {lane.DamageAhead}, крипы {lane.CreepsAhead}, денаи {lane.DeniesAhead}, смерти {lane.DeathsAhead}, полученный урон {lane.DamageTakenAhead}, меткость {lane.Accuracy:0.0}%");
        Line("убивало: " + string.Join(", ", report.DeathKinds.Select(k => $"{k.Title} {k.Percent:0}%")) + " | " + string.Join("; ", report.DeathCauses.Select(StatsCalculator.Describe)));
        foreach (var advice in report.Advice)
            Line($"совет «{advice.Title}»: {string.Join(" ", advice.Reasons)} → {string.Join(" ", advice.Details)}" + (advice.Items.Count > 0 ? " Купить: " + string.Join(", ", advice.Items.Select(i => $"{i.Name} ({i.Cost}; {i.Stats})")) + "." : ""));
        Line("картинок предметов: " + report.DeathItems.Concat(report.Advice.SelectMany(a => a.Items)).Select(i => i.Class).Distinct().Count(c => File.Exists(ItemImages.PathOf(settings.DataDir, c))));
        if (report.Note.Length > 0) Line(report.Note);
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
