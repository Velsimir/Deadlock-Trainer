using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace DeadlockTrainer.Launcher;

public sealed class InstallState
{
    public string DeadworksTag { get; set; } = "";
    public List<string> DeadworksFiles { get; set; } = new();
    public bool PluginCopied { get; set; }
    public bool GameInfoPatched { get; set; }
    public int ClientVersion { get; set; }
    public string ClientSha256 { get; set; } = "";
}

public sealed class GameInstall
{
    public const string DeadworksAssetPrefix = "deadworks-";

    const string StateName = "install.json";
    const string ServerEntry = "game/bin/win64/deadworks.exe";
    const string ConfigEntries = "game/bin/win64/configs/";
    const string PluginName = "DeadlockTrainer.dll";
    const string PluginSymbols = "DeadlockTrainer.pdb";
    const string PointerName = "paths.json";

    readonly LauncherSettings _settings;
    InstallState _state;

    public GameInstall(LauncherSettings settings)
    {
        _settings = settings;
        _state = LoadState();
    }

    public bool DeadworksPresent => File.Exists(_settings.ServerExe);

    public string DeadworksTag => _state.DeadworksTag;

    public bool PluginPresent => File.Exists(InstalledPlugin);

    public bool HasBundledPlugin => File.Exists(BundledPlugin);

    public bool AnythingInstalled => _state.DeadworksFiles.Count > 0 || _state.PluginCopied || _state.GameInfoPatched || _state.ClientSha256.Length > 0;

    public bool ClientPresent => GameInfoPatcher.BootstrapInstalled(_settings.DeadlockDir);

    public bool Complete => DeadworksPresent && ClientPresent && PluginPresent && (!HasBundledPlugin || SameContent(BundledPlugin, InstalledPlugin));

    string StatePath => Path.Combine(_settings.DataDir, StateName);

    string BundledPlugin => Path.Combine(AppContext.BaseDirectory, "plugin", PluginName);

    string PluginDir => Path.Combine(_settings.ServerDir, "managed", "plugins");

    string InstalledPlugin => Path.Combine(PluginDir, PluginName);

    string PointerPath => Path.Combine(_settings.PluginConfigDir, PointerName);

    public async Task InstallDeadworksAsync(ReleaseInfo release, Action<string> report, CancellationToken cancel)
    {
        var asset = release.Zip(DeadworksAssetPrefix) ?? throw new InvalidOperationException(L.T($"В релизе Deadworks {release.Tag} нет архива сервера.", $"Deadworks release {release.Tag} has no server archive."));
        var archive = Path.Combine(Path.GetTempPath(), $"deadlocktrainer-{Guid.NewGuid():N}.zip");
        try
        {
            report(L.T($"Скачиваю Deadworks {release.Tag} ({asset.Size / 1024 / 1024 + 1} МБ)…", $"Downloading Deadworks {release.Tag} ({asset.Size / 1024 / 1024 + 1} MB)…"));
            await GitHubReleases.DownloadAsync(asset, archive, cancel);
            report(L.T($"Распаковываю Deadworks {release.Tag} в папку игры…", $"Unpacking Deadworks {release.Tag} into the game folder…"));
            var files = await Task.Run(() => ExtractServer(archive), cancel);
            _state.DeadworksTag = release.Tag;
            _state.DeadworksFiles = _state.DeadworksFiles.Union(files, StringComparer.OrdinalIgnoreCase).ToList();
            SaveState();
        }
        finally
        {
            TryDelete(archive);
        }
    }

