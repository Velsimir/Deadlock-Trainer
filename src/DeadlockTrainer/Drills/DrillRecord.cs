using System.Text.Json;

namespace DeadlockTrainer.Drills;

public sealed record DrillRecord(string Drill, string Setup, string SetupText, string Reason, float Seconds, float Score, int Player, IReadOnlyList<(string Label, string Value)> Rows)
{
    public bool Complete => Reason == "time";
}

public static class DrillStore
{
    const string FileName = "results.jsonl";

    public static void Append(string dataDir, DrillRecord record)
    {
        Directory.CreateDirectory(dataDir);
        var line = JsonSerializer.Serialize(new
        {
            time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            drill = record.Drill,
            reason = record.Reason,
            seconds = MathF.Round(record.Seconds, 1),
            setup = record.Setup,
            setupText = record.SetupText,
            score = MathF.Round(record.Score, 1),
            player = record.Player,
            rows = record.Rows.Select(r => new[] { r.Label, r.Value }).ToArray(),
        });
        File.AppendAllText(Path.Combine(dataDir, FileName), line + Environment.NewLine);
    }

    public static DrillRecord? Best(string dataDir, string drill, string setup)
    {
        var path = Path.Combine(dataDir, FileName);
        if (!File.Exists(path)) return null;

        DrillRecord? best = null;
        foreach (var line in File.ReadLines(path))
        {
            var row = Parse(line);
            if (row == null || !row.Complete || row.Drill != drill || row.Setup != setup) continue;
            if (best == null || row.Score > best.Score) best = row;
        }
        return best;
    }

    static DrillRecord? Parse(string line)
    {
        if (line.Length == 0) return null;
        try
        {
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (!root.TryGetProperty("rows", out var rows) || rows.ValueKind != JsonValueKind.Array) return null;

            var list = new List<(string, string)>();
            foreach (var row in rows.EnumerateArray())
            {
                if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() < 2) continue;
                list.Add((row[0].GetString() ?? "", row[1].GetString() ?? ""));
            }

            return new DrillRecord(
                Text(root, "drill"),
                Text(root, "setup"),
                Text(root, "setupText"),
                Text(root, "reason"),
                Number(root, "seconds"),
                Number(root, "score"),
                (int)Number(root, "player"),
                list);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    static string Text(JsonElement root, string name)
    {
        return root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : "";
    }

    static float Number(JsonElement root, string name)
    {
        return root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetSingle() : 0f;
    }
}
