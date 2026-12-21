using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DeadlockTrainer.Launcher;

public sealed class ItemRecord
{
    public long Wins { get; set; }
    public long Matches { get; set; }

    [JsonIgnore]
    public double Rate => Matches <= 0 ? 0 : (double)Wins / Matches;
}

public sealed class HeroCounters
{
    public DateTime FetchedUtc { get; set; }
    public Dictionary<long, ItemRecord> Items { get; set; } = new();
}

public sealed class Counters
{
    const string FileName = "counters.json";
    const int Parallel = 4;

    static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    public DateTime BaseUtc { get; set; }
    public Dictionary<long, ItemRecord> Base { get; set; } = new();
    public Dictionary<int, HeroCounters> Heroes { get; set; } = new();

    [JsonIgnore]
    public bool Limited { get; private set; }

    public static async Task<Counters> LoadAsync(DeadlockApi api, StatsRules rules, string dataDir, IReadOnlyCollection<int> heroIds, Action<string> progress, CancellationToken cancel)
    {
        var path = Path.Combine(dataDir, FileName);
        var counters = Read(path) ?? new Counters();
        var age = TimeSpan.FromDays(rules.CatalogDays);
        var now = DateTime.UtcNow;
        var changed = false;

        if (counters.Base.Count == 0 || now - counters.BaseUtc >= age)
        {
            var fresh = await counters.FetchAsync(api, 0, cancel);
            if (fresh != null)
            {
                counters.Base = fresh;
                counters.BaseUtc = now;
                changed = true;
            }
        }

        var missing = heroIds.Where(id => id != 0 && (!counters.Heroes.TryGetValue(id, out var known) || now - known.FetchedUtc >= age)).Distinct().ToList();
        var done = 0;
        using var gate = new SemaphoreSlim(Parallel);
        await Task.WhenAll(missing.Select(async id =>
        {
            await gate.WaitAsync(cancel);
            try
            {
                var fresh = counters.Limited ? null : await counters.FetchAsync(api, id, cancel);
                if (fresh == null) return;
                lock (counters.Heroes) counters.Heroes[id] = new HeroCounters { FetchedUtc = now, Items = fresh };
                changed = true;
            }
            finally
            {
                gate.Release();
                progress($"Загружаю статистику предметов против героев: {Interlocked.Increment(ref done)} из {missing.Count}…");
            }
        }));

        if (changed)
        {
            Directory.CreateDirectory(dataDir);
            File.WriteAllText(path, JsonSerializer.Serialize(counters));
        }
        return counters;
    }

    public List<DefenseItem> For(int heroId, string heroName, Catalog catalog, StatsRules rules)
    {
        if (!Heroes.TryGetValue(heroId, out var hero) || Base.Count == 0) return [];

        var rows = new List<(long Id, double Gain, long Matches)>();
        foreach (var (id, record) in hero.Items)
            if (record.Matches > 0 && Base.TryGetValue(id, out var usual) && usual.Matches > 0)
                rows.Add((id, record.Rate - usual.Rate, record.Matches));
        var total = rows.Sum(r => (double)r.Matches);
        if (total <= 0) return [];
        var shift = rows.Sum(r => r.Gain * r.Matches) / total;

        var result = new List<DefenseItem>();
        foreach (var row in rows.OrderByDescending(r => r.Gain))
        {
            var lift = 100 * (row.Gain - shift);
            if (lift < rules.CounterMinLift || result.Count >= rules.CounterItems) break;
            if (row.Matches < rules.CounterMinMatches || !catalog.Shop.TryGetValue(row.Id, out var item) || item.Cost > rules.CounterMaxCost) continue;
            result.Add(new DefenseItem
            {
                Class = item.Class,
                Name = item.Name,
                Cost = item.Cost,
                Value = lift,
                Image = item.Image,
                Stats = item.Stats,
                Description = item.Description,
                Against = $"Против героя {heroName}",
                Note = $"С этим предметом против героя {heroName} выигрывают на {lift.ToString("0.0", Russian)} п.п. чаще обычного.",
            });
        }
        return result;
    }

    async Task<Dictionary<long, ItemRecord>?> FetchAsync(DeadlockApi api, int enemyHeroId, CancellationToken cancel)
    {
        try
        {
            using var document = await api.ItemStatsAsync(enemyHeroId, cancel);
            if (document == null || document.RootElement.ValueKind != JsonValueKind.Array) return null;
            var result = new Dictionary<long, ItemRecord>();
            foreach (var row in document.RootElement.EnumerateArray())
                result[Json.Long(row, "item_id")] = new ItemRecord { Wins = Json.Long(row, "wins"), Matches = Json.Long(row, "matches") };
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

    public static Counters ReadCached(string dataDir)
    {
        return Read(Path.Combine(dataDir, FileName)) ?? new Counters();
    }

    static Counters? Read(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<Counters>(File.ReadAllText(path), StatsRules.ReadOptions) : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
