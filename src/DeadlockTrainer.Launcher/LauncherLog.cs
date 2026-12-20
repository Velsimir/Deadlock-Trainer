namespace DeadlockTrainer.Launcher;

public static class LauncherLog
{
    const string FileName = "launcher.log";

    public static void Line(LauncherSettings settings, string text)
    {
        try
        {
            Directory.CreateDirectory(settings.LogDir);
            File.AppendAllText(Path.Combine(settings.LogDir, FileName), $"{DateTime.Now:HH:mm:ss.fff} {text}{Environment.NewLine}");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
