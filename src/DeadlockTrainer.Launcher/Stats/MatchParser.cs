using System.Text.Json;

namespace DeadlockTrainer.Launcher;

public static class MatchParser
{
    const string ShotsStat = "Enemy Hero Accuracy##Shots";
    const string HitsStat = "Enemy Hero Accuracy##Hits";
    const string HeadshotsStat = "Enemy Hero Accuracy##Headshots";
    const int LethalType = 4;
    const int NormalGameMode = 1;

    public static List<MatchRecord> History(JsonElement root, int count)
    {
        var all = new List<MatchRecord>();
        if (root.ValueKind != JsonValueKind.Array) return all;
        foreach (var entry in root.EnumerateArray())
        {
            if (Json.Int(entry, "game_mode") != NormalGameMode) continue;
            all.Add(new MatchRecord
            {
                MatchId = Json.Long(entry, "match_id"),
                StartTime = Json.Long(entry, "start_time"),
                MatchMode = Json.Int(entry, "match_mode"),
                HeroId = Json.Int(entry, "hero_id"),
                Win = Json.Text(entry, "match_result") == Json.Text(entry, "player_team"),
                Kills = Json.Int(entry, "player_kills"),
                Deaths = Json.Int(entry, "player_deaths"),
                Assists = Json.Int(entry, "player_assists"),
            });
        }
        return all.OrderByDescending(m => m.StartTime).Take(count).ToList();
    }

    public static bool Fill(MatchRecord record, JsonElement root, long accountId, int snapshotSeconds)
    {
        var info = root.TryGetProperty("match_info", out var inner) ? inner : root;
        JsonElement me = default;
        var found = false;
        foreach (var player in Json.Items(info, "players"))
        {
            if (Json.Long(player, "account_id") != accountId) continue;
            me = player;
            found = true;
            break;
        }
        if (!found) return false;

        var team = Json.Text(me, "team");
        var slot = Json.Int(me, "player_slot");
        record.Win = Json.Text(info, "winning_team") == team;
        record.Lane = Json.Int(me, "assigned_lane");
        record.HeroId = Json.Int(me, "hero_id");
        record.Kills = Json.Int(me, "kills");
        record.Deaths = Json.Int(me, "deaths");
        record.Assists = Json.Int(me, "assists");

        var statIds = new Dictionary<string, long>();
        foreach (var stat in Json.Items(info, "custom_user_stats")) statIds[Json.Text(stat, "name")] = Json.Long(stat, "id");

        JsonElement? last = null;
        foreach (var snapshot in Json.Items(me, "stats")) last = snapshot;
        if (last is { } final)
        {
            record.HeroShots = Custom(final, statIds, ShotsStat);
            record.HeroHits = Custom(final, statIds, HitsStat);
            record.HeroHeadshots = Custom(final, statIds, HeadshotsStat);
        }

        if (SnapshotAt(me, snapshotSeconds) is { } early)
        {
            record.EarlyShots = Custom(early, statIds, ShotsStat);
            record.EarlyHits = Custom(early, statIds, HitsStat);
            var rivals = new List<LaneSide>();
            foreach (var player in Json.Items(info, "players"))
            {
                if (Json.Text(player, "team") == team || Json.Int(player, "assigned_lane") != record.Lane) continue;
                if (SnapshotAt(player, snapshotSeconds) is { } theirs) rivals.Add(Side(theirs));
            }

            if (rivals.Count > 0)
            {
                record.Me = Side(early);
                record.Rivals = new LaneSide
                {
                    Souls = rivals.Average(r => r.Souls),
                    Damage = rivals.Average(r => r.Damage),
                    Creeps = rivals.Average(r => r.Creeps),
                    Denies = rivals.Average(r => r.Denies),
                    Deaths = rivals.Average(r => r.Deaths),
                    DamageTaken = rivals.Average(r => r.DamageTaken),
                };
            }
        }

        record.Lethal = Lethal(info, slot, snapshotSeconds);
        record.Bought = Buys(me).ToList();
        record.Enemies.Clear();
        record.Allies.Clear();
        foreach (var player in Json.Items(info, "players"))
        {
            if (Json.Int(player, "player_slot") == slot) continue;
            if (Json.Text(player, "team") != team) record.Enemies.Add(Json.Int(player, "hero_id"));
            else record.Allies.Add(new AllyRecord { HeroId = Json.Int(player, "hero_id"), Bought = Buys(player).GroupBy(b => b.ItemId).ToDictionary(g => g.Key, g => g.Min(b => b.Time)) });
        }
        record.Details = true;
        return true;
    }

