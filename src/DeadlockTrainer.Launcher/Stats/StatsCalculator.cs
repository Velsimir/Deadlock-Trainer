namespace DeadlockTrainer.Launcher;

public static class StatsCalculator
{
    const int RankedMode = 4;
    const int CausesShown = 4;
    const int LaneCausesShown = 3;
    const double SecondKindPercent = 30;

    public static StatsReport Build(List<MatchRecord> matches, long accountId, StatsRules rules, Catalog catalog)
    {
        var report = new StatsReport
        {
            BuiltUtc = DateTime.UtcNow,
            AccountId = accountId,
            Matches = matches.Count,
            Detailed = matches.Count(m => m.Details),
            SnapshotSeconds = rules.SnapshotSeconds,
        };
        if (matches.Count == 0) return report;

        report.FromUnix = matches.Min(m => m.StartTime);
        report.ToUnix = matches.Max(m => m.StartTime);
        report.All = Rate(matches);
        report.Ranked = Rate(matches.Where(m => m.MatchMode == RankedMode));
        report.Normal = Rate(matches.Where(m => m.MatchMode != RankedMode));
        report.Kills = matches.Average(m => m.Kills);
        report.Deaths = matches.Average(m => m.Deaths);
        report.Assists = matches.Average(m => m.Assists);
        report.Kda = (matches.Sum(m => m.Kills) + matches.Sum(m => m.Assists)) / (double)Math.Max(1, matches.Sum(m => m.Deaths));
        report.HeroAccuracy = Percent(matches.Sum(m => m.HeroHits), matches.Sum(m => m.HeroShots));
        report.HeadshotShare = Percent(matches.Sum(m => m.HeroHeadshots), matches.Sum(m => m.HeroHits));
        report.EarlyAccuracy = Percent(matches.Sum(m => m.EarlyHits), matches.Sum(m => m.EarlyShots));

        var lethal = matches.SelectMany(m => m.Lethal).ToList();
        report.DeathKinds = Kinds(lethal, s => s.Total, catalog);
        report.DeathCauses = Causes(lethal, s => s.Total, catalog, CausesShown);
        report.DeathItems = Items(report.DeathKinds, rules, catalog);

        var laned = matches.Where(m => m is { Me: not null, Rivals: not null }).ToList();
        var order = rules.Lanes.Keys.Select(k => int.TryParse(k, out var id) ? id : 0).ToList();
        foreach (var group in laned.GroupBy(m => m.Lane).OrderBy(g => order.IndexOf(g.Key) < 0 ? int.MaxValue : order.IndexOf(g.Key)).ThenBy(g => g.Key))
        {
            var list = group.ToList();
            report.Lanes.Add(new LaneReport
            {
                Lane = group.Key,
                Name = rules.LaneName(group.Key),
                Matches = list.Count,
                Wins = list.Count(m => m.Win),
                SoulsAhead = list.Count(m => m.Me!.Souls >= m.Rivals!.Souls),
                DamageAhead = list.Count(m => m.Me!.Damage >= m.Rivals!.Damage),
                CreepsAhead = list.Count(m => m.Me!.Creeps >= m.Rivals!.Creeps),
                DeniesAhead = list.Count(m => m.Me!.Denies >= m.Rivals!.Denies),
                DeathsAhead = list.Count(m => m.Me!.Deaths <= m.Rivals!.Deaths),
                DamageTakenAhead = list.Count(m => m.Me!.DamageTaken <= m.Rivals!.DamageTaken),
                Accuracy = Percent(list.Sum(m => m.EarlyHits), list.Sum(m => m.EarlyShots)),
            });
        }

        foreach (var lane in report.Lanes.Where(l => l.Matches >= rules.MinLaneMatches).OrderBy(l => 100.0 * l.Wins / l.Matches))
            AddAdvice(report, lane, laned.Where(m => m.Lane == lane.Lane).ToList(), rules, catalog);

        if (report.Detailed < report.Matches) report.Note = $"Подробностей нет у {report.Matches - report.Detailed} из {report.Matches} матчей: линии и меткость посчитаны без них.";
        return report;
    }

