using System.Text.Json;

namespace DeadlockTrainer;

public static class TrainerPaths
{
    const string PointerFolder = "configs";
    const string PointerPlugin = "TrainerPlugin";
    const string PointerName = "paths.json";
    const string FallbackFolder = "trainer";

    public static void Apply(TrainerConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.DataDir) || string.IsNullOrWhiteSpace(config.LogDir))
        {
            var serverDir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
            var (data, logs) = ReadPointer(Path.Combine(serverDir, PointerFolder, PointerPlugin, PointerName));
            if (string.IsNullOrWhiteSpace(config.DataDir)) config.DataDir = data ?? Path.Combine(serverDir, FallbackFolder, "data");
            if (string.IsNullOrWhiteSpace(config.LogDir)) config.LogDir = logs ?? Path.Combine(serverDir, FallbackFolder, "logs");
        }

        try
        {
            Directory.CreateDirectory(config.DataDir);
            Directory.CreateDirectory(config.LogDir);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"[Trainer] cannot create folders: {e.Message}");
        }
    }

    static (string? Data, string? Logs) ReadPointer(string path)
    {
        try
        {
            if (!File.Exists(path)) return (null, null);
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return (Text(document.RootElement, "DataDir"), Text(document.RootElement, "LogDir"));
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return (null, null);
        }
    }

    static string? Text(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String) return null;
        var text = value.GetString();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
