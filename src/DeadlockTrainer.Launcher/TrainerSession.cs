using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Text.Json;

namespace DeadlockTrainer.Launcher;

public enum SessionEvent
{
    None,
    GameClosedServerStopped,
    GameClosed,
    ServerLost,
}

public enum LaunchResult
{
    GameStarted,
    JoinedThroughConsole,
    AlreadyOnServer,
    ConsoleFailed,
    GameWithoutPanels,
}

public sealed class TrainerSession
{
    const string ServerProcessName = "deadworks";
    const string GameProcessName = "deadlock";
    const int StateFreshSeconds = 5;

    readonly LauncherSettings _settings;
    bool _gameSeen;
    bool _serverSeen;
    DateTime _serverStartedUtc = DateTime.MinValue;

    public TrainerSession(LauncherSettings settings)
    {
        _settings = settings;
    }

    public event Action? GameInfoPatched;

    public string Location { get; set; } = "";

    public string Target { get; set; } = "";

    public string Move { get; set; } = "";

    public string[] Options { get; set; } = Array.Empty<string>();

    public bool ServerRunning => OurServers().Count > 0;

    public bool GameRunning => Process.GetProcessesByName(GameProcessName).Length > 0;

    public bool ServerListening => IPGlobalProperties.GetIPGlobalProperties().GetActiveUdpListeners().Any(e => e.Port == _settings.Port);

    public bool PlayerOnServer
    {
        get
        {
            var path = Path.Combine(_settings.DataDir, "state.json");
            try
            {
                if (!File.Exists(path) || DateTime.UtcNow - File.GetLastWriteTimeUtc(path) > TimeSpan.FromSeconds(StateFreshSeconds)) return false;
                using var document = JsonDocument.Parse(File.ReadAllText(path));
                return document.RootElement.TryGetProperty("humans", out var humans) && humans.GetInt32() > 0;
            }
            catch (Exception e) when (e is IOException or JsonException or InvalidOperationException)
            {
                return false;
            }
        }
    }

    public async Task<LaunchResult> StartAsync(TrainingMode mode, bool allowGameWithoutPanels, Action<string> report, CancellationToken cancel)
    {
        if (!File.Exists(_settings.ServerExe)) throw new InvalidOperationException("Не найден сервер Deadworks: " + _settings.ServerExe);

        EnsureGameFiles(report);
        if (!allowGameWithoutPanels && GameStartedBeforePatch()) return LaunchResult.GameWithoutPanels;

        WriteRequest(mode);
        await StartServerAsync(report, cancel);

        if (!GameRunning)
        {
            await StartGameAsync(report, cancel);
            return LaunchResult.GameStarted;
        }

        _gameSeen = true;
        if (PlayerOnServer)
        {
            await FocusGameAsync(cancel);
            return LaunchResult.AlreadyOnServer;
        }

        var warmupLeft = _serverStartedUtc.AddSeconds(_settings.ServerWarmupSeconds) - DateTime.UtcNow;
        while (warmupLeft > TimeSpan.Zero)
        {
            report($"Сервер загружает карту… ({(int)warmupLeft.TotalSeconds + 1} с)");
            await Task.Delay(1000, cancel);
            warmupLeft = _serverStartedUtc.AddSeconds(_settings.ServerWarmupSeconds) - DateTime.UtcNow;
        }

        report("Открываю консоль игры и ввожу команду входа. Пару секунд не трогай клавиатуру и мышь…");
        var game = Process.GetProcessesByName(GameProcessName).FirstOrDefault();
        var key = Enum.TryParse<Keys>(_settings.ConsoleKey, ignoreCase: true, out var parsed) ? parsed : Keys.F7;
        var sent = game != null && await GameConsole.RunCommandAsync(game, _settings.ConnectCommand, key, cancel);
        if (!sent) return LaunchResult.ConsoleFailed;

        var deadline = DateTime.UtcNow.AddSeconds(_settings.ConsoleJoinTimeoutSeconds);
        while (DateTime.UtcNow < deadline)
        {
            if (PlayerOnServer) return LaunchResult.JoinedThroughConsole;
            report($"Команда введена, жду входа на сервер… ({(int)(deadline - DateTime.UtcNow).TotalSeconds} с)");
            await Task.Delay(1000, cancel);
        }

        return LaunchResult.ConsoleFailed;
    }

