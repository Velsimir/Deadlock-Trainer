using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DeadlockTrainer.Launcher;

public sealed class CatalogSource
{
    public string Name { get; set; } = "";
    public string Type { get; set; } = "";
    public int Cost { get; set; }
}

public sealed class Catalog
{
    const int CurrentVersion = 4;
    const string CritSuffix = "_crit";
    const string PermanentSection = "innate";
    const string ShopType = "upgrade";
    const string HeroPicture = "icon_image_small";

    static readonly Regex LeadingNumber = new(@"-?\d+([.,]\d+)?", RegexOptions.Compiled);
    static readonly Regex Svg = new("<svg.*?</svg>", RegexOptions.Compiled | RegexOptions.Singleline);
    static readonly Regex Tags = new("<[^>]+>", RegexOptions.Compiled);
    static readonly Regex Spaces = new(@"\s+", RegexOptions.Compiled);

    public int Version { get; set; } = CurrentVersion;
    public DateTime FetchedUtc { get; set; }
    public string Signature { get; set; } = "";
    public Dictionary<int, string> Heroes { get; set; } = new();
    public Dictionary<int, string> HeroImages { get; set; } = new();
    public Dictionary<long, DefenseItem> Shop { get; set; } = new();
    public Dictionary<string, List<string>> Components { get; set; } = new();
    public Dictionary<string, CatalogSource> Sources { get; set; } = new();
    public Dictionary<string, List<DefenseItem>> Defense { get; set; } = new();

    public static async Task<Catalog> LoadAsync(DeadlockApi api, StatsRules rules, string dataDir, CancellationToken cancel)
    {
        var path = PathOf(dataDir);
        var cached = Read(path);
        if (cached != null && cached.Version == CurrentVersion && cached.Signature == rules.Signature && DateTime.UtcNow - cached.FetchedUtc < TimeSpan.FromDays(rules.CatalogDays)) return cached;

        try
        {
            var fresh = new Catalog { FetchedUtc = DateTime.UtcNow, Signature = rules.Signature };
            using (var heroes = await api.HeroesAsync(L.NamesKey, cancel))
                if (heroes != null && heroes.RootElement.ValueKind == JsonValueKind.Array)
                    foreach (var hero in heroes.RootElement.EnumerateArray())
                    {
                        var id = Json.Int(hero, "id");
                        fresh.Heroes[id] = Json.Text(hero, "name");
                        if (hero.TryGetProperty("images", out var images) && Json.Text(images, HeroPicture) is { } url && url.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) fresh.HeroImages[id] = url;
                    }

            using (var items = await api.ItemsAsync(L.NamesKey, cancel))
                if (items != null && items.RootElement.ValueKind == JsonValueKind.Array)
                    foreach (var item in items.RootElement.EnumerateArray())
                        fresh.Add(item, rules);

            foreach (var list in fresh.Defense.Values) list.Sort((a, b) => a.Cost != b.Cost ? a.Cost.CompareTo(b.Cost) : b.Value.CompareTo(a.Value));
            if (fresh.Heroes.Count == 0 || fresh.Sources.Count == 0) return cached ?? fresh;

            Directory.CreateDirectory(dataDir);
            File.WriteAllText(path, JsonSerializer.Serialize(fresh, StatsRules.WriteOptions));
            return fresh;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or IOException or RateLimitException or TaskCanceledException && !cancel.IsCancellationRequested)
        {
            return cached ?? new Catalog();
        }
    }

    public string Hero(int id)
    {
        if (id == 0) return "";
        return Heroes.TryGetValue(id, out var name) && name.Length > 0 ? name : L.T($"герой {id}", $"hero {id}");
    }

    public string SourceName(string source)
    {
        if (Find(source) is { } known) return known.Name;
        return source switch
        {
            "Bullet" => L.T("Пули", "Bullets"),
            "Melee" => L.T("Ближний бой", "Melee"),
            "Ability" or "UnknownAbility" or "ability_unknown" => L.T("Способности без названия", "Unnamed abilities"),
            _ => source,
        };
    }

    public string Kind(string source)
    {
        if (source == "Bullet" || source.StartsWith("citadel_weapon_", StringComparison.Ordinal)) return DamageKind.Bullet;
        if (source == "Melee" || source.Contains("melee", StringComparison.OrdinalIgnoreCase)) return DamageKind.Melee;
        return Find(source)?.Type == "weapon" ? DamageKind.Bullet : DamageKind.Spirit;
    }

    public List<DefenseItem> DefenseFor(string kind, StatsRules rules)
    {
        if (rules.DefenseOverride.TryGetValue(kind, out var classes) && classes.Length > 0)
            return classes.Select(c => Defense.Values.SelectMany(l => l).FirstOrDefault(i => i.Class == c) ?? new DefenseItem { Class = c, Name = Sources.TryGetValue(c, out var s) ? s.Name : c, Cost = Sources.TryGetValue(c, out var t) ? t.Cost : 0 }).ToList();
        if (!Defense.TryGetValue(kind, out var list)) return [];
        return list.Where(i => i.Cost <= rules.DefenseMaxCost).GroupBy(i => i.Cost).Select(g => g.MaxBy(i => i.Value)!).OrderBy(i => i.Cost).Take(rules.DefenseItems).ToList();
    }

