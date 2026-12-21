using System.Text.Encodings.Web;
using System.Text.Json;

namespace DeadlockTrainer.Launcher;

public sealed class LaneRule
{
    public string Name { get; set; } = "";
    public string MovementLink { get; set; } = "";
    public string AimLocation { get; set; } = "";
}

public sealed class StatsRules
{
    public const string FileName = "stats-rules.json";

    public static readonly JsonSerializerOptions ReadOptions = new() { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    public static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public string ApiBase { get; set; } = "https://api.deadlock-api.com";
    public string Language { get; set; } = "russian";
    public int MatchCount { get; set; } = 50;
    public int SnapshotSeconds { get; set; } = 540;
    public int MinLaneMatches { get; set; } = 5;
    public double ShareThreshold { get; set; } = 0.5;
    public double AccuracyGapPoints { get; set; } = 3;
    public int CatalogDays { get; set; } = 7;
    public int DefenseMaxCost { get; set; } = 3200;
    public int DefenseItems { get; set; } = 3;
    public int KillersShown { get; set; } = 5;
    public int CounterItems { get; set; } = 3;
    public long CounterMinMatches { get; set; } = 300;
    public double CounterMinShare { get; set; } = 1.0;
    public double CounterMinGrowth { get; set; } = 1.0;
    public double CounterMinRatio { get; set; } = 1.1;
    public int CounterMinBadge { get; set; }
    public double AutoRefreshHours { get; set; } = 3;
    public string MovementLink { get; set; } = "https://hyperline.gg/movement";

    public Dictionary<string, LaneRule> Lanes { get; set; } = new()
    {
        ["1"] = new LaneRule { Name = "Жёлтая", AimLocation = "yellow" },
        ["4"] = new LaneRule { Name = "Синяя", AimLocation = "blue" },
        ["6"] = new LaneRule { Name = "Зелёная", AimLocation = "green" },
    };

    public Dictionary<string, string[]> DefenseProperties { get; set; } = new()
    {
        [DamageKind.Bullet] = ["BulletResist"],
        [DamageKind.Spirit] = ["TechResist"],
        [DamageKind.Melee] = ["MeleeResistPercent"],
    };

    public Dictionary<string, string[]> DefenseOverride { get; set; } = new();

    public static string FilePath => Path.Combine(AppContext.BaseDirectory, FileName);

    public static StatsRules Load()
    {
        try
        {
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<StatsRules>(File.ReadAllText(FilePath), ReadOptions) ?? new StatsRules();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
        }
        return new StatsRules();
    }

    public void Save(string path)
    {
        File.WriteAllText(path, JsonSerializer.Serialize(this, WriteOptions));
    }

    public string LaneName(int lane)
    {
        return Lanes.TryGetValue(lane.ToString(), out var rule) && rule.Name.Length > 0 ? rule.Name : $"Линия {lane}";
    }

    public string LaneMovementLink(int lane)
    {
        return Lanes.TryGetValue(lane.ToString(), out var rule) && rule.MovementLink.Length > 0 ? rule.MovementLink : MovementLink;
    }

    public string LaneAimLocation(int lane)
    {
        return Lanes.TryGetValue(lane.ToString(), out var rule) ? rule.AimLocation : "";
    }

    public string Signature => Language + "|" + string.Join(";", DefenseProperties.OrderBy(p => p.Key).Select(p => p.Key + "=" + string.Join(",", p.Value)));
}

public static class DamageKind
{
    public const string Bullet = "bullet";
    public const string Spirit = "spirit";
    public const string Melee = "melee";

    public static string Title(string kind)
    {
        return kind switch
        {
            Bullet => "пули",
            Melee => "ближний бой",
            _ => "способности и предметы",
        };
    }

    public static string Against(string kind)
    {
        return kind switch
        {
            Bullet => "Против пуль",
            Melee => "Против ближнего боя",
            _ => "Против способностей",
        };
    }
}
