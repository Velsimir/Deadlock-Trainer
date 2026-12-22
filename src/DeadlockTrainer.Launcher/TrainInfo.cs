namespace DeadlockTrainer.Launcher;

sealed record ModeStat(string Best, string Recent, int RecentCount, DateTime Last, string Player);

sealed record DayAdvice(string Mode, string Location, string Title, string Before, string Count, string After);

sealed class TrainInfo
{
    const int Recent = 5;
    const int FormShown = 10;

    public Dictionary<string, ModeStat> Stats { get; } = new();

    public DayAdvice? Advice { get; private init; }

    public List<bool> Form { get; private init; } = new();

    public string Killer { get; private init; } = "";

    public Image? KillerImage { get; private init; }

    public static TrainInfo Read(LauncherSettings settings, StatsReport? report)
    {
        var killer = report?.Killers.FirstOrDefault();
        var info = new TrainInfo
        {
            Advice = report == null ? null : Pick(report),
            Form = report?.MatchList.Take(FormShown).Reverse().Select(m => m.Win).ToList() ?? new List<bool>(),
            Killer = killer?.Hero ?? "",
            KillerImage = killer == null ? null : Pictures.Hero(settings.DataDir, killer.HeroId),
        };

        var aim = TrainingResults.Read(settings.DataDir).Where(r => r.Complete).ToList();
        if (aim.Count > 0) info.Stats[TrainingMode.AimKey] = new ModeStat($"{aim.Max(r => r.Accuracy):0}%", $"{aim.Take(Recent).Average(r => r.Accuracy):0}%", Math.Min(Recent, aim.Count), aim[0].Time, ResultsPage.PlayerName(aim[0].Player));
        foreach (var group in TrainingResults.ReadDrills(settings.DataDir).Where(r => r.Complete).GroupBy(r => r.Drill))
        {
            var runs = group.OrderByDescending(r => r.Time).ToList();
            info.Stats[group.Key] = new ModeStat($"{runs.Max(r => r.Score):0}", $"{runs.Take(Recent).Average(r => r.Score):0.#}", Math.Min(Recent, runs.Count), runs[0].Time, ResultsPage.PlayerName(runs[0].Player));
        }
        return info;
    }

    static DayAdvice? Pick(StatsReport report)
    {
        if (report.Advice.FirstOrDefault(a => a.Kind is AdviceKind.Aim or AdviceKind.Farm) is not { } advice) return null;
        if (report.Lanes.FirstOrDefault(l => l.Lane == advice.Lane) is not { Matches: > 0 } lane) return null;
        var title = L.T($"{lane.Name} линия проседает", $"{lane.Name} lane falls behind");
        var mode = advice.Mode.Length > 0 ? advice.Mode : advice.Kind == AdviceKind.Farm ? TrainingMode.LaneKey : TrainingMode.AimKey;
        DayAdvice Behind(string russian, string english, int ahead) => new(mode, advice.Location, title, L.T($"{russian} позади в", $"Behind on {english} in"), L.T($"{lane.Matches - ahead} из {lane.Matches}", $"{lane.Matches - ahead} of {lane.Matches}"), L.T("матчей", "matches"));

        if (advice.Kind == AdviceKind.Farm)
        {
            var worst = new[] { ("По душам", "souls", lane.SoulsAhead), ("По крипам", "troopers", lane.CreepsAhead), ("По денаям", "denies", lane.DeniesAhead) }.MinBy(w => w.Item3);
            return Behind(worst.Item1, worst.Item2, worst.Item3);
        }
        return lane.DamageAhead * 2 <= lane.Matches || lane.Accuracy <= 0
            ? Behind("По урону", "damage", lane.DamageAhead)
            : new DayAdvice(mode, advice.Location, title, L.T("Меткость на линии", "Accuracy on the lane"), $"{lane.Accuracy:0}%", L.T($"против {report.EarlyAccuracy:0}%", $"vs {report.EarlyAccuracy:0}%"));
    }
}
