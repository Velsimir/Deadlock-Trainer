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
        pairs.AddRange(matches.SelectMany(m => Lineup(m).Select(e => (m.HeroId, e))));
        return pairs.Where(p => p.Item1 != 0 && p.Item2 != 0).Distinct().ToList();
    }

    static List<int> Lineup(MatchRecord match)
    {
        return match.Enemies.Count > 0 ? match.Enemies : match.Lethal.Select(s => s.HeroId).Where(id => id != 0 && id != match.HeroId).Distinct().ToList();
    }

    static List<LineupSignal>? Signals(MatchRecord match, StatsRules rules, Catalog catalog, Counters counters)
    {
        if (!match.Details) return null;
        var enemies = Lineup(match);
        var damage = enemies.ToDictionary(e => e, e => match.Lethal.Where(s => s.HeroId == e).Sum(s => (double)s.Total));
        var total = damage.Values.Sum();
        var even = total > 0 ? rules.LineupEvenShare : 1;
        var weighted = enemies.Select(e => (e, even + (total > 0 ? (1 - even) * enemies.Count * damage[e] / total : 0))).ToList();
        if (counters.ForLineup(match.HeroId, weighted, catalog, rules) is not { } signals) return null;

        var allies = new Dictionary<string, (int Hero, int Time)>();
        foreach (var ally in match.Allies)
            foreach (var (name, time) in Classes(ally.Bought.Select(b => (b.Key, b.Value)), catalog))
                if (!allies.TryGetValue(name, out var known) || time < known.Time) allies[name] = (ally.HeroId, time);

        var hero = catalog.Hero(match.HeroId);
        return signals.Select(signal =>
        {
            var taken = rules.TeamItems.Contains(signal.Item.Class) && allies.ContainsKey(signal.Item.Class);
            var because = string.Join(", ", signal.Because.Select(catalog.Hero));
            var score = taken ? signal.Score * rules.TeamItemWeight : signal.Score;
            var item = Copy(signal.Item);
            item.Value = score;
            item.Share = signal.Share;
            item.Usual = signal.Usual;
            item.Note = L.T(
                $"На герое {hero} его обычно берут в {signal.Usual:0}% матчей, против такого состава — примерно в {signal.Share:0}%. Сильнее всего влияют: {because}.",
                $"On {hero} it is usually bought in {signal.Usual:0}% of matches, against this lineup in about {signal.Share:0}%. Mostly because of: {because}.");
            if (taken) item.Ally = L.T($"Уже есть у союзника: {catalog.Hero(allies[item.Class].Hero)}, {Clock(allies[item.Class].Time)}.", $"An ally already has it: {catalog.Hero(allies[item.Class].Hero)}, {Clock(allies[item.Class].Time)}.");
            return signal with { Item = item, Score = score };
        }).OrderByDescending(s => s.Score).ThenBy(s => s.Item.Class).ToList();
    }

    static List<DefenseItem> Lacking(IEnumerable<LineupSignal> signals, Dictionary<string, int> purchases, Catalog catalog, int count, int maxCost = int.MaxValue)
    {
        var result = new List<DefenseItem>();
        foreach (var signal in signals)
        {
            if (result.Count == count) break;
            var item = signal.Item;
            if (item.Cost > maxCost || purchases.ContainsKey(item.Class)) continue;
            var parts = catalog.Contains(item.Class);
            if (result.Any(r => parts.Contains(r.Class) || catalog.Contains(r.Class).Contains(item.Class))) continue;
            result.Add(item);
        }
        return result;
    }

    static string Correct(IEnumerable<DefenseItem> items, Dictionary<string, int> purchases, int count)
    {
        return string.Join(", ", items.Where(i => purchases.ContainsKey(i.Class)).Take(count).OrderBy(i => purchases[i.Class]).Select(i => $"{i.Name} ({Clock(purchases[i.Class])})"));
    }

    static List<DefenseItem> Missed(List<(MatchRecord Match, List<LineupSignal> Signals)> matches, StatsRules rules, Catalog catalog, int maxCost, string where)
    {
        return matches.SelectMany(m => Lacking(m.Signals, Purchases(m.Match, catalog), catalog, rules.MatchItems, maxCost).Select(i => (Item: i, m.Match.HeroId)))
            .GroupBy(p => p.Item.Class)
            .OrderByDescending(g => g.Count()).ThenByDescending(g => g.Sum(p => p.Item.Value)).ThenBy(g => g.Key)
            .Take(rules.MissedItems)
            .Select(g =>
            {
                var item = Copy(g.First().Item);
                item.Value = g.Count();
                item.Count = g.Count();
                item.Total = matches.Count;
                item.Missing = true;
                item.Short = L.T($"{g.Count()} из {OutOf(matches.Count)}", $"{g.Count()} of {OutOf(matches.Count)}");
                item.Against = L.T("Чаще всего не хватало", "Missing most often");
                item.Note = L.T("На твоих героях: ", "On your heroes: ") + string.Join(", ", g.GroupBy(p => p.HeroId).OrderByDescending(h => h.Count()).ThenBy(h => h.Key).Select(h => $"{catalog.Hero(h.Key)} {h.Count()}")) + ".";
                item.Owned = L.T($"Не хватало в {g.Count()} из {OutOf(matches.Count)}{where}.", $"Missing in {g.Count()} of {OutOf(matches.Count)}{where}.");
                return item;
            }).ToList();
    }

    static DefenseItem Copy(DefenseItem item)
    {
        return new DefenseItem { Class = item.Class, Name = item.Name, Cost = item.Cost, Image = item.Image, Stats = item.Stats, Description = item.Description };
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
            Language = StatsReport.CurrentLanguage,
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
        var signals = matches.ToDictionary(m => m, m => Signals(m, rules, catalog, counters));
        List<(MatchRecord, List<LineupSignal>)> Known(IEnumerable<MatchRecord> list) => list.Where(m => signals[m] != null).Select(m => (m, signals[m]!)).ToList();
        report.DeathItems = Missed(Known(matches), rules, catalog, int.MaxValue, "");
        if (report.DeathItems.Count == 0) report.DeathItems = Usage(Items(report.DeathKinds, rules, catalog), matches, catalog, "");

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
                Items = Usage(advice, against, catalog, L.T(", где он тебя убивал", " where this hero killed you")),
            });
        }

        foreach (var match in matches.OrderByDescending(m => m.StartTime))
        {
            var kinds = Kinds(match.Lethal, s => s.Total, catalog);
            var killers = TopKillers(match.Lethal, MatchKillersShown);
            foreach (var killer in killers) killer.Hero = catalog.Hero(killer.HeroId);
            var purchases = Purchases(match, catalog);
            var lineup = signals[match];
            var items = lineup == null ? [] : Lacking(lineup, purchases, catalog, rules.MatchItems);
            var general = lineup is not { Count: > 0 };
            if (general) items = Items(kinds.Take(1).ToList(), rules, catalog).Where(i => !purchases.ContainsKey(i.Class)).ToList();
            var enemies = new List<KillerReport>();
            var total = match.Lethal.Sum(s => (double)s.Total);
            foreach (var enemy in match.Details ? Lineup(match) : [])
            {
                var own = match.Lethal.Where(s => s.HeroId == enemy).ToList();
                var name = catalog.Hero(enemy);
                var versus = counters.For(match.HeroId, enemy, catalog.Hero(match.HeroId), name, catalog, rules);
                enemies.Add(new KillerReport
                {
                    HeroId = enemy,
                    Hero = name,
                    Percent = total <= 0 ? 0 : 100 * own.Sum(s => (double)s.Total) / total,
                    Matches = 1,
                    Kinds = Kinds(own, s => s.Total, catalog),
                    Causes = Causes(own, s => s.Total, catalog, KillerCausesShown),
                    Items = versus.Where(i => !purchases.ContainsKey(i.Class)).ToList(),
                    Correct = Correct(versus, purchases, rules.CounterItems),
                });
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
                Enemies = enemies.OrderByDescending(e => e.Percent).ThenBy(e => e.HeroId).ToList(),
                Correct = lineup == null ? "" : Correct(lineup.Select(s => s.Item), purchases, rules.MatchItems),
                Lineup = !general,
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
        {
            var played = laned.Where(m => m.Lane == lane.Lane).ToList();
            AddAdvice(report, lane, played, rules, catalog, Missed(Known(played), rules, catalog, rules.DefenseMaxCost, L.T(" на этой линии", " on this lane")));
        }

        if (report.Detailed < report.Matches) report.Note = L.T($"Подробностей нет у {report.Matches - report.Detailed} из {report.Matches} матчей: линии и меткость посчитаны без них.", $"No details for {report.Matches - report.Detailed} of {report.Matches} matches: lanes and accuracy are counted without them.");
        return report;
    }

    static void AddAdvice(StatsReport report, LaneReport lane, List<MatchRecord> matches, StatsRules rules, Catalog catalog, List<DefenseItem> missed)
    {
        var n = lane.Matches;
        var time = Clock(rules.SnapshotSeconds);
        bool Often(int ahead) => n - ahead >= rules.ShareThreshold * n;
        string Count(int ahead) => L.T($"в {n - ahead} из {OutOf(n)}", $"in {n - ahead} of {OutOf(n)}");
        string Title(string russian, string english) => L.T($"{russian}: {lane.Name.ToLowerInvariant()} линия", $"{english}: {lane.Name.ToLowerInvariant()} lane");

        var souls = Often(lane.SoulsAhead);
        var damage = Often(lane.DamageAhead);
        var creeps = Often(lane.CreepsAhead);
        var denies = Often(lane.DeniesAhead);
        var deaths = Often(lane.DeathsAhead);
        var taken = Often(lane.DamageTakenAhead);
        var accuracy = lane.Accuracy > 0 && lane.Accuracy + rules.AccuracyGapPoints <= report.EarlyAccuracy;

        var aim = new Advice { Lane = lane.Lane, LaneName = lane.Name, Kind = AdviceKind.Aim, Title = Title("Аим", "Aim"), Mode = "aim", Location = rules.LaneAimLocation(lane.Lane) };
        if (damage) aim.Reasons.Add(L.T($"К {time} позади соперников по урону по героям {Count(lane.DamageAhead)}.", $"Behind on hero damage by {time} {Count(lane.DamageAhead)}."));
        if (accuracy) aim.Reasons.Add(L.T($"Меткость по героям на линии {lane.Accuracy:0}% против твоих обычных {report.EarlyAccuracy:0}%.", $"Accuracy on heroes on this lane is {lane.Accuracy:0}% against your usual {report.EarlyAccuracy:0}%."));
        aim.Details.Add(aim.Location.Length > 0 ? L.T("Кнопка запустит «Аим» сразу на этой линии.", "The button starts Aim right on this lane.") : L.T("Запусти «Аим» и выбери локацию на этой линии.", "Start Aim and pick a location on this lane."));
        if (aim.Reasons.Count > 0) report.Advice.Add(aim);

        var farm = new Advice { Lane = lane.Lane, LaneName = lane.Name, Kind = AdviceKind.Farm, Title = Title("Денаи и добивание", "Last hits & denies"), Mode = "lane", Location = rules.LaneAimLocation(lane.Lane) };
        if (souls) farm.Reasons.Add(L.T($"К {time} позади по душам {Count(lane.SoulsAhead)}.", $"Behind on souls by {time} {Count(lane.SoulsAhead)}."));
        if (creeps) farm.Reasons.Add(L.T($"Меньше добитых крипов {Count(lane.CreepsAhead)}.", $"Fewer last hits {Count(lane.CreepsAhead)}."));
        if (denies) farm.Reasons.Add(L.T($"Меньше денаев {Count(lane.DeniesAhead)}.", $"Fewer denies {Count(lane.DeniesAhead)}."));
        farm.Details.Add(farm.Location.Length > 0 ? L.T("Кнопка запустит «Денаи и добивание» сразу на этой линии.", "The button starts Last hits & denies right on this lane.") : L.T("Запусти «Денаи и добивание» и выбери линию.", "Start Last hits & denies and pick a lane."));
        if (farm.Reasons.Count > 0) report.Advice.Add(farm);

        var movement = new Advice { Lane = lane.Lane, LaneName = lane.Name, Kind = AdviceKind.Movement, Title = Title("Мувмент", "Movement"), Link = rules.LaneMovementLink(lane.Lane) };
        if (souls) movement.Reasons.Add(L.T($"К {time} позади по душам {Count(lane.SoulsAhead)}.", $"Behind on souls by {time} {Count(lane.SoulsAhead)}."));
        if (deaths) movement.Reasons.Add(L.T($"Больше смертей, чем у соперников, {Count(lane.DeathsAhead)}.", $"More deaths than the enemies {Count(lane.DeathsAhead)}."));
        movement.Details.Add(L.T("Паркурные карты для мувмента — на Hyperline.", "Parkour maps for movement are on Hyperline."));
        if (movement.Reasons.Count > 0) report.Advice.Add(movement);

        var survival = new Advice { Lane = lane.Lane, LaneName = lane.Name, Kind = AdviceKind.Survival, Title = Title("Выживание", "Survival") };
        if (deaths) survival.Reasons.Add(L.T($"Больше смертей, чем у соперников, {Count(lane.DeathsAhead)}.", $"More deaths than the enemies {Count(lane.DeathsAhead)}."));
        if (taken) survival.Reasons.Add(L.T($"Больше полученного урона {Count(lane.DamageTakenAhead)}.", $"More damage taken {Count(lane.DamageTakenAhead)}."));
        if (survival.Reasons.Count == 0) return;

        var lethal = matches.SelectMany(m => m.Lethal).Where(s => s.Early > 0).ToList();
        var kinds = Kinds(lethal, s => s.Early, catalog);
        if (kinds.Count > 0)
        {
            survival.Details.Add(L.T($"Убивало до {time}: ", $"Killed you before {time}: ") + string.Join(", ", kinds.Select(k => $"{k.Title} {k.Percent:0}%")) + ".");
            survival.Details.Add(L.T("Чаще всего: ", "Most often: ") + string.Join("; ", Causes(lethal, s => s.Early, catalog, LaneCausesShown).Select(Describe)) + ".");
            survival.Kinds = kinds;
            survival.Causes = Causes(lethal, s => s.Early, catalog, LaneCausesShown);
            survival.Items = missed.Count > 0 ? missed : Usage(Items(kinds, rules, catalog), matches, catalog, L.T(" на этой линии", " on this lane"));
        }
        else
        {
            survival.Details.Add(L.T($"Смертей до {time} на этой линии в данных нет.", $"No deaths before {time} on this lane in the data."));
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
        return Classes(match.Bought.Select(b => (b.ItemId, b.Time)), catalog);
    }

    static Dictionary<string, int> Classes(IEnumerable<(long ItemId, int Time)> bought, Catalog catalog)
    {
        var result = new Dictionary<string, int>();
        foreach (var (id, time) in bought.OrderBy(b => b.Time))
            if (catalog.Shop.TryGetValue(id, out var item))
                foreach (var part in catalog.Contains(item.Class)) result.TryAdd(part, time);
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
            item.Count = count;
            item.Total = detailed.Count;
            item.Owned = count == 0 ? L.T($"Не покупал ни разу за {Ui.Matches(detailed.Count)}{where}.", $"Never bought in {Ui.Matches(detailed.Count)}{where}.") : L.T($"Покупал в {count} из {OutOf(detailed.Count)}{where}.", $"Bought in {count} of {OutOf(detailed.Count)}{where}.");
        }
        return items;
    }

    static string OutOf(int count)
    {
        if (L.English) return Ui.Matches(count);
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