    static IEnumerable<BoughtItem> Buys(JsonElement player)
    {
        return Json.Items(player, "items").Select(i => new BoughtItem { ItemId = Json.Long(i, "item_id"), Time = Json.Int(i, "game_time_s"), Sold = Json.Int(i, "sold_time_s") });
    }

    static List<LethalSource> Lethal(JsonElement info, int slot, int snapshotSeconds)
    {
        var result = new Dictionary<(int Hero, string Source), LethalSource>();
        if (!info.TryGetProperty("damage_matrix", out var matrix) || matrix.ValueKind != JsonValueKind.Object) return [];
        if (!matrix.TryGetProperty("source_details", out var details) || details.ValueKind != JsonValueKind.Object) return [];

        var types = Json.Items(details, "stat_type").Select(IsLethal).ToArray();
        var names = Json.Items(details, "source_name").Select(n => n.GetString() ?? "").ToArray();
        var times = Json.Items(matrix, "sample_time_s").Select(Json.Number).ToArray();
        var earlyIndex = Array.FindLastIndex(times, t => t <= snapshotSeconds);

        var heroes = new Dictionary<int, int>();
        foreach (var player in Json.Items(info, "players")) heroes[Json.Int(player, "player_slot")] = Json.Int(player, "hero_id");

        foreach (var dealer in Json.Items(matrix, "damage_dealers"))
        {
            heroes.TryGetValue(Json.Int(dealer, "dealer_player_slot"), out var hero);
            foreach (var source in Json.Items(dealer, "damage_sources"))
            {
                var index = Json.Int(source, "source_details_index");
                if (index < 0 || index >= types.Length || index >= names.Length || !types[index]) continue;
                foreach (var target in Json.Items(source, "damage_to_players"))
                {
                    if (Json.Int(target, "target_player_slot") != slot) continue;
                    var series = Json.Items(target, "damage").Select(Json.Number).ToArray();
                    if (series.Length == 0) continue;
                    var total = (int)series[^1];
                    var shifted = earlyIndex - (times.Length - series.Length);
                    var early = earlyIndex >= 0 && shifted >= 0 ? (int)series[Math.Min(shifted, series.Length - 1)] : 0;
                    if (total <= 0) continue;

                    var key = (hero, names[index]);
                    if (!result.TryGetValue(key, out var entry)) result[key] = entry = new LethalSource { HeroId = hero, Source = names[index] };
                    entry.Total += total;
                    entry.Early += early;
                }
            }
        }
        return result.Values.OrderByDescending(e => e.Total).ToList();
    }

    static bool IsLethal(JsonElement type)
    {
        return type.ValueKind == JsonValueKind.String ? (type.GetString() ?? "").Contains("Lethal", StringComparison.OrdinalIgnoreCase) : Json.Number(type) == LethalType;
    }

    static JsonElement? SnapshotAt(JsonElement player, int seconds)
    {
        foreach (var snapshot in Json.Items(player, "stats"))
            if (Json.Int(snapshot, "time_stamp_s") == seconds) return snapshot;
        return null;
    }

    static LaneSide Side(JsonElement snapshot)
    {
        return new LaneSide
        {
            Souls = Json.Int(snapshot, "net_worth"),
            Damage = Json.Int(snapshot, "player_damage"),
            Creeps = Json.Int(snapshot, "creep_kills"),
            Denies = Json.Int(snapshot, "denies"),
            Deaths = Json.Int(snapshot, "deaths"),
            DamageTaken = Json.Int(snapshot, "player_damage_taken"),
        };
    }

    static int Custom(JsonElement snapshot, Dictionary<string, long> ids, string name)
    {
        if (!ids.TryGetValue(name, out var id)) return 0;
        foreach (var stat in Json.Items(snapshot, "custom_user_stats"))
            if (Json.Long(stat, "id") == id) return Json.Int(stat, "value");
        return 0;
    }
}
