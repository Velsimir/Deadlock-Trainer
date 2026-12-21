namespace DeadlockTrainer.Launcher;

public sealed class StatsData
{
    readonly long _accountId;
    readonly StatsRules _rules;
    readonly Catalog _catalog;
    readonly Counters _counters;
    readonly DateTime _builtUtc;

    StatsData(List<MatchRecord> matches, long accountId, StatsRules rules, Catalog catalog, Counters counters, DateTime builtUtc)
    {
        Matches = matches;
        _accountId = accountId;
        _rules = rules;
        _catalog = catalog;
        _counters = counters;
        _builtUtc = builtUtc;
    }

    public List<MatchRecord> Matches { get; }

    public StatsRules Rules => _rules;

    public static StatsData? Load(LauncherSettings settings, StatsReport? full)
    {
        if (full is not { Version: StatsReport.CurrentVersion, Matches: > 0 }) return null;
        var rules = StatsRules.Load();
        var cache = MatchCache.Load(settings.DataDir, full.AccountId, rules.SnapshotSeconds);
        var catalog = Catalog.ReadCached(settings.DataDir);
        if (cache.Matches.Count == 0 || catalog == null) return null;
        return new StatsData(cache.Matches, full.AccountId, rules, catalog, Counters.ReadCached(settings.DataDir), full.BuiltUtc);
    }

    public StatsReport Build(MatchFilter filter)
    {
        var report = StatsCalculator.Build(Matches.Where(filter.Fits).ToList(), _accountId, _rules, _catalog, _counters);
        report.BuiltUtc = _builtUtc;
        return report;
    }

    public List<(string Text, string Value)> Heroes()
    {
        return Matches.GroupBy(m => m.HeroId).Where(g => g.Key != 0)
            .OrderByDescending(g => g.Count()).ThenBy(g => _catalog.Hero(g.Key))
            .Select(g => ($"{_catalog.Hero(g.Key)} · {g.Count()}", g.Key.ToString()))
            .ToList();
    }

    public List<(string Text, string Value)> Lanes()
    {
        var order = _rules.Lanes.Keys.ToList();
        return Matches.Where(m => m.Lane != 0).GroupBy(m => m.Lane)
            .OrderBy(g => order.IndexOf(g.Key.ToString()) < 0 ? int.MaxValue : order.IndexOf(g.Key.ToString()))
            .Select(g => ($"{_rules.LaneName(g.Key)} · {g.Count()}", g.Key.ToString()))
            .ToList();
    }
}
