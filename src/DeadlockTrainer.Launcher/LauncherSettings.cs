using System.Text.Json;
using Microsoft.Win32;

namespace DeadlockTrainer.Launcher;

public sealed class LauncherSettings
{
    public string DeadlockDir { get; set; } = @"C:\Program Files (x86)\Steam\steamapps\common\Deadlock";
    public string SteamExe { get; set; } = "";
    public string DataDir { get; set; } = @"C:\Projects\DeadlockTrainer\data";
    public int SteamAppId { get; set; } = 1422450;
    public int Port { get; set; } = 27067;
    public string Map { get; set; } = "dl_midtown";
    public bool StopServerOnGameExit { get; set; } = true;
    public int ServerTimeoutSeconds { get; set; } = 180;
    public int GameTimeoutSeconds { get; set; } = 180;
    public string LogDir { get; set; } = @"C:\Projects\DeadlockTrainer\logs";
    public string ConsoleKey { get; set; } = "F7";
    public bool PatchGameInfo { get; set; } = true;
    public int ServerWarmupSeconds { get; set; } = 15;
    public int ConsoleJoinTimeoutSeconds { get; set; } = 30;

    public string ServerDir => Path.Combine(DeadlockDir, "game", "bin", "win64");

    public string ServerExe => Path.Combine(ServerDir, "deadworks.exe");

    public string ConnectCommand => $"connect 127.0.0.1:{Port}";

    public static LauncherSettings Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "launcher.json");
        var settings = new LauncherSettings();
        if (File.Exists(path))
        {
            try
            {
                settings = JsonSerializer.Deserialize<LauncherSettings>(File.ReadAllText(path), new JsonSerializerOptions { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true }) ?? settings;
            }
            catch (Exception e) when (e is IOException or JsonException)
            {
            }
        }

        if (settings.SteamExe.Length == 0) settings.SteamExe = FindSteam();
        return settings;
    }

    static string FindSteam()
    {
        var fromRegistry = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamExe", null) as string;
        if (!string.IsNullOrEmpty(fromRegistry) && File.Exists(fromRegistry)) return Path.GetFullPath(fromRegistry);
        return @"C:\Program Files (x86)\Steam\steam.exe";
    }
}