    public HashSet<string> Contains(string className)
    {
        var result = new HashSet<string>();
        var queue = new Queue<string>([className]);
        while (queue.TryDequeue(out var next))
            if (result.Add(next) && Components.TryGetValue(next, out var parts))
                foreach (var part in parts) queue.Enqueue(part);
        return result;
    }

    public bool Named(string source)
    {
        return source is "Bullet" or "Melee" || Find(source) != null;
    }

    CatalogSource? Find(string source)
    {
        if (Sources.TryGetValue(source, out var exact)) return exact;
        return source.EndsWith(CritSuffix, StringComparison.Ordinal) && Sources.TryGetValue(source[..^CritSuffix.Length], out var plain) ? plain : null;
    }

    void Add(JsonElement item, StatsRules rules)
    {
        var className = Json.Text(item, "class_name");
        var name = Json.Text(item, "name");
        if (className.Length == 0 || name.Length == 0) return;
        var cost = Json.Int(item, "cost");
        Sources[className] = new CatalogSource { Name = name, Type = Json.Text(item, "type"), Cost = cost };

        var shopable = item.TryGetProperty("shopable", out var flag) && flag.ValueKind == JsonValueKind.True;
        if (!shopable || cost <= 0 || !item.TryGetProperty("properties", out var properties) || properties.ValueKind != JsonValueKind.Object) return;
        if (Json.Items(item, "component_items").Select(c => c.GetString() ?? "").Where(c => c.Length > 0).ToList() is { Count: > 0 } parts) Components[className] = parts;
        if (Json.Text(item, "type") == ShopType)
            Shop[Json.Long(item, "id")] = new DefenseItem { Class = className, Name = name, Cost = cost, Image = Picture(item), Stats = Stats(properties), Description = Describe(item) };
        foreach (var (kind, keys) in rules.DefenseProperties)
        {
            var value = keys.Select(k => Value(properties, k)).DefaultIfEmpty(0).Max();
            if (value <= 0) continue;
            if (!Defense.TryGetValue(kind, out var list)) Defense[kind] = list = new List<DefenseItem>();
            list.Add(new DefenseItem { Class = className, Name = name, Cost = cost, Value = value, Image = Picture(item), Stats = Stats(properties), Description = Describe(item) });
        }
    }

    static string Picture(JsonElement item)
    {
        foreach (var field in new[] { "shop_image", "image" })
            if (Json.Text(item, field) is { } url && url.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return url;
        return "";
    }

    static string Stats(JsonElement properties)
    {
        var parts = new List<string>();
        foreach (var property in properties.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.Object || Json.Text(property.Value, "tooltip_section") != PermanentSection) continue;
            var raw = Json.Text(property.Value, "value");
            var label = Json.Text(property.Value, "label");
            if (label.Length == 0 || !LeadingNumber.IsMatch(raw) || Value(properties, property.Name) == 0) continue;
            var prefix = Json.Text(property.Value, "prefix");
            var sign = prefix.Contains("sign", StringComparison.Ordinal) ? raw.StartsWith('-') ? "" : "+" : prefix;
            parts.Add($"{sign}{raw}{Json.Text(property.Value, "postfix").TrimEnd()} {(L.NamesInEnglish ? label : char.ToLowerInvariant(label[0]) + label[1..])}");
        }
        return string.Join(" · ", parts);
    }

    static string Describe(JsonElement item)
    {
        if (!item.TryGetProperty("description", out var description) || description.ValueKind != JsonValueKind.Object) return "";
        var text = Tags.Replace(Svg.Replace(Json.Text(description, "desc"), ""), "");
        return Spaces.Replace(System.Net.WebUtility.HtmlDecode(text), " ").Trim();
    }

    static double Value(JsonElement properties, string key)
    {
        if (!properties.TryGetProperty(key, out var property)) return 0;
        if (Json.Text(property, "tooltip_section") is { Length: > 0 } section && section != PermanentSection) return 0;
        var raw = property.ValueKind == JsonValueKind.Object ? Json.Text(property, "value") : property.ValueKind == JsonValueKind.String ? property.GetString() ?? "" : property.GetRawText();
        var match = LeadingNumber.Match(raw);
        return match.Success && double.TryParse(match.Value.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var number) ? number : 0;
    }

    public static Catalog? ReadCached(string dataDir)
    {
        return Read(PathOf(dataDir)) is { Version: CurrentVersion } cached ? cached : null;
    }

    static string PathOf(string dataDir)
    {
        return Path.Combine(dataDir, L.NamesInEnglish ? "catalog-english.json" : "catalog.json");
    }

    static Catalog? Read(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<Catalog>(File.ReadAllText(path), StatsRules.ReadOptions) : null;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