    public async Task RestartGameAsync(TrainingMode mode, Action<string> report, CancellationToken cancel)
    {
        EnsureGameFiles(report);
        WriteRequest(mode);
        report("Закрываю Deadlock…");
        _gameSeen = false;
        foreach (var process in Process.GetProcessesByName(GameProcessName))
        {
            try
            {
                process.CloseMainWindow();
            }
            catch (InvalidOperationException)
            {
            }
        }

        var polite = DateTime.UtcNow.AddSeconds(10);
        while (GameRunning && DateTime.UtcNow < polite) await Task.Delay(500, cancel);

        foreach (var process in Process.GetProcessesByName(GameProcessName))
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
            }
        }

        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (GameRunning && DateTime.UtcNow < deadline) await Task.Delay(500, cancel);
        await Task.Delay(5000, cancel);

        await StartServerAsync(report, cancel);
        await StartGameAsync(report, cancel);
    }

    public SessionEvent Tick()
    {
        if (_serverSeen && !ServerRunning)
        {
            _serverSeen = false;
            _gameSeen = false;
            return SessionEvent.ServerLost;
        }

        if (!_gameSeen || GameRunning) return SessionEvent.None;

        _gameSeen = false;
        if (!_settings.StopServerOnGameExit) return SessionEvent.GameClosed;

        StopServer();
        return SessionEvent.GameClosedServerStopped;
    }

    public void StopServer()
    {
        _serverSeen = false;
        foreach (var process in OurServers())
        {
            try
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(5000);
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
            }
        }

        foreach (var name in new[] { "launch.json", "state.json" })
        {
            try
            {
                var path = Path.Combine(_settings.DataDir, name);
                if (File.Exists(path)) File.Delete(path);
            }
            catch (IOException)
            {
            }
        }
    }

    void EnsureGameFiles(Action<string> report)
    {
        if (!_settings.PatchGameInfo) return;
        if (!GameInfoPatcher.EnsurePatched(_settings.DeadlockDir)) return;
        GameInfoPatched?.Invoke();
        report("В gameinfo.gi добавлен блок Deadworks для панелей.");
    }

    bool GameStartedBeforePatch()
    {
        if (!_settings.PatchGameInfo) return false;
        var written = File.GetLastWriteTime(GameInfoPatcher.FilePath(_settings.DeadlockDir));
        foreach (var process in Process.GetProcessesByName(GameProcessName))
        {
            try
            {
                if (process.StartTime < written) return true;
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
            }
        }
        return false;
    }

    async Task StartServerAsync(Action<string> report, CancellationToken cancel)
    {
        if (!ServerRunning)
        {
            report("Запускаю сервер…");
            _serverStartedUtc = DateTime.UtcNow;
            Process.Start(new ProcessStartInfo(_settings.ServerExe)
            {
                WorkingDirectory = _settings.ServerDir,
                Arguments = $"-dedicated -console -dev -insecure -allow_no_lobby_connect +tv_citadel_auto_record 0 +spec_replay_enable 0 +tv_enable 0 +citadel_upload_replay_enabled 0 +hostport {_settings.Port} +map {_settings.Map}",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Minimized,
            });
        }

        var deadline = DateTime.UtcNow.AddSeconds(_settings.ServerTimeoutSeconds);
        while (!ServerListening)
        {
            if (!ServerRunning) throw new InvalidOperationException("Сервер закрылся во время запуска. После патча игры нужен новый Deadworks — проверь ссылку обновления внизу окна.");
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Сервер не поднялся за отведённое время.");
            report($"Сервер загружает карту… (ещё до {(int)(deadline - DateTime.UtcNow).TotalSeconds} с)");
            await Task.Delay(1000, cancel);
        }
        _serverSeen = true;
    }

    async Task StartGameAsync(Action<string> report, CancellationToken cancel)
    {
        if (!File.Exists(_settings.SteamExe)) throw new InvalidOperationException("Не найден Steam: " + _settings.SteamExe);

        report("Запускаю Deadlock…");
        Process.Start(new ProcessStartInfo(_settings.SteamExe)
        {
            Arguments = $"-applaunch {_settings.SteamAppId} +connect 127.0.0.1:{_settings.Port}",
            UseShellExecute = false,
        });

        var deadline = DateTime.UtcNow.AddSeconds(_settings.GameTimeoutSeconds);
        while (!GameRunning)
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("Deadlock не запустился. Проверь, что Steam открыт.");
            report("Жду запуска Deadlock…");
            await Task.Delay(1000, cancel);
        }
        _gameSeen = true;
    }

    static async Task FocusGameAsync(CancellationToken cancel)
    {
        var game = Process.GetProcessesByName(GameProcessName).FirstOrDefault();
        if (game != null) await GameConsole.FocusAsync(game, cancel);
    }

    List<Process> OurServers()
    {
        var result = new List<Process>();
        foreach (var process in Process.GetProcessesByName(ServerProcessName))
        {
            try
            {
                var file = process.MainModule?.FileName;
                if (file != null && string.Equals(Path.GetFullPath(file), Path.GetFullPath(_settings.ServerExe), StringComparison.OrdinalIgnoreCase)) result.Add(process);
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
            }
        }
        return result;
    }

    void WriteRequest(TrainingMode mode)
    {
        Directory.CreateDirectory(_settings.DataDir);
        var json = JsonSerializer.Serialize(new { mode = mode.Key, location = Location, target = Target, move = Move, options = Options, time = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") });
        File.WriteAllText(Path.Combine(_settings.DataDir, "launch.json"), json);
    }
}
