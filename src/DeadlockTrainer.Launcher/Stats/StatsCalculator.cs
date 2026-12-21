namespace DeadlockTrainer.Launcher;

public static class StatsCalculator
{
    public const int RankedMode = 4;
    const int CausesShown = 4;
    const int LaneCausesShown = 3;
    const double SecondKindPercent = 30;
    const int MatchKillersShown = 5;
    const int KillerCausesShown = 3;

    public static List<(int Me, int Enemy)> KillerPairs(List<MatchRecord> matches, StatsRules rules)
    {
        var pairs = TopKillers(matches.SelectMany(m => m.Lethal), rules.KillersShown).Select(k => (OwnHero(matches, k.HeroId), k.HeroId)).ToList();
        var perMatch = matches.Select(m => (m.HeroId, Killers: TopKillers(m.Lethal, MatchKillersShown))).ToList();
        pairs.AddRange(perMatch.Where(m => m.Killers.Count > 0).Select(m => (m.HeroId, m.Killers[0].HeroId)));
        pairs.AddRange(perMatch.SelectMany(m => m.Killers.Skip(1).Select(k => (m.HeroId, k.HeroId))));
        return pairs.Where(p => p.Item1 != 0 && p.Item2 != 0).Distinct().ToList();
    }

    static int OwnHero(IEnumerable<MatchRecord> matches, int killerId)
    {
        return matches.Where(m => m.HeroId != 0)
            .GroupBy(m => m.HeroId)
            .Select(g => (HeroId: g.Key, Damage: g.Sum(m => m.Lethal.Where(s => s.HeroId == killerId).Sum(s => (long)s.Total))))
            .Where(g => g.Damage > 0)
            .OrderByDescending(g => g.Damage).ThenBy(g => g.HeroId)
            .Select(g => g.HeroId)
            .FirstOrDefault();
    }

    public static StatsReport Build(List<MatchRecord> matches, long accountId, StatsRules rules, Catalog catalog, Counters counters)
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
        report.DeathItems = Usage(Items(report.DeathKinds, rules, catalog), matches, catalog, "");

        foreach (var killer in TopKillers(lethal, rules.KillersShown))
        {
            var own = lethal.Where(s => s.HeroId == killer.HeroId).ToList();
            var name = catalog.Hero(killer.HeroId);
            var against = matches.Where(m => m.Lethal.Any(s => s.HeroId == killer.HeroId && s.Total > 0)).ToList();
            var kinds = Kinds(own, s => s.Total, catalog);
            var mine = OwnHero(against, killer.HeroId);
            var advice = counters.For(mine, killer.HeroId, catalog.Hero(mine), name, catalog, rules);
            if (advice.Count == 0) advice = Items(kinds.Take(1).ToList(), rules, catalog);
            report.Killers.Add(new KillerReport
            {
                HeroId = killer.HeroId,
                Hero = name,
                Percent = killer.Percent,
                Matches = against.Count,
                Kinds = kinds,
                Causes = Causes(own, s => s.Total, catalog, KillerCausesShown),
                Items = Usage(advice, against, catalog, ", где он тебя убивал"),
            });
        }

