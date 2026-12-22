using System.Text.Json;

namespace DeadlockTrainer.Drills;

public sealed record AimResult(
    string Reason,
    float Seconds,
    int Shots,
    int HitShots,
    int Headshots,
    int PelletHits,
    float Damage,
    float Accuracy,
    float HeadRate,
    float ZonePercent,
    int OutsideShots,
    string Hero,
    string Move,
    string Location,
    int Player)
{
    public bool Complete => Reason == "time";

    public bool Beats(AimResult? other)
    {
        if (other == null) return true;
        if (Accuracy != other.Accuracy) return Accuracy > other.Accuracy;
        return HeadRate > other.HeadRate;
    }
}

public static class ResultStore
{
    const string FileName = "results.jsonl";
    const string DrillName = "aim";
    const string DefaultLocation = "mid";

    public static void Append(string dataDir, AimResult result)
    {
        Directory.CreateDirectory(dataDir);
        var line = JsonSerializer.Serialize(new
        {
            time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            drill = DrillName,
            reason = result.Reason,
            seconds = MathF.Round(result.Seconds, 1),
            shots = result.Shots,
            hitShots = result.HitShots,
            headshots = result.Headshots,
            pelletHits = result.PelletHits,
            damage = MathF.Round(result.Damage),
            accuracy = MathF.Round(result.Accuracy, 1),
            headRate = MathF.Round(result.HeadRate, 1),
            hero = result.Hero,
            move = result.Move,
            location = result.Location,
            player = result.Player,
            zonePercent = MathF.Round(result.ZonePercent),
            outsideShots = result.OutsideShots,
        });
        File.AppendAllText(Path.Combine(dataDir, FileName), line + Environment.NewLine);
    }

    public static AimResult? Best(string dataDir, string location, string hero, string move)
    {
        var path = Path.Combine(dataDir, FileName);
        if (!File.Exists(path)) return null;

        AimResult? best = null;
        foreach (var line in File.ReadLines(path))
        {
            var row = Parse(line);
            if (row == null || !row.Complete || row.Shots <= 0) continue;
            if (row.Location != location || row.Hero != hero || row.Move != move) continue;
            if (row.Beats(best)) best = row;
        }
        return best;
    }

    static AimResult? Parse(string line)
    {
        if (line.Length == 0) return null;
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (Text(root, "drill", "") != DrillName) return null;
            return new AimResult(
                Text(root, "reason", ""),
                Number(root, "seconds", 0f),
                (int)Number(root, "shots", 0f),
                (int)Number(root, "hitShots", 0f),
                (int)Number(root, "headshots", 0f),
                (int)Number(root, "pelletHits", 0f),
                Number(root, "damage", 0f),
                Number(root, "accuracy", 0f),
                Number(root, "headRate", 0f),
                Number(root, "zonePercent", -1f),
                (int)Number(root, "outsideShots", 0f),
                Text(root, "hero", ""),
                Text(root, "move", ""),
                Text(root, "location", DefaultLocation),
                (int)Number(root, "player", 0f));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    static string Text(JsonElement root, string name, string fallback)
    {
        return root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? fallback : fallback;
    }

    static float Number(JsonElement root, string name, float fallback)
    {
        return root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetSingle() : fallback;
    }
}
