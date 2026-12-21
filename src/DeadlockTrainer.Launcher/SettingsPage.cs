namespace DeadlockTrainer.Launcher;

public sealed class SettingsPage : Control
{
    const long SteamIdBase = 76561197960265728;

    static readonly string[] ConsoleKeys = ["F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12"];

    readonly LauncherSettings _settings;
    readonly Func<bool> _pickDeadlock;
    readonly int _padding;
    readonly int _inner;
    readonly TextBox _account = new();
    readonly Label _accountHint = new();
    readonly Label _deadlock = new();
    readonly Label _saved = new();
    int _top;

    public SettingsPage(LauncherSettings settings, Size size, int padding, Func<bool> pickDeadlock)
    {
        _settings = settings;
        _pickDeadlock = pickDeadlock;
        _padding = padding;
        Size = size;
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        _inner = size.Width - padding * 2;

        Controls.Add(new Label { Text = "Настройки", Font = Ui.Title, AutoSize = true, Location = new Point(padding - Theme.S(4), Theme.S(14)) });
        _saved.ForeColor = Theme.AccentHover;
        _saved.Font = Ui.Text;
        _saved.AutoSize = true;
        _saved.Location = new Point(padding + Theme.S(190), Theme.S(28));
        Controls.Add(_saved);

        _top = Theme.S(74);
        Caption("STEAM-АККАУНТ ДЛЯ СТАТИСТИКИ");
        _account.BorderStyle = BorderStyle.FixedSingle;
        _account.BackColor = Theme.Card;
        _account.ForeColor = Theme.Text;
        _account.Font = Ui.Text;
        _account.MaxLength = 17;
        _account.Location = new Point(padding, _top);
        _account.Width = Theme.S(180);
        _account.Text = settings.SteamAccountId == 0 ? "" : settings.SteamAccountId.ToString();
        _account.Leave += (_, _) => SaveAccount();
        _account.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            SaveAccount();
        };
        Controls.Add(_account);
        _accountHint.ForeColor = Theme.Muted;
        _accountHint.Font = Ui.Small;
        _accountHint.Location = new Point(padding + _account.Width + Theme.S(12), _top);
        _accountHint.Size = new Size(_inner - _account.Width - Theme.S(12), Theme.S(40));
        Controls.Add(_accountHint);
        _top += Theme.S(52);

        Caption("ПАПКА DEADLOCK");
        _deadlock.ForeColor = Theme.Text;
        _deadlock.Font = Ui.Text;
        _deadlock.AutoEllipsis = true;
        _deadlock.TextAlign = ContentAlignment.MiddleLeft;
        _deadlock.Location = new Point(padding, _top);
        _deadlock.Size = new Size(_inner - Theme.S(132), Theme.S(28));
        Controls.Add(_deadlock);
        var change = Ui.Flat("Изменить…", Theme.Card, Theme.CardHover, Theme.Text, Ui.Small);
        change.Size = new Size(Theme.S(120), Theme.S(28));
        change.Location = new Point(padding + _inner - change.Width, _top);
        change.Click += (_, _) =>
        {
            if (!_pickDeadlock()) return;
            ShowValues();
            Saved();
        };
        Controls.Add(change);
        _top += Theme.S(46);

        Caption("КЛАВИША КОНСОЛИ В ИГРЕ");
        var key = new Picker("Клавиша") { Location = new Point(padding, _top), Width = Theme.S(150) };
        key.SetOptions(ConsoleKeys.Select(k => (k, k)), ConsoleKeys.Contains(settings.ConsoleKey, StringComparer.OrdinalIgnoreCase) ? settings.ConsoleKey.ToUpperInvariant() : "F7");
        key.Changed += () =>
        {
            settings.ConsoleKey = key.Value;
            settings.Save(nameof(LauncherSettings.ConsoleKey), key.Value);
            Saved();
        };
        Controls.Add(key);
        Controls.Add(new Label
        {
            Text = "Эту клавишу лаунчер нажимает сам, чтобы зайти на сервер, когда игра уже открыта. В настройках Deadlock на консоль должна быть назначена та же клавиша.",
            ForeColor = Theme.Muted,
            Font = Ui.Small,
            Location = new Point(padding + key.Width + Theme.S(12), _top - Theme.S(3)),
            Size = new Size(_inner - key.Width - Theme.S(12), Theme.S(40)),
        });
        _top += Theme.S(52);