    static void AddAdvice(StatsReport report, LaneReport lane, List<MatchRecord> matches, StatsRules rules, Catalog catalog)
    {
        var n = lane.Matches;
        var time = $"{rules.SnapshotSeconds / 60}:{rules.SnapshotSeconds % 60:00}";
        bool Often(int ahead) => n - ahead >= rules.ShareThreshold * n;
        string Count(int ahead) => $"в {n - ahead} из {n} матчей";
        var title = lane.Name.ToLowerInvariant();

        var souls = Often(lane.SoulsAhead);
        var damage = Often(lane.DamageAhead);
        var creeps = Often(lane.CreepsAhead);
        var denies = Often(lane.DeniesAhead);
        var deaths = Often(lane.DeathsAhead);
        var taken = Often(lane.DamageTakenAhead);
        var accuracy = lane.Accuracy > 0 && lane.Accuracy + rules.AccuracyGapPoints <= report.EarlyAccuracy;

        var aim = new Advice { Lane = lane.Lane, LaneName = lane.Name, Kind = AdviceKind.Aim, Title = $"Аим: {title} линия", Mode = "aim", Location = rules.LaneAimLocation(lane.Lane) };
        if (damage) aim.Reasons.Add($"К {time} позади соперников по урону по героям {Count(lane.DamageAhead)}.");
        if (accuracy) aim.Reasons.Add($"Меткость по героям на линии {lane.Accuracy:0}% против твоих обычных {report.EarlyAccuracy:0}%.");
        aim.Details.Add(aim.Location.Length > 0 ? "Кнопка запустит «Аим» сразу на этой линии." : "Запусти «Аим» и выбери локацию на этой линии.");
        if (aim.Reasons.Count > 0) report.Advice.Add(aim);

        var farm = new Advice { Lane = lane.Lane, LaneName = lane.Name, Kind = AdviceKind.Farm, Title = $"Денаи и добивание: {title} линия" };
        if (souls) farm.Reasons.Add($"К {time} позади по душам {Count(lane.SoulsAhead)}.");
        if (creeps) farm.Reasons.Add($"Меньше добитых крипов {Count(lane.CreepsAhead)}.");
        if (denies) farm.Reasons.Add($"Меньше денаев {Count(lane.DeniesAhead)}.");
        farm.Details.Add("Упражнение на денаи и добивание в тренажёре ещё в разработке.");
        if (farm.Reasons.Count > 0) report.Advice.Add(farm);

        var movement = new Advice { Lane = lane.Lane, LaneName = lane.Name, Kind = AdviceKind.Movement, Title = $"Мувмент: {title} линия", Link = rules.LaneMovementLink(lane.Lane) };
        if (souls) movement.Reasons.Add($"К {time} позади по душам {Count(lane.SoulsAhead)}.");
        if (deaths) movement.Reasons.Add($"Больше смертей, чем у соперников, {Count(lane.DeathsAhead)}.");
        movement.Details.Add("Паркурные карты для мувмента — на Hyperline.");
        if (movement.Reasons.Count > 0) report.Advice.Add(movement);

        var survival = new Advice { Lane = lane.Lane, LaneName = lane.Name, Kind = AdviceKind.Survival, Title = $"Выживание: {title} линия" };
        if (deaths) survival.Reasons.Add($"Больше смертей, чем у соперников, {Count(lane.DeathsAhead)}.");
        if (taken) survival.Reasons.Add($"Больше полученного урона {Count(lane.DamageTakenAhead)}.");
        if (survival.Reasons.Count == 0) return;

        var lethal = matches.SelectMany(m => m.Lethal).Where(s => s.Early > 0).ToList();
        var kinds = Kinds(lethal, s => s.Early, catalog);
        if (kinds.Count > 0)
        {
            survival.Details.Add($"Убивало до {time}: " + string.Join(", ", kinds.Select(k => $"{k.Title} {k.Percent:0}%")) + ".");
            survival.Details.Add("Чаще всего: " + string.Join("; ", Causes(lethal, s => s.Early, catalog, LaneCausesShown).Select(Describe)) + ".");
            survival.Kinds = kinds;
            survival.Causes = Causes(lethal, s => s.Early, catalog, LaneCausesShown);
            survival.Items = Items(kinds, rules, catalog);
        }
        else
        {
            survival.Details.Add($"Смертей до {time} на этой линии в данных нет.");
        }
        report.Advice.Add(survival);
    }

    public static string Describe(DeathCause cause)
    {
        return cause.Hero.Length > 0 ? $"{cause.Name} — {cause.Hero}, {cause.Percent:0}%" : $"{cause.Name}, {cause.Percent:0}%";
    }

    static List<DefenseItem> Items(List<KindShare> kinds, StatsRules rules, Catalog catalog)
    {
        var result = new List<DefenseItem>();
        foreach (var kind in kinds.Where((k, i) => i == 0 || k.Percent >= SecondKindPercent).Take(2))
            foreach (var item in catalog.DefenseFor(kind.Kind, rules))
                result.Add(new DefenseItem { Class = item.Class, Name = item.Name, Cost = item.Cost, Value = item.Value, Image = item.Image, Stats = item.Stats, Description = item.Description, Against = DamageKind.Against(kind.Kind) });
        return result;
    }

    static List<KindShare> Kinds(List<LethalSource> lethal, Func<LethalSource, int> amount, Catalog catalog)
    {
        var total = lethal.Sum(amount);
        if (total <= 0) return [];
        return lethal.GroupBy(s => catalog.Kind(s.Source))
            .Select(g => new KindShare { Kind = g.Key, Title = DamageKind.Title(g.Key), Percent = 100.0 * g.Sum(amount) / total })
            .OrderByDescending(k => k.Percent)
            .ToList();
    }

    static List<DeathCause> Causes(List<LethalSource> lethal, Func<LethalSource, int> amount, Catalog catalog, int count)
    {
        var total = lethal.Sum(amount);
        if (total <= 0) return [];
        return lethal.Where(s => !Catalog.IsUnnamed(s.Source)).GroupBy(s => (Name: catalog.SourceName(s.Source), Hero: catalog.Hero(s.HeroId)))
            .Select(g => new DeathCause { Name = g.Key.Name, Hero = g.Key.Hero, Kind = catalog.Kind(g.First().Source), Percent = 100.0 * g.Sum(amount) / total })
            .OrderByDescending(c => c.Percent)
            .Take(count)
            .ToList();
    }

    static WinRate Rate(IEnumerable<MatchRecord> matches)
    {
        var list = matches.ToList();
        return new WinRate { Wins = list.Count(m => m.Win), Matches = list.Count };
    }

    static double Percent(long part, long whole)
    {
        return whole <= 0 ? 0 : 100.0 * part / whole;
    }
}
