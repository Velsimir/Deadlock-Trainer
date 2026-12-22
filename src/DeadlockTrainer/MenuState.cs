using System.Text.Json;
using DeadlockTrainer.Drills;

namespace DeadlockTrainer;

public sealed class MenuState
{
    const string FileName = "menu.json";

    public string Language { get; set; } = "";
    public string Names { get; set; } = "";
    public string MenuKey { get; set; } = "";
    public string Kind { get; set; } = "aim";
    public int Side { get; set; } = 2;
    public string PlayerHero { get; set; } = "";
    public string Location { get; set; } = "";
    public string Hero { get; set; } = "";
    public string Move { get; set; } = "";
    public Dictionary<string, string> Drills { get; set; } = new();

    public static MenuState Load(string dataDir)
    {
        try
        {
            var path = Path.Combine(dataDir, FileName);
            return File.Exists(path) ? JsonSerializer.Deserialize<MenuState>(File.ReadAllText(path)) ?? new MenuState() : new MenuState();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new MenuState();
        }
    }

    public void Save(string dataDir)
    {
        Directory.CreateDirectory(dataDir);
        File.WriteAllText(Path.Combine(dataDir, FileName), JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    public void Restore(DrillSetup setup)
    {
        if (!Drills.TryGetValue(setup.Kind.Key, out var keys)) return;
        var values = keys.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < values.Length && i < setup.Kind.Options.Length; i++) setup.Set(setup.Kind.Options[i].Key, values[i]);
    }
}