        Caption("ПОВЕДЕНИЕ");
        Switch("Обновлять статистику матчей при запуске лаунчера", settings.AutoRefreshStats, value =>
        {
            settings.AutoRefreshStats = value;
            settings.Save(nameof(LauncherSettings.AutoRefreshStats), value);
        });
        Switch("Проверять обновления лаунчера и Deadworks", settings.CheckUpdates, value =>
        {
            settings.CheckUpdates = value;
            settings.Save(nameof(LauncherSettings.CheckUpdates), value);
        });
        Switch("Выключать сервер после выхода из игры", settings.StopServerOnGameExit, value =>
        {
            settings.StopServerOnGameExit = value;
            settings.Save(nameof(LauncherSettings.StopServerOnGameExit), value);
        });
        _top += Theme.S(14);

        Caption("ФАЙЛЫ");
        var data = Ui.Flat("Папка с данными", Theme.Card, Theme.CardHover, Theme.Text, Ui.Small);
        data.Size = new Size(Theme.S(150), Theme.S(28));
        data.Location = new Point(padding, _top);
        data.Click += (_, _) => OpenFolder(settings.DataDir);
        Controls.Add(data);
        var logs = Ui.Flat("Папка с журналами", Theme.Card, Theme.CardHover, Theme.Text, Ui.Small);
        logs.Size = new Size(Theme.S(160), Theme.S(28));
        logs.Location = new Point(data.Right + Theme.S(8), _top);
        logs.Click += (_, _) => OpenFolder(settings.LogDir);
        Controls.Add(logs);
        Controls.Add(new Label
        {
            Text = "Результаты тренировок, кеш матчей и картинки лежат в папке с данными.",
            ForeColor = Theme.Muted,
            Font = Ui.Small,
            AutoSize = true,
            Location = new Point(logs.Right + Theme.S(12), _top + Theme.S(6)),
        });

        ShowValues();
    }

    public event Action? Changed;

    void Caption(string text)
    {
        Controls.Add(new Label { Text = text, Font = Ui.Caps, ForeColor = Theme.Muted, AutoSize = true, Location = new Point(_padding, _top) });
        _top += Theme.S(24);
    }

    void Switch(string text, bool value, Action<bool> save)
    {
        var toggle = new Toggle(text) { Location = new Point(_padding, _top), Width = _inner, On = value };
        toggle.Changed += () =>
        {
            save(toggle.On);
            Saved();
        };
        Controls.Add(toggle);
        _top += Theme.S(32);
    }

    void ShowValues()
    {
        _deadlock.Text = _settings.DeadlockFound ? _settings.DeadlockDir : "Не найдена — укажи папку …\\steamapps\\common\\Deadlock";
        _deadlock.ForeColor = _settings.DeadlockFound ? Theme.Text : Theme.Error;
        var found = SteamLocator.FindAccountId(_settings.SteamExe);
        _accountHint.Text = _settings.SteamAccountId != 0
            ? "Номер задан вручную. Очисти поле — лаунчер возьмёт последнего вошедшего в Steam на этом компьютере."
            : found != 0
                ? $"Пусто — берётся последний вошедший в Steam на этом компьютере: {found}. Другой аккаунт — впиши его SteamID64 или номер аккаунта и нажми Enter."
                : "Аккаунт Steam на этом компьютере не найден. Впиши SteamID64 или номер аккаунта и нажми Enter.";
    }

    void SaveAccount()
    {
        var text = _account.Text.Trim();
        var value = 0L;
        if (text.Length > 0 && (!long.TryParse(text, out value) || value <= 0))
        {
            _account.Text = _settings.SteamAccountId == 0 ? "" : _settings.SteamAccountId.ToString();
            return;
        }
        if (value > SteamIdBase) value -= SteamIdBase;
        _account.Text = value == 0 ? "" : value.ToString();
        if (value == _settings.SteamAccountId) return;
        _settings.SteamAccountId = value;
        _settings.Save(nameof(LauncherSettings.SteamAccountId), value);
        ShowValues();
        Saved();
    }

    void Saved()
    {
        _saved.Text = $"Сохранено в {DateTime.Now:HH:mm:ss}";
        Changed?.Invoke();
    }

    static void OpenFolder(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return;
        }
        Ui.Open(folder);
    }
}
