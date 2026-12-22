using System.Text.Json;

namespace DeadlockTrainer.Launcher;

public sealed class MatchCache
{
    const string FileName = "match-cache.json";
    public const int CurrentVersion = 2;

    public int Version { get; set; } = CurrentVersion;
    public long AccountId { get; set; }
    public int SnapshotSeconds { get; set; }
    public List<MatchRecord> Matches { get; set; } = new();

    public static MatchCache Load(string dataDir, long accountId, int snapshotSeconds)
    {
        try
        {
            var path = Path.Combine(dataDir, FileName);
            if (File.Exists(path) && JsonSerializer.Deserialize<MatchCache>(File.ReadAllText(path), StatsRules.ReadOptions) is { } cache && cache.Version == CurrentVersion && cache.AccountId == accountId && cache.SnapshotSeconds == snapshotSeconds) return cache;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
        }
        return new MatchCache { AccountId = accountId, SnapshotSeconds = snapshotSeconds };
    }

    public void Save(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        File.WriteAllText(Path.Combine(dataDir, FileName), JsonSerializer.Serialize(this));
    }
}

public static class StatsService
{
    const int Parallel = 4;

    public static StatsReport? ReadReport(string dataDir)
    {
        try
        {
            var path = Path.Combine(dataDir, StatsReport.FileName);
            return File.Exists(path) ? JsonSerializer.Deserialize<StatsReport>(File.ReadAllText(path), StatsRules.ReadOptions) : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static long AccountId(LauncherSettings settings)
    {
        return settings.SteamAccountId != 0 ? settings.SteamAccountId : SteamLocator.FindAccountId(settings.SteamExe);
    }

    public static async Task<StatsReport> RunAsync(LauncherSettings settings, StatsRules rules, Action<string> progress, CancellationToken cancel)
    {
        var accountId = AccountId(settings);
        if (accountId == 0) throw new InvalidOperationException(L.T("Не нашёл аккаунт Steam на этом компьютере. Впиши его номер в разделе «Настройки».", "No Steam account found on this computer. Enter its number in Settings."));

        var api = new DeadlockApi(rules);
        progress(L.T("Загружаю историю матчей…", "Loading match history…"));
        List<MatchRecord> matches;
        using (var history = await api.HistoryAsync(accountId, cancel))
            matches = history == null ? [] : MatchParser.History(history.RootElement, rules.MatchCount);
        if (matches.Count == 0) throw new InvalidOperationException(L.T("На deadlock-api.com нет матчей этого аккаунта Steam.", "deadlock-api.com has no matches for this Steam account."));

        var cache = MatchCache.Load(settings.DataDir, accountId, rules.SnapshotSeconds);
        var known = cache.Matches.Where(m => m.Details).ToDictionary(m => m.MatchId);
        for (var i = 0; i < matches.Count; i++)
            if (known.TryGetValue(matches[i].MatchId, out var saved)) matches[i] = saved;

        var missing = matches.Where(m => !m.Complete).ToList();
        var done = 0;
        var limited = false;
        var failed = false;
        using var gate = new SemaphoreSlim(Parallel);
        await Task.WhenAll(missing.Select(async match =>
        {
            await gate.WaitAsync(cancel);
            try
            {
                if (limited) return;
                using var document = await api.MatchAsync(match.MatchId, cancel);
                if (document != null) MatchParser.Fill(match, document.RootElement, accountId, rules.SnapshotSeconds);
            }
            catch (RateLimitException)
            {
                limited = true;
            }
            catch (Exception e) when (e is HttpRequestException or JsonException || e is TaskCanceledException && !cancel.IsCancellationRequested)
            {
                failed = true;
            }
            finally
            {
                gate.Release();
                var count = Interlocked.Increment(ref done);
                progress(L.T($"Загружаю подробности матчей: {count} из {missing.Count}…", $"Loading match details: {count} of {missing.Count}…"));
            }
        }));

        cache.Matches = matches;
        cache.Save(settings.DataDir);

        progress(L.T("Загружаю названия героев и предметов…", "Loading hero and item names…"));
        var catalog = await Catalog.LoadAsync(api, rules, settings.DataDir, cancel);

        var counters = await Counters.LoadAsync(api, rules, settings.DataDir, StatsCalculator.KillerPairs(matches, rules), progress, cancel);
        limited |= counters.Limited;

        var report = StatsCalculator.Build(matches, accountId, rules, catalog, counters);
        progress(L.T("Загружаю картинки героев и предметов…", "Loading hero and item pictures…"));
        var used = counters.Own.Values.SelectMany(o => o.Items.Keys).Concat(matches.SelectMany(m => m.Bought).Select(b => b.ItemId)).Distinct().Where(catalog.Shop.ContainsKey).Select(id => catalog.Shop[id]);
        var items = catalog.Defense.Values.SelectMany(l => l).Concat(used);
        await Pictures.DownloadAsync(api, settings.DataDir, Pictures.Items, items.Select(i => (i.Class, i.Image)), cancel);
        var heroes = matches.SelectMany(m => m.Lethal.Select(s => s.HeroId).Concat(m.Enemies).Append(m.HeroId)).Where(id => id != 0).Distinct();
        await Pictures.DownloadAsync(api, settings.DataDir, Pictures.Heroes, heroes.Select(id => (id.ToString(), catalog.HeroImages.TryGetValue(id, out var url) ? url : "")), cancel);
        if (limited) report.Note = (report.Note + L.T(" Сайт ограничил число запросов — нажми «Обновить» позже.", " The site is limiting requests — press Refresh later.")).Trim();
        else if (failed) report.Note = (report.Note + L.T(" Сайт отдал не всё — нажми «Обновить» позже.", " The site did not return everything — press Refresh later.")).Trim();
        File.WriteAllText(Path.Combine(settings.DataDir, StatsReport.FileName), JsonSerializer.Serialize(report, StatsRules.WriteOptions));
        return report;
    }
}
