using System.Drawing.Imaging;

namespace DeadlockTrainer.Launcher;

static class Program
{
    const int UpdateWaitSeconds = 20;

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
        L.Use(ArgumentAfter(args, "--lang"), ArgumentAfter(args, "--names"));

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
            if (report is { Version: not StatsReport.CurrentVersion }) report = StatsData.Load(settings, report)?.Build(new MatchFilter()) ?? report;
            if (report == null) return 1;
            var lane = int.TryParse(ArgumentAfter(args, "--lane"), out var laneNumber) ? laneNumber : 0;
            var advice = report.Advice.FirstOrDefault(a => a.Kind == AdviceKind.Survival && a.Lane == lane);
            return Capture(advice == null ? SurvivalForm.Overall(settings, report) : SurvivalForm.ForLane(settings, advice, report.SnapshotSeconds), itemsShot);
        }

        var dialogShot = ArgumentAfter(args, "--screenshot-dialog");
        if (dialogShot != null) return Capture(Dialog.Sample("Перезапустить Deadlock?", "Игра запущена без панелей Deadworks: меню тренировки в ней не покажется, пока игру не перезапустить. Это около 30 секунд.", args.Contains("--danger"), "Перезапустить", "Зайти без меню", "Отмена"), dialogShot);

        var form = new LauncherForm(settings);
        if (args.Any(a => a.StartsWith("--screenshot", StringComparison.Ordinal)))
        {
            var size = (ArgumentAfter(args, "--size") ?? "").Split('x');
            form.Size = size.Length == 2 && int.TryParse(size[0], out var width) && int.TryParse(size[1], out var height) ? new Size(Theme.S(width), Theme.S(height)) : form.MinimumSize;
        }

        var statsShot = ArgumentAfter(args, "--screenshot-stats");
        if (statsShot != null)
        {
            form.Offline = true;
            return Capture(form, statsShot, () => form.ShowStats(Filter(args)));
        }

        var screenshot = ArgumentAfter(args, "--screenshot");
        if (screenshot != null)
        {
            form.Offline = true;
            return Capture(form, screenshot);
        }

        var matchesShot = ArgumentAfter(args, "--screenshot-matches");
        if (matchesShot != null)
        {
            form.Offline = true;
            var index = int.TryParse(ArgumentAfter(args, "--match"), out var number) ? number : 0;
            return Capture(form, matchesShot, () => form.ShowMatches(index, args.Contains("--bottom"), Filter(args)));
        }

        var resultsShot = ArgumentAfter(args, "--screenshot-results");
        if (resultsShot != null)
        {
            form.Offline = true;
            return Capture(form, resultsShot, () => form.ShowResults(ArgumentAfter(args, "--drill") ?? ""));
        }

        var settingsShot = ArgumentAfter(args, "--screenshot-settings");
        if (settingsShot != null)
        {
            form.Offline = true;
            return Capture(form, settingsShot, form.ShowSettings);
        }

        var launch = ArgumentAfter(args, "--launch");
        var mode = launch == null ? null : TrainingMode.Find(launch);
        if (mode is { Available: true }) form.StartAutomatically(mode, ArgumentAfter(args, "--location") ?? "");

        using var instance = SingleInstance.Take(TimeSpan.FromSeconds(args.Contains(SelfUpdate.UpdatedArgument) ? UpdateWaitSeconds : 0));
        if (instance == null)
        {
            form.Dispose();
            SingleInstance.ShowOther();
            return 0;
        }

        instance.Attach(form);
        Application.Run(form);
        return 0;
    }

    static MatchFilter Filter(string[] args)
    {
        return new MatchFilter(
            int.TryParse(ArgumentAfter(args, "--hero"), out var hero) ? hero : 0,
            int.TryParse(ArgumentAfter(args, "--lane"), out var lane) ? lane : 0,
            ArgumentAfter(args, "--mode") switch { "ranked" => MatchFilter.Ranked, "normal" => MatchFilter.Normal, _ => 0 },
            ArgumentAfter(args, "--result") switch { "win" => MatchFilter.Win, "loss" => MatchFilter.Loss, _ => 0 });
    }

    static int Capture(Form form, string path, Action? prepare = null)
    {
        form.StartPosition = FormStartPosition.Manual;
        form.Location = new Point(-4000, -4000);
        form.ShowInTaskbar = false;
        form.Show();
        Application.DoEvents();
        if (prepare != null)
        {
            prepare();
            Application.DoEvents();
        }
        var settled = Environment.TickCount64 + 600;
        while (Environment.TickCount64 < settled)
        {
            Application.DoEvents();
            Thread.Sleep(10);
        }
        using var client = Native.Picture(form);
        client.Save(path, ImageFormat.Png);
        if (Environment.GetCommandLineArgs().Contains("--with-list") && VisiblePicker(form) is { } picker)
        {
            using var list = picker.CreateList();
            list.Show(new Point(-3000, -3000));
            Application.DoEvents();
            using var picture = Native.Picture(list);
            picture.Save(Path.ChangeExtension(path, ".list.png"), ImageFormat.Png);
        }
        form.Dispose();
        return 0;
    }

    static Picker? VisiblePicker(Control parent)
    {
        foreach (Control control in parent.Controls)
        {
            if (!control.Visible) continue;
            if (control is Picker picker) return picker;
            if (VisiblePicker(control) is { } inner) return inner;
        }
        return null;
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
        Line("картинок предметов: " + report.DeathItems.Concat(report.Advice.SelectMany(a => a.Items)).Select(i => i.Class).Distinct().Count(c => File.Exists(Pictures.PathOf(settings.DataDir, Pictures.Items, c))));
        foreach (var killer in report.Killers)
            Line($"убийца {killer.Hero}: {killer.Percent:0.0}% в {killer.Matches} матчах; {string.Join(", ", killer.Kinds.Select(k => $"{k.Title} {k.Percent:0}%"))} → {string.Join(", ", killer.Items.Select(i => $"{i.Name} ({i.Cost}; +{i.Value:0.0})"))}");
        Line($"покупки: матчей с покупками {report.MatchList.Count(m => m.Bought.Count > 0)}, всего покупок {report.MatchList.Sum(m => m.Bought.Count)}, советов «куплен» {report.MatchList.Sum(m => m.Items.Count(i => i.Have))} из {report.MatchList.Sum(m => m.Items.Count)}; " + string.Join("; ", report.DeathItems.Select(i => $"{i.Name}: {i.Owned}")));
        var advised = report.MatchList.Where(m => m.Lineup).SelectMany(m => m.Items.Select(i => i.Name)).GroupBy(n => n).OrderByDescending(g => g.Count()).ToList();
        Line($"советы под состав: матчей {report.MatchList.Count(m => m.Lineup)}, разных предметов {advised.Count}; чаще всего: " + string.Join(", ", advised.Take(8).Select(g => $"{g.Key} {g.Count()}")));
        Line($"матчей в списке {report.MatchList.Count}, с предметами {report.MatchList.Count(m => m.Items.Count > 0)}, картинок героев {report.MatchList.Select(m => m.HeroId).Distinct().Count(id => File.Exists(Pictures.PathOf(settings.DataDir, Pictures.Heroes, id.ToString())))}");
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
        await install.EnsureClientAsync(true, text => LauncherLog.Line(settings, "setup: " + text), CancellationToken.None);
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