        foreach (var match in matches.OrderByDescending(m => m.StartTime))
        {
            var kinds = Kinds(match.Lethal, s => s.Total, catalog);
            var killers = TopKillers(match.Lethal, MatchKillersShown);
            foreach (var killer in killers) killer.Hero = catalog.Hero(killer.HeroId);
            var items = killers.Count > 0 ? counters.For(match.HeroId, killers[0].HeroId, catalog.Hero(match.HeroId), killers[0].Hero, catalog, rules) : [];
            items.AddRange(Items(kinds.Take(1).ToList(), rules, catalog));
            var purchases = Purchases(match, catalog);
            foreach (var item in items)
            {
                item.Have = purchases.TryGetValue(item.Class, out var bought);
                item.Owned = item.Have ? $"Куплен на {Clock(bought)}." : "В этом матче не покупал.";
            }
            report.MatchList.Add(new MatchReport
            {
                MatchId = match.MatchId,
                StartTime = match.StartTime,
                HeroId = match.HeroId,
                Hero = catalog.Hero(match.HeroId),
                Win = match.Win,
                Ranked = match.MatchMode == RankedMode,
                Kills = match.Kills,
                Deaths = match.Deaths,
                Assists = match.Assists,
                Details = match.Details,
                Lane = match.Lane,
                LaneName = match.Lane == 0 ? "" : rules.LaneName(match.Lane),
                Accuracy = Percent(match.HeroHits, match.HeroShots),
                Me = match.Me,
                Rivals = match.Rivals,
                Killers = killers,
                Kinds = kinds,
                Causes = Causes(match.Lethal, s => s.Total, catalog, CausesShown),
                Items = items,
                Bought = match.Bought.Where(b => catalog.Shop.ContainsKey(b.ItemId)).OrderBy(b => b.Time)
                    .Select(b => (Item: catalog.Shop[b.ItemId], Entry: b))
                    .Select(p => new BoughtReport { Class = p.Item.Class, Name = p.Item.Name, Cost = p.Item.Cost, Image = p.Item.Image, Time = p.Entry.Time, Sold = p.Entry.Sold })
                    .ToList(),
            });
        }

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
        var time = Clock(rules.SnapshotSeconds);
        bool Often(int ahead) => n - ahead >= rules.ShareThreshold * n;
        string Count(int ahead) => $"в {n - ahead} из {OutOf(n)}";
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

        var farm = new Advice { Lane = lane.Lane, LaneName = lane.Name, Kind = AdviceKind.Farm, Title = $"Денаи и добивание: {title} линия", Mode = "lane", Location = rules.LaneAimLocation(lane.Lane) };
        if (souls) farm.Reasons.Add($"К {time} позади по душам {Count(lane.SoulsAhead)}.");
        if (creeps) farm.Reasons.Add($"Меньше добитых крипов {Count(lane.CreepsAhead)}.");
        if (denies) farm.Reasons.Add($"Меньше денаев {Count(lane.DeniesAhead)}.");
        farm.Details.Add(farm.Location.Length > 0 ? "Кнопка запустит «Денаи и добивание» сразу на этой линии." : "Запусти «Денаи и добивание» и выбери линию.");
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
            survival.Items = Usage(Items(kinds, rules, catalog), matches, catalog, " на этой линии");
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

    static Dictionary<string, int> Purchases(MatchRecord match, Catalog catalog)
    {
        var result = new Dictionary<string, int>();
        foreach (var bought in match.Bought.OrderBy(b => b.Time))
            if (catalog.Shop.TryGetValue(bought.ItemId, out var item)) result.TryAdd(item.Class, bought.Time);
        return result;
    }

    static List<DefenseItem> Usage(List<DefenseItem> items, List<MatchRecord> matches, Catalog catalog, string where)
    {
        var detailed = matches.Where(m => m.Details).Select(m => Purchases(m, catalog)).ToList();
        if (detailed.Count == 0) return items;
        foreach (var item in items)
        {
            var count = detailed.Count(p => p.ContainsKey(item.Class));
            item.Have = count * 2 >= detailed.Count;
            item.Owned = count == 0 ? $"Не покупал ни разу за {Ui.Matches(detailed.Count)}{where}." : $"Покупал в {count} из {OutOf(detailed.Count)}{where}.";
        }
        return items;
    }

    static string OutOf(int count)
    {
        return count % 10 == 1 && count % 100 != 11 ? $"{count} матча" : $"{count} матчей";
    }

    static string Clock(int seconds)
    {
        return $"{seconds / 60}:{seconds % 60:00}";
    }

    static List<KillerShare> TopKillers(IEnumerable<LethalSource> lethal, int count)
    {
        var list = lethal.Where(s => s.Total > 0).ToList();
        var total = list.Sum(s => (double)s.Total);
        if (total <= 0) return [];
        return list.Where(s => s.HeroId != 0).GroupBy(s => s.HeroId)
            .Select(g => new KillerShare { HeroId = g.Key, Percent = 100.0 * g.Sum(s => s.Total) / total })
            .OrderByDescending(k => k.Percent).ThenBy(k => k.HeroId)
            .Take(count)
            .ToList();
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
        return lethal.Where(s => catalog.Named(s.Source)).GroupBy(s => (Name: catalog.SourceName(s.Source), Hero: catalog.Hero(s.HeroId)))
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
