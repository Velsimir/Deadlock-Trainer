using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeadlockTrainer.Launcher;

public sealed class ItemCounts
{
    public DateTime FetchedUtc { get; set; }
    public Dictionary<long, long> Items { get; set; } = new();
}

public sealed class Counters
{
    public const int CurrentVersion = 2;

    const string FileName = "counters.json";
    const int Parallel = 4;

    static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    public int Version { get; set; }
    public DateTime TotalsUtc { get; set; }
    public Dictionary<int, long> HeroMatches { get; set; } = new();
    public Dictionary<string, long> PairMatches { get; set; } = new();
    public Dictionary<int, ItemCounts> Own { get; set; } = new();
    public Dictionary<string, ItemCounts> Pairs { get; set; } = new();

    [JsonIgnore]
    public bool Limited { get; private set; }

    [JsonIgnore]
    public IEnumerable<(int Me, int Enemy)> Known => Pairs.Keys.Select(Split);

    public static async Task<Counters> LoadAsync(DeadlockApi api, StatsRules rules, string dataDir, IReadOnlyList<(int Me, int Enemy)> pairs, Action<string> progress, CancellationToken cancel)
    {
        var path = Path.Combine(dataDir, FileName);
        var counters = Read(path) ?? new Counters { Version = CurrentVersion };
        var age = TimeSpan.FromDays(rules.CatalogDays);
        var now = DateTime.UtcNow;
        var changed = false;

        if (counters.HeroMatches.Count == 0 || counters.PairMatches.Count == 0 || now - counters.TotalsUtc >= age)
            changed |= await counters.FetchTotalsAsync(api, rules, now, cancel);

        var jobs = new List<(int Me, int Enemy)>();
        foreach (var me in pairs.Select(p => p.Me).Distinct())
            if (me != 0 && (!counters.Own.TryGetValue(me, out var known) || now - known.FetchedUtc >= age)) jobs.Add((me, 0));
        foreach (var pair in pairs.Distinct())
            if (pair.Me != 0 && pair.Enemy != 0 && (!counters.Pairs.TryGetValue(Key(pair.Me, pair.Enemy), out var known) || now - known.FetchedUtc >= age)) jobs.Add(pair);

        var done = 0;
        using var gate = new SemaphoreSlim(Parallel);
        await Task.WhenAll(jobs.Select(async job =>
        {
            await gate.WaitAsync(cancel);
            try
            {
                var fresh = counters.Limited ? null : await counters.FetchAsync(api, rules, job.Me, job.Enemy, cancel);
                if (fresh == null) return;
                var counts = new ItemCounts { FetchedUtc = now, Items = fresh };
                lock (counters.Pairs)
                {
                    if (job.Enemy == 0) counters.Own[job.Me] = counts;
                    else counters.Pairs[Key(job.Me, job.Enemy)] = counts;
                }
                changed = true;
            }
            finally
            {
                gate.Release();
                progress($"Загружаю, что покупают против героев: {Interlocked.Increment(ref done)} из {jobs.Count}…");
            }
        }));

        if (changed)
        {
            Directory.CreateDirectory(dataDir);
            File.WriteAllText(path, JsonSerializer.Serialize(counters));
        }
        return counters;
    }

