using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace DeadlockTrainer.Launcher;

public static class SteamLocator
{
    const string DefaultSteamExe = @"C:\Program Files (x86)\Steam\steam.exe";
    static readonly Regex LibraryPath = new("\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static string FindSteamExe()
    {
        var fromRegistry = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamExe", null) as string;
        if (!string.IsNullOrEmpty(fromRegistry) && File.Exists(fromRegistry)) return Path.GetFullPath(fromRegistry);
        return DefaultSteamExe;
    }

    public static string? FindDeadlock(string steamExe)
    {
        var steamDir = Path.GetDirectoryName(steamExe);
        if (string.IsNullOrEmpty(steamDir)) return null;

        var libraries = new List<string> { steamDir };
        var index = Path.Combine(steamDir, "steamapps", "libraryfolders.vdf");
        try
        {
            if (File.Exists(index))
                foreach (Match match in LibraryPath.Matches(File.ReadAllText(index)))
                    libraries.Add(match.Groups[1].Value.Replace(@"\\", @"\"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }

        foreach (var library in libraries)
        {
            var candidate = Path.Combine(library, "steamapps", "common", "Deadlock");
            if (IsDeadlockDir(candidate)) return Path.GetFullPath(candidate);
        }
        return null;
    }

    public static bool IsDeadlockDir(string folder)
    {
        return folder.Length > 0 && File.Exists(Path.Combine(folder, "game", "citadel", "gameinfo.gi"));
    }
}
