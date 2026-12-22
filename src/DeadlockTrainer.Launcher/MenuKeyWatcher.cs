using System.Diagnostics;

namespace DeadlockTrainer.Launcher;

sealed class MenuKeyWatcher : IDisposable
{
    const string RequestFile = "menu.request";
    const int Interval = 25;

    static readonly TimeSpan StateAge = TimeSpan.FromSeconds(1);
    static readonly TimeSpan TypingLimit = TimeSpan.FromSeconds(30);

    readonly LauncherSettings _settings;
    readonly TrainerSession _session;
    readonly System.Windows.Forms.Timer _timer = new() { Interval = Interval };
    readonly HashSet<Keys> _held = new();
    DateTime _checkedUtc;
    DateTime _typingUtc;
    bool _console;
    bool _ready;
    int _game;

    public MenuKeyWatcher(LauncherSettings settings, TrainerSession session)
    {
        _settings = settings;
        _session = session;
        _timer.Tick += (_, _) => Tick();
        _timer.Start();
    }

    public void Dispose()
    {
        _timer.Dispose();
    }

    void Tick()
    {
        var now = DateTime.UtcNow;
        if (now - _checkedUtc > StateAge)
        {
            _checkedUtc = now;
            var ready = _session.PlayerOnServer;
            if (!ready)
            {
                _console = false;
                _typingUtc = DateTime.MinValue;
            }
            _ready = ready;
            _game = 0;
            if (ready)
                foreach (var process in Process.GetProcessesByName(TrainerSession.GameProcessName))
                    using (process)
                        _game = process.Id;
        }

        if (!_ready || _game == 0 || Native.ForegroundProcess() != _game)
        {
            _held.Clear();
            foreach (var key in Watched())
                if (_ready && Native.KeyDown(key)) _held.Add(key);
            return;
        }

        var menu = Key(_settings.MenuKey, Keys.M);
        if (Pressed(Key(_settings.ConsoleKey, Keys.F7))) _console = !_console;
        if (Pressed(Keys.Escape))
        {
            _console = false;
            _typingUtc = DateTime.MinValue;
        }
        if (Pressed(Keys.Enter)) _typingUtc = now - _typingUtc < TypingLimit ? DateTime.MinValue : now;
        if (Pressed(menu) && !_console && now - _typingUtc >= TypingLimit) Request();
    }

    IEnumerable<Keys> Watched()
    {
        return [Key(_settings.MenuKey, Keys.M), Key(_settings.ConsoleKey, Keys.F7), Keys.Escape, Keys.Enter];
    }

    bool Pressed(Keys key)
    {
        if (!Native.KeyDown(key))
        {
            _held.Remove(key);
            return false;
        }
        return _held.Add(key);
    }

    void Request()
    {
        try
        {
            var path = Path.Combine(_settings.DataDir, RequestFile);
            File.WriteAllText(path + ".new", $"toggle {L.Key} {L.NamesKey}");
            File.Move(path + ".new", path, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            LauncherLog.Line(_settings, "Клавиша меню: " + e.Message);
        }
    }

    static Keys Key(string name, Keys fallback)
    {
        return Enum.TryParse<Keys>(name, ignoreCase: true, out var key) ? key : fallback;
    }
}