    public async Task<bool> EnsureClientAsync(bool update, Action<string> report, CancellationToken cancel)
    {
        var path = GameInfoPatcher.BootstrapPath(_settings.DeadlockDir);
        var present = File.Exists(path);
        if (present && (!update || _state.ClientSha256.Length == 0)) return false;
        if (present && !ClientAddon.HashOf(path).Equals(_state.ClientSha256, StringComparison.OrdinalIgnoreCase))
        {
            ForgetClient();
            return false;
        }

        var manifest = await ClientAddon.LatestAsync(_settings.ClientApi, cancel);
        if (manifest == null)
        {
            if (present) return false;
            throw new InvalidOperationException(L.T("deadworks.net не отдал клиент Deadworks, попробуй позже.", "deadworks.net did not provide the Deadworks client, try again later."));
        }
        if (present && manifest.Version == _state.ClientVersion) return false;

        report(L.T($"Скачиваю клиент Deadworks, версия {manifest.Version}…", $"Downloading the Deadworks client, version {manifest.Version}…"));
        var content = await ClientAddon.DownloadAsync(manifest, cancel);
        ClientAddon.Write(path, content);
        _state.ClientVersion = manifest.Version;
        _state.ClientSha256 = manifest.Sha256;
        SaveState();
        report(L.T($"Клиент Deadworks установлен, версия {manifest.Version}.", $"The Deadworks client is installed, version {manifest.Version}."));
        return true;
    }

    void ForgetClient()
    {
        _state.ClientVersion = 0;
        _state.ClientSha256 = "";
        SaveState();
    }

    public void Reload()
    {
        _state = LoadState();
    }

    public async Task PrepareAsync(Func<ReleaseInfo, bool> confirmDeadworks, Action<string> report, CancellationToken cancel)
    {
        if (!_settings.DeadlockFound) throw new InvalidOperationException(L.T("Не найдена папка Deadlock. Укажи её в разделе «Настройки».", "Deadlock folder not found. Set it in Settings."));

        if (!DeadworksPresent)
        {
            report(L.T("Ищу свежий релиз Deadworks…", "Looking for the latest Deadworks release…"));
            var release = await GitHubReleases.LatestAsync(_settings.ReleaseApi, _settings.DeadworksRepo, cancel)
                          ?? throw new InvalidOperationException(L.T("Не удалось получить релиз Deadworks с GitHub. Проверь интернет и попробуй ещё раз.", "Could not get the Deadworks release from GitHub. Check the internet and try again."));
            if (!confirmDeadworks(release)) throw new OperationCanceledException();
            await InstallDeadworksAsync(release, report, cancel);
        }

        if (SyncPlugin()) report(L.T("Плагин тренажёра скопирован в папку игры.", "Trainer plugin copied into the game folder."));
        if (!PluginPresent) throw new InvalidOperationException(L.T("В папке игры нет плагина DeadlockTrainer.dll, и рядом с лаунчером нет папки plugin.", "DeadlockTrainer.dll is missing in the game folder, and there is no plugin folder next to the launcher."));
        WritePointer();
    }

    public bool SyncPlugin()
    {
        if (!HasBundledPlugin || !Directory.Exists(_settings.ServerDir)) return false;
        if (PluginPresent && SameContent(BundledPlugin, InstalledPlugin)) return false;

        Directory.CreateDirectory(PluginDir);
        File.Copy(BundledPlugin, InstalledPlugin, overwrite: true);
        TryDelete(Path.Combine(PluginDir, PluginSymbols));
        _state.PluginCopied = true;
        SaveState();
        return true;
    }

    public void WritePointer()
    {
        if (!Directory.Exists(_settings.ServerDir)) return;

        var json = JsonSerializer.Serialize(new { _settings.DataDir, _settings.LogDir }, new JsonSerializerOptions { WriteIndented = true });
        if (File.Exists(PointerPath) && File.ReadAllText(PointerPath) == json) return;

        Directory.CreateDirectory(_settings.PluginConfigDir);
        File.WriteAllText(PointerPath, json);
    }

    public void MarkGameInfoPatched()
    {
        if (_state.GameInfoPatched) return;
        _state.GameInfoPatched = true;
        SaveState();
    }