    public List<DefenseItem> For(int me, int enemy, string myName, string enemyName, Catalog catalog, StatsRules rules)
    {
        if (!Pairs.TryGetValue(Key(me, enemy), out var versus) || !Own.TryGetValue(me, out var usual)) return [];
        if (!PairMatches.TryGetValue(Key(me, enemy), out var pairMatches) || !HeroMatches.TryGetValue(me, out var heroMatches)) return [];
        if (pairMatches <= 0 || heroMatches <= 0) return [];

        var rows = new List<(DefenseItem Item, double Share, double Usual)>();
        foreach (var (id, matches) in versus.Items)
        {
            if (matches < rules.CounterMinMatches || !usual.Items.TryGetValue(id, out var usualMatches) || usualMatches <= 0) continue;
            if (!catalog.Shop.TryGetValue(id, out var item)) continue;
            var share = 100.0 * matches / pairMatches;
            var before = 100.0 * usualMatches / heroMatches;
            if (share < rules.CounterMinShare || share - before < rules.CounterMinGrowth || share / before < rules.CounterMinRatio) continue;
            rows.Add((item, share, before));
        }

        var result = new List<DefenseItem>();
        foreach (var (item, share, before) in rows.OrderByDescending(r => r.Share - r.Usual).ThenBy(r => r.Item.Class).Take(rules.CounterItems))
            result.Add(new DefenseItem
            {
                Class = item.Class,
                Name = item.Name,
                Cost = item.Cost,
                Value = share - before,
                Image = item.Image,
                Stats = item.Stats,
                Description = item.Description,
                Against = $"Против героя {enemyName}",
                Note = $"На герое {myName} против героя {enemyName} его берут в {Number(share)}% матчей — в {Number(share / before)} раза чаще обычного ({Number(before)}%).",
            });
        return result;
    }

    public static Counters ReadCached(string dataDir)
    {
        return Read(Path.Combine(dataDir, FileName)) ?? new Counters { Version = CurrentVersion };
    }

    async Task<bool> FetchTotalsAsync(DeadlockApi api, StatsRules rules, DateTime now, CancellationToken cancel)
    {
        try
        {
            using var heroes = await api.HeroStatsAsync(rules.CounterMinBadge, cancel);
            using var pairs = await api.HeroCounterStatsAsync(rules.CounterMinBadge, cancel);
            if (heroes == null || pairs == null || heroes.RootElement.ValueKind != JsonValueKind.Array || pairs.RootElement.ValueKind != JsonValueKind.Array) return false;

            var heroMatches = new Dictionary<int, long>();
            foreach (var row in heroes.RootElement.EnumerateArray())
                heroMatches[Json.Int(row, "hero_id")] = Json.Long(row, "matches");
            var pairMatches = new Dictionary<string, long>();
            foreach (var row in pairs.RootElement.EnumerateArray())
                pairMatches[Key(Json.Int(row, "hero_id"), Json.Int(row, "enemy_hero_id"))] = Json.Long(row, "matches_played");
            if (heroMatches.Count == 0 || pairMatches.Count == 0) return false;

            HeroMatches = heroMatches;
            PairMatches = pairMatches;
            TotalsUtc = now;
            return true;
        }
        catch (RateLimitException)
        {
            Limited = true;
            return false;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || e is TaskCanceledException && !cancel.IsCancellationRequested)
        {
            return false;
        }
    }

    async Task<Dictionary<long, long>?> FetchAsync(DeadlockApi api, StatsRules rules, int heroId, int enemyHeroId, CancellationToken cancel)
    {
        try
        {
            using var document = await api.ItemStatsAsync(heroId, enemyHeroId, rules.CounterMinBadge, cancel);
            if (document == null || document.RootElement.ValueKind != JsonValueKind.Array) return null;
            var result = new Dictionary<long, long>();
            foreach (var row in document.RootElement.EnumerateArray())
                result[Json.Long(row, "item_id")] = Json.Long(row, "matches");
            return result.Count > 0 ? result : null;
        }
        catch (RateLimitException)
        {
            Limited = true;
            return null;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException || e is TaskCanceledException && !cancel.IsCancellationRequested)
        {
            return null;
        }
    }

    static string Key(int me, int enemy)
    {
        return $"{me}:{enemy}";
    }

    static (int Me, int Enemy) Split(string key)
    {
        var parts = key.Split(':');
        return parts.Length == 2 && int.TryParse(parts[0], out var me) && int.TryParse(parts[1], out var enemy) ? (me, enemy) : (0, 0);
    }

    static string Number(double value)
    {
        return value.ToString("0.0", Russian);
    }

    static Counters? Read(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var counters = JsonSerializer.Deserialize<Counters>(File.ReadAllText(path), StatsRules.ReadOptions);
            return counters?.Version == CurrentVersion ? counters : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
