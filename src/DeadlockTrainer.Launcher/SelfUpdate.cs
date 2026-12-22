using System.Diagnostics;
using System.IO.Compression;

namespace DeadlockTrainer.Launcher;

public static class SelfUpdate
{
    public const string AssetPrefix = "DeadlockTrainer-";
    public const string UpdatedArgument = "--updated";

    const string StagingName = ".update";
    const string OldSuffix = ".old";
    const string SettingsName = "launcher.json";
    const string PluginFolder = "plugin";

    public static Version Current => GitHubReleases.Normalize(typeof(SelfUpdate).Assembly.GetName().Version ?? new Version(0, 0, 0));

    public static string CurrentText => "v" + Current.ToString(3);

    static string Root => AppContext.BaseDirectory;

    static string ExeName => Path.GetFileName(Environment.ProcessPath ?? "DeadlockTrainerLauncher.exe");

    public static async Task<ReleaseInfo?> CheckAsync(LauncherSettings settings, CancellationToken cancel)
    {
        var release = await GitHubReleases.LatestAsync(settings.ReleaseApi, settings.UpdateRepo, cancel);
        if (release == null || release.Zip(AssetPrefix) == null) return null;

        var version = GitHubReleases.ParseTag(release.Tag);
        return version != null && version > Current ? release : null;
    }

    public static async Task ApplyAsync(ReleaseInfo release, Action<string> report, CancellationToken cancel)
    {
        var asset = release.Zip(AssetPrefix) ?? throw new InvalidOperationException(L.T($"В релизе {release.Tag} нет архива лаунчера.", $"Release {release.Tag} has no launcher archive."));
        var archive = Path.Combine(Path.GetTempPath(), $"deadlocktrainer-{Guid.NewGuid():N}.zip");
        var staging = Path.Combine(Root, StagingName);
        try
        {
            report(L.T($"Скачиваю обновление {release.Tag}…", $"Downloading update {release.Tag}…"));
            await GitHubReleases.DownloadAsync(asset, archive, cancel);
            report(L.T($"Устанавливаю обновление {release.Tag}…", $"Installing update {release.Tag}…"));
            await Task.Run(() => Replace(archive, staging), cancel);
        }
        finally
        {
            try
            {
                if (File.Exists(archive)) File.Delete(archive);
                if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    public static void Restart()
    {
        Process.Start(new ProcessStartInfo(Path.Combine(Root, ExeName)) { Arguments = UpdatedArgument, UseShellExecute = false, WorkingDirectory = Root });
    }

    public static void CleanupOld()
    {
        foreach (var folder in new[] { Root, Path.Combine(Root, PluginFolder) })
        {
            if (!Directory.Exists(folder)) continue;
            foreach (var file in Directory.GetFiles(folder, "*" + OldSuffix))
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                }
            }
        }
    }

    static void Replace(string archive, string staging)
    {
        if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        ZipFile.ExtractToDirectory(archive, staging);

        var source = staging;
        if (!File.Exists(Path.Combine(source, ExeName)))
        {
            var folders = Directory.GetDirectories(staging);
            if (folders.Length == 1 && Directory.GetFiles(staging).Length == 0) source = folders[0];
        }
        if (!File.Exists(Path.Combine(source, ExeName))) throw new InvalidOperationException(L.T("В архиве обновления нет лаунчера — обновление отменено.", "The update archive has no launcher — update cancelled."));

        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            if (relative.Equals(SettingsName, StringComparison.OrdinalIgnoreCase)) continue;

            var target = Path.Combine(Root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (File.Exists(target))
            {
                var old = target + OldSuffix;
                if (File.Exists(old)) File.Delete(old);
                File.Move(target, old);
            }
            File.Move(file, target);
        }
    }
}
