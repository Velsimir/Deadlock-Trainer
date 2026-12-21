namespace DeadlockTrainer.Launcher;

public sealed class LaneSide
{
    public double Souls { get; set; }
    public double Damage { get; set; }
    public double Creeps { get; set; }
    public double Denies { get; set; }
    public double Deaths { get; set; }
    public double DamageTaken { get; set; }
}

public sealed class LethalSource
{
    public int HeroId { get; set; }
    public string Source { get; set; } = "";
    public int Total { get; set; }
    public int Early { get; set; }
}

public sealed class MatchRecord
{
    public long MatchId { get; set; }
    public long StartTime { get; set; }
    public int MatchMode { get; set; }
    public int HeroId { get; set; }
    public bool Win { get; set; }
    public int Kills { get; set; }
    public int Deaths { get; set; }
    public int Assists { get; set; }
    public bool Details { get; set; }
    public int Lane { get; set; }
    public int HeroShots { get; set; }
    public int HeroHits { get; set; }
    public int HeroHeadshots { get; set; }
    public int EarlyShots { get; set; }
    public int EarlyHits { get; set; }
    public LaneSide? Me { get; set; }
    public LaneSide? Rivals { get; set; }
    public List<LethalSource> Lethal { get; set; } = new();
}

public sealed class WinRate
{
    public int Wins { get; set; }
    public int Matches { get; set; }
    public double Percent => Matches == 0 ? 0 : 100.0 * Wins / Matches;
}

public sealed class LaneReport
{
    public int Lane { get; set; }
    public string Name { get; set; } = "";
    public int Matches { get; set; }
    public int Wins { get; set; }
    public int SoulsAhead { get; set; }
    public int DamageAhead { get; set; }
    public int CreepsAhead { get; set; }
    public int DeniesAhead { get; set; }
    public int DeathsAhead { get; set; }
    public int DamageTakenAhead { get; set; }
    public double Accuracy { get; set; }
}

public sealed class KindShare
{
    public string Kind { get; set; } = "";
    public string Title { get; set; } = "";
    public double Percent { get; set; }
}

public sealed class DeathCause
{
    public string Name { get; set; } = "";
    public string Hero { get; set; } = "";
    public string Kind { get; set; } = "";
    public double Percent { get; set; }
}

public sealed class DefenseItem
{
    public string Class { get; set; } = "";
    public string Name { get; set; } = "";
    public int Cost { get; set; }
    public double Value { get; set; }
    public string Image { get; set; } = "";
    public string Stats { get; set; } = "";
    public string Description { get; set; } = "";
    public string Against { get; set; } = "";
}

public sealed class Advice
{
    public int Lane { get; set; }
    public string LaneName { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Title { get; set; } = "";
    public List<string> Reasons { get; set; } = new();
    public List<string> Details { get; set; } = new();
    public string Link { get; set; } = "";
    public string Mode { get; set; } = "";
    public string Location { get; set; } = "";
    public List<KindShare> Kinds { get; set; } = new();
    public List<DeathCause> Causes { get; set; } = new();
    public List<DefenseItem> Items { get; set; } = new();
}

public static class AdviceKind
{
    public const string Aim = "aim";
    public const string Farm = "farm";
    public const string Movement = "movement";
    public const string Survival = "survival";
}

public sealed class StatsReport
{
    public const string FileName = "match-stats.json";

    public int Version { get; set; } = 2;
    public DateTime BuiltUtc { get; set; }
    public long AccountId { get; set; }
    public int Matches { get; set; }
    public int Detailed { get; set; }
    public long FromUnix { get; set; }
    public long ToUnix { get; set; }
    public int SnapshotSeconds { get; set; }
    public WinRate All { get; set; } = new();
    public WinRate Ranked { get; set; } = new();
    public WinRate Normal { get; set; } = new();
    public double Kills { get; set; }
    public double Deaths { get; set; }
    public double Assists { get; set; }
    public double Kda { get; set; }
    public double HeroAccuracy { get; set; }
    public double HeadshotShare { get; set; }
    public double EarlyAccuracy { get; set; }
    public List<LaneReport> Lanes { get; set; } = new();
    public List<KindShare> DeathKinds { get; set; } = new();
    public List<DeathCause> DeathCauses { get; set; } = new();
    public List<DefenseItem> DeathItems { get; set; } = new();
    public List<Advice> Advice { get; set; } = new();
    public string Note { get; set; } = "";
}
