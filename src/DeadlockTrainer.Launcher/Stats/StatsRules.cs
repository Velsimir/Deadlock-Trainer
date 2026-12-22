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
    public int MatchCount { get; set; } = 50;
    public int SnapshotSeconds { get; set; } = 540;
    public int RequestSeconds { get; set; } = 45;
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
    public int MatchItems { get; set; } = 5;
    public int MissedItems { get; set; } = 5;
    public double LineupMinGrowth { get; set; } = 1.0;
    public double LineupMinRatio { get; set; } = 1.1;
    public double LineupEvenShare { get; set; } = 0.5;
    public double TeamItemWeight { get; set; } = 0.5;
    public double AutoRefreshHours { get; set; } = 1;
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

    public string[] TeamItems { get; set; } =
    [
        "upgrade_healbane", "upgrade_toxic_bullets", "upgrade_inhibitor", "upgrade_banshee_slugs",
        "upgrade_headshot_booster2", "upgrade_bullet_resist_shredder", "upgrade_magic_vulnerability", "upgrade_tech_defense_shredders",
        "upgrade_spirit_sap", "upgrade_withering_whip", "upgrade_greater_withering_whip", "upgrade_suppressor",
        "upgrade_containment", "upgrade_target_stun", "upgrade_targeted_silence", "upgrade_focus_lens", "upgrade_glitch",
        "upgrade_dps_aura", "upgrade_bullet_armor_reduction_aura", "upgrade_health_nova", "upgrade_rescue_beam",
        "upgrade_guardian_ward", "upgrade_divine_barrier", "upgrade_discord",
    ];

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
        return Lanes.TryGetValue(lane.ToString(), out var rule) && rule.Name.Length > 0 ? L.Stored(rule.Name) : L.T($"Линия {lane}", $"Lane {lane}");
    }

    public string LaneMovementLink(int lane)
    {
        return Lanes.TryGetValue(lane.ToString(), out var rule) && rule.MovementLink.Length > 0 ? rule.MovementLink : MovementLink;
    }

    public string LaneAimLocation(int lane)
    {
        return Lanes.TryGetValue(lane.ToString(), out var rule) ? rule.AimLocation : "";
    }

    public string Signature => L.NamesKey + "|" + string.Join(";", DefenseProperties.OrderBy(p => p.Key).Select(p => p.Key + "=" + string.Join(",", p.Value)));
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
            Bullet => L.T("пули", "bullets"),
            Melee => L.T("ближний бой", "melee"),
            _ => L.T("способности и предметы", "abilities and items"),
        };
    }

    public static string Short(string kind)
    {
        return kind switch
        {
            Bullet => L.T("пули", "bullets"),
            Melee => L.T("ближний бой", "melee"),
            _ => L.T("способности", "abilities"),
        };
    }

    public static string Against(string kind)
    {
        return kind switch
        {
            Bullet => L.T("Против пуль", "Against bullets"),
            Melee => L.T("Против ближнего боя", "Against melee"),
            _ => L.T("Против способностей", "Against abilities"),
        };
    }
}