    public List<string> Uninstall()
    {
        var removed = new List<string>();
        var root = Path.GetFullPath(_settings.DeadlockDir);
        foreach (var relative in _state.DeadworksFiles)
        {
            var path = Path.GetFullPath(Path.Combine(root, relative));
            if (!Inside(root, path) || !File.Exists(path)) continue;
            File.Delete(path);
            removed.Add(relative);
        }

        var client = GameInfoPatcher.BootstrapPath(_settings.DeadlockDir);
        if (_state.ClientSha256.Length > 0 && File.Exists(client) && ClientAddon.HashOf(client).Equals(_state.ClientSha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(client);
            removed.Add(Path.GetRelativePath(root, client));
        }

        if (_state.PluginCopied)
        {
            foreach (var name in new[] { PluginName, PluginSymbols })
            {
                var path = Path.Combine(PluginDir, name);
                if (!File.Exists(path)) continue;
                File.Delete(path);
                removed.Add(Path.GetRelativePath(root, path));
            }
        }

        if (File.Exists(PointerPath))
        {
            File.Delete(PointerPath);
            removed.Add(Path.GetRelativePath(root, PointerPath));
        }

        foreach (var folder in new[] { PluginDir, Path.Combine(_settings.ServerDir, "managed", "builtin"), Path.Combine(_settings.ServerDir, "managed") })
            TryDeleteEmpty(folder);

        if (_state.GameInfoPatched && GameInfoPatcher.RemoveBlock(_settings.DeadlockDir)) removed.Add(Path.GetRelativePath(root, GameInfoPatcher.FilePath(_settings.DeadlockDir)) + " (снят блок Deadworks)");

        _state = new InstallState();
        TryDelete(StatePath);
        return removed;
    }

    List<string> ExtractServer(string archive)
    {
        var root = Path.GetFullPath(_settings.DeadlockDir);
        var written = new List<string>();
        using var zip = ZipFile.OpenRead(archive);

        var server = zip.Entries.FirstOrDefault(e => e.FullName.Replace('\\', '/').EndsWith(ServerEntry, StringComparison.OrdinalIgnoreCase))
                     ?? throw new InvalidOperationException(L.T("В архиве Deadworks нет deadworks.exe — формат релиза изменился.", "The Deadworks archive has no deadworks.exe — the release format has changed."));
        var prefix = server.FullName.Replace('\\', '/')[..^ServerEntry.Length];

        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName.Replace('\\', '/');
            if (name.EndsWith('/') || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;

            var relative = name[prefix.Length..];
            if (!relative.StartsWith("game/", StringComparison.OrdinalIgnoreCase)) continue;

            var target = Path.GetFullPath(Path.Combine(root, relative));
            if (!Inside(root, target)) throw new InvalidOperationException(L.T("В архиве Deadworks путь за пределами папки игры: ", "The Deadworks archive has a path outside the game folder: ") + name);
            if (relative.StartsWith(ConfigEntries, StringComparison.OrdinalIgnoreCase) && File.Exists(target)) continue;

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            entry.ExtractToFile(target, overwrite: true);
            written.Add(relative.Replace('/', Path.DirectorySeparatorChar));
        }

        return written;
    }

    InstallState LoadState()
    {
        try
        {
            if (File.Exists(StatePath)) return JsonSerializer.Deserialize<InstallState>(File.ReadAllText(StatePath)) ?? new InstallState();
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
        }
        return new InstallState();
    }

    void SaveState()
    {
        Directory.CreateDirectory(_settings.DataDir);
        File.WriteAllText(StatePath, JsonSerializer.Serialize(_state, new JsonSerializerOptions { WriteIndented = true }));
    }

    static bool Inside(string root, string path)
    {
        return path.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    static bool SameContent(string first, string second)
    {
        if (new FileInfo(first).Length != new FileInfo(second).Length) return false;
        return SHA256.HashData(File.ReadAllBytes(first)).AsSpan().SequenceEqual(SHA256.HashData(File.ReadAllBytes(second)));
    }

    static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    static void TryDeleteEmpty(string folder)
    {
        try
        {
            if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
