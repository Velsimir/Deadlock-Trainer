using System.Text.Json.Serialization;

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

public sealed class BoughtItem
{
    public long ItemId { get; set; }
    public int Time { get; set; }
    public int Sold { get; set; }
}

public sealed class AllyRecord
{
    public int HeroId { get; set; }
    public Dictionary<long, int> Bought { get; set; } = new();
}

public sealed record MatchFilter(int HeroId = 0, int Lane = 0, int Mode = 0, int Result = 0)
{
    public const int Ranked = 1;
    public const int Normal = 2;
    public const int Win = 1;
    public const int Loss = 2;

    public bool IsEmpty => HeroId == 0 && Lane == 0 && Mode == 0 && Result == 0;

    public bool Fits(MatchRecord match)
    {
        return (HeroId == 0 || match.HeroId == HeroId)
            && (Lane == 0 || match.Lane == Lane)
            && (Mode == 0 || (match.MatchMode == StatsCalculator.RankedMode) == (Mode == Ranked))
            && (Result == 0 || match.Win == (Result == Win));
    }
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
    public List<BoughtItem> Bought { get; set; } = new();
    public List<int> Enemies { get; set; } = new();
    public List<AllyRecord> Allies { get; set; } = new();

    [JsonIgnore]
    public bool Complete => Details && Enemies.Count > 0;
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
    public string Note { get; set; } = "";
    public string Ally { get; set; } = "";
    public string Short { get; set; } = "";
    public string Owned { get; set; } = "";
    public bool Have { get; set; }
    public double Share { get; set; }
    public double Usual { get; set; }
    public int Count { get; set; }
    public int Total { get; set; }
    public bool Missing { get; set; }
}

public sealed class BoughtReport
{
    public string Class { get; set; } = "";
    public string Name { get; set; } = "";
    public int Cost { get; set; }
    public string Image { get; set; } = "";
    public int Time { get; set; }
    public int Sold { get; set; }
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

public sealed class KillerShare
{
    public int HeroId { get; set; }
    public string Hero { get; set; } = "";
    public double Percent { get; set; }
}

public sealed class KillerReport
{
    public int HeroId { get; set; }
    public string Hero { get; set; } = "";
    public double Percent { get; set; }
    public int Matches { get; set; }
    public List<KindShare> Kinds { get; set; } = new();
    public List<DeathCause> Causes { get; set; } = new();
    public List<DefenseItem> Items { get; set; } = new();
    public string Correct { get; set; } = "";
}

public sealed class MatchReport
{
    public long MatchId { get; set; }
    public long StartTime { get; set; }
    public int HeroId { get; set; }
    public string Hero { get; set; } = "";
    public bool Win { get; set; }
    public bool Ranked { get; set; }
    public int Kills { get; set; }
    public int Deaths { get; set; }
    public int Assists { get; set; }
    public bool Details { get; set; }
    public int Lane { get; set; }
    public string LaneName { get; set; } = "";
    public double Accuracy { get; set; }
    public LaneSide? Me { get; set; }
    public LaneSide? Rivals { get; set; }
    public List<KillerShare> Killers { get; set; } = new();
    public List<KillerReport> Enemies { get; set; } = new();
    public List<KindShare> Kinds { get; set; } = new();
    public List<DeathCause> Causes { get; set; } = new();
    public List<DefenseItem> Items { get; set; } = new();
    public string Correct { get; set; } = "";
    public bool Lineup { get; set; }
    public List<BoughtReport> Bought { get; set; } = new();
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

    public const int CurrentVersion = 6;

    public int Version { get; set; } = CurrentVersion;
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
    public List<KillerReport> Killers { get; set; } = new();
    public List<MatchReport> MatchList { get; set; } = new();
    public string Note { get; set; } = "";
    public string Language { get; set; } = "";

    public static string CurrentLanguage => L.Key + "|" + L.NamesKey;

    public bool InCurrentLanguage => (Language.Length == 0 ? L.RussianKey + "|" + L.RussianNames : Language) == CurrentLanguage;
}
