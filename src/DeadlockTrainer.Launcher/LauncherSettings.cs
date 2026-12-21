using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace DeadlockTrainer.Launcher;

public sealed class LauncherSettings
{
    const string FileName = "launcher.json";
    const string PluginConfigName = "TrainerPlugin";

    static readonly JsonSerializerOptions ReadOptions = new() { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    static readonly JsonDocumentOptions DocumentOptions = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    public string DeadlockDir { get; set; } = "";
    public string SteamExe { get; set; } = "";
    public string DataDir { get; set; } = "";
    public int SteamAppId { get; set; } = 1422450;
    public int Port { get; set; } = 27067;
    public string Map { get; set; } = "dl_midtown";
    public bool StopServerOnGameExit { get; set; } = true;
    public int ServerTimeoutSeconds { get; set; } = 180;
    public int GameTimeoutSeconds { get; set; } = 180;
    public string LogDir { get; set; } = "";
    public string ConsoleKey { get; set; } = "F7";
    public bool PatchGameInfo { get; set; } = true;
    public int ServerWarmupSeconds { get; set; } = 15;
    public int ConsoleJoinTimeoutSeconds { get; set; } = 30;
    public bool CheckUpdates { get; set; } = true;
    public string UpdateRepo { get; set; } = "";
    public string DeadworksRepo { get; set; } = "Deadworks-net/deadworks";
    public string ReleaseApi { get; set; } = "https://api.github.com";
    public long SteamAccountId { get; set; }
    public bool AutoRefreshStats { get; set; } = true;
    public string AimLocation { get; set; } = "mid";
    public string AimTarget { get; set; } = "haze";
    public string AimMove { get; set; } = "medium";
    public Dictionary<string, string> DrillOptions { get; set; } = new();

    bool _dataFixed;
    bool _logFixed;

    public string ServerDir => Path.Combine(DeadlockDir, "game", "bin", "win64");

    public string ServerExe => Path.Combine(ServerDir, "deadworks.exe");

    public string PluginConfigDir => Path.Combine(ServerDir, "configs", PluginConfigName);

    public string ConnectCommand => $"connect 127.0.0.1:{Port}";

    public bool DeadlockFound => SteamLocator.IsDeadlockDir(DeadlockDir);

    static string FilePath => Path.Combine(AppContext.BaseDirectory, FileName);

    public static LauncherSettings Load()
    {
        var settings = new LauncherSettings();
        if (File.Exists(FilePath))
        {
            try
            {
                settings = JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(FilePath), ReadOptions) ?? settings;
            }
            catch (Exception e) when (e is IOException or JsonException)
            {
            }
        }

        settings._dataFixed = settings.DataDir.Length > 0;
        settings._logFixed = settings.LogDir.Length > 0;
        if (settings.SteamExe.Length == 0) settings.SteamExe = SteamLocator.FindSteamExe();
        if (settings.DeadlockDir.Length == 0) settings.DeadlockDir = SteamLocator.FindDeadlock(settings.SteamExe) ?? "";
        if (settings.UpdateRepo.Length == 0) settings.UpdateRepo = BuiltInUpdateRepo();
        settings.ResolveFolders();
        return settings;
    }

    public void SetDeadlockDir(string folder)
    {
        DeadlockDir = folder;
        SaveValue(nameof(DeadlockDir), folder);
        ResolveFolders();
    }

    public void Save(string name, string value)
    {
        SaveValue(name, value);
    }

    public string Option(TrainingMode mode, ModeOption option)
    {
        var saved = DrillOptions.TryGetValue(mode.Key + "." + option.Key, out var value) ? value : "";
        return option.Choices.Any(c => c.Value == saved) ? saved : option.Choices[0].Value;
    }

    public void SaveOption(TrainingMode mode, ModeOption option, string value)
    {
        DrillOptions[mode.Key + "." + option.Key] = value;
        var node = new JsonObject();
        foreach (var (key, text) in DrillOptions) node[key] = text;
        SaveValue(nameof(DrillOptions), node);
    }

    public void Save(string name, bool value)
    {
        SaveValue(name, value);
    }

    public void Save(string name, long value)
    {
        SaveValue(name, value);
    }

    void ResolveFolders()
    {
        var (pluginData, pluginLogs) = DeadlockFound ? ReadPluginFolders() : (null, null);
        if (!_dataFixed) DataDir = pluginData ?? Path.Combine(AppContext.BaseDirectory, "data");
        if (!_logFixed) LogDir = pluginLogs ?? Path.Combine(AppContext.BaseDirectory, "logs");
    }

    (string? Data, string? Logs) ReadPluginFolders()
    {
        var path = Path.Combine(PluginConfigDir, PluginConfigName + ".jsonc");
        try
        {
            if (!File.Exists(path)) return (null, null);
            using var document = JsonDocument.Parse(File.ReadAllText(path), DocumentOptions);
            return (Text(document.RootElement, nameof(DataDir)), Text(document.RootElement, nameof(LogDir)));
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return (null, null);
        }
    }

    static string? Text(JsonElement root, string name)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.String) return null;
        var text = value.GetString();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    static void SaveValue(string name, JsonNode value)
    {
        JsonObject root;
        try
        {
            root = File.Exists(FilePath) ? JsonNode.Parse(File.ReadAllText(FilePath), null, DocumentOptions) as JsonObject ?? new JsonObject() : new JsonObject();
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            root = new JsonObject();
        }

        root[name] = value;
        File.WriteAllText(FilePath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    static string BuiltInUpdateRepo()
    {
        foreach (var attribute in typeof(LauncherSettings).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
            if (attribute.Key == nameof(UpdateRepo)) return attribute.Value ?? "";
        return "";
    }
}
