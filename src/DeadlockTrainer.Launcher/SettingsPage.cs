namespace DeadlockTrainer.Launcher;

public sealed class SettingsPage : PageBase
{
    const long SteamIdBase = 76561197960265728;

    static readonly string[] ConsoleKeys = ["F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12"];

    sealed record Row(Label Caption, Control[] Controls, Label? Hint, int Height);

    readonly LauncherSettings _settings;
    readonly Panel _content = new() { BackColor = Theme.Clip };
    readonly List<Rectangle> _blocks = new();
    readonly ScrollSheet _panel;
    readonly List<Row> _rows = new();
    readonly TextField _account;
    readonly Label _accountHint;
    readonly Label _deadlock = new() { UseMnemonic = false, Font = Ui.Text, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(Theme.S(8), 0, 0, 0) };

    public SettingsPage(LauncherSettings settings, Func<bool> pickDeadlock) : base(L.T("Дело: настройки", "Case: settings"), "page-settings")
    {
        _settings = settings;
        _content.Paint += (_, e) => DrawBlocks(e.Graphics);
        _panel = new ScrollSheet(_content);
        Controls.Add(_panel);

        var app = new Picker(L.T("Приложение", "App")) { Width = Theme.S(200) };
        app.SetOptions([("Русский", L.RussianKey), ("English", L.EnglishKey)], L.Key);
        app.Changed += () => ChangeLanguage(nameof(LauncherSettings.AppLanguage), settings.AppLanguage = app.Value);
        var names = new Picker(L.T("Герои и предметы", "Heroes and items")) { Width = Theme.S(230) };
        names.SetOptions([("Русский", L.RussianNames), ("English", L.EnglishNames)], L.NamesKey);
        names.Changed += () => ChangeLanguage(nameof(LauncherSettings.NamesLanguage), settings.NamesLanguage = names.Value);
        Add(L.T("ЯЗЫК", "LANGUAGE"), L.T("Меню в игре следует за языком приложения.", "The in-game menu follows the app language."), 28, app, names);

        _account = new TextField(L.T("номер или SteamID64", "number or SteamID64"), 17) { Width = Theme.S(200) };
        _account.Value = settings.SteamAccountId == 0 ? "" : settings.SteamAccountId.ToString();
        _account.Committed += SaveAccount;
        _accountHint = Add(L.T("STEAM-АККАУНТ ДЛЯ СТАТИСТИКИ", "STEAM ACCOUNT FOR STATISTICS"), " ", 36, _account)!;

        var change = Button(L.T("Изменить…", "Change…"), () =>
        {
            if (!pickDeadlock()) return;
            ShowValues();
            Saved();
        });
        Add(L.T("ПАПКА DEADLOCK", "DEADLOCK FOLDER"), null, 28, change, _deadlock);

        var key = new Picker(L.T("Клавиша", "Key")) { Width = Theme.S(150) };
        key.SetOptions(ConsoleKeys.Select(k => (k, k)), ConsoleKeys.Contains(settings.ConsoleKey, StringComparer.OrdinalIgnoreCase) ? settings.ConsoleKey.ToUpperInvariant() : "F7");
        key.Changed += () =>
        {
            settings.ConsoleKey = key.Value;
            settings.Save(nameof(LauncherSettings.ConsoleKey), key.Value);
            Saved();
        };
        Add(L.T("КЛАВИША КОНСОЛИ В ИГРЕ", "IN-GAME CONSOLE KEY"), L.T(
            "Эту клавишу лаунчер нажимает сам, чтобы зайти на сервер, когда игра уже открыта. В настройках Deadlock на консоль должна быть назначена та же клавиша.",
            "The launcher presses this key itself to join the server when the game is already open. The same key must be bound to the console in Deadlock settings."), 36, key);

        Add(L.T("ПОВЕДЕНИЕ", "BEHAVIOUR"), null, 96,
            Switch(L.T("Обновлять статистику матчей при запуске лаунчера", "Refresh match statistics when the launcher starts"), settings.AutoRefreshStats, value =>
            {
                settings.AutoRefreshStats = value;
                settings.Save(nameof(LauncherSettings.AutoRefreshStats), value);
            }),
            Switch(L.T("Проверять обновления лаунчера и Deadworks", "Check for launcher and Deadworks updates"), settings.CheckUpdates, value =>
            {
                settings.CheckUpdates = value;
                settings.Save(nameof(LauncherSettings.CheckUpdates), value);
            }),
            Switch(L.T("Выключать сервер после выхода из игры", "Stop the server after you leave the game"), settings.StopServerOnGameExit, value =>
            {
                settings.StopServerOnGameExit = value;
                settings.Save(nameof(LauncherSettings.StopServerOnGameExit), value);
            }));

        Add(L.T("ФАЙЛЫ", "FILES"), L.T("Результаты тренировок, кеш матчей и картинки лежат в папке с данными.", "Training results, the match cache and pictures are in the data folder."), 28,
            Button(L.T("Папка с данными", "Data folder"), () => OpenFolder(settings.DataDir)),
            Button(L.T("Папка с журналами", "Log folder"), () => OpenFolder(settings.LogDir)));

        Subtitle(L.T("Изменения сохраняются сразу", "Changes are saved at once"));
        ShowValues();
    }

    public event Action? Changed;

    public event Action? LanguageChanged;

    protected override void Place()
    {
        _panel.SetBounds(Pad, Top1, Inner, Height - Top1 - Theme.S(20));
        var edge = Theme.S(20);
        var room = _panel.Room - Theme.S(8);
        var top = 0;
        _blocks.Clear();
        var gap = Theme.S(12);
        foreach (var row in _rows)
        {
            var start = top;
            top += Theme.S(9);
            row.Caption.Location = new Point(edge, top);
            top += Theme.S(23);
            var left = edge;
            if (row.Controls[0] is Toggle)
            {
                for (var i = 0; i < row.Controls.Length; i++) row.Controls[i].SetBounds(edge, top + Theme.S(32) * i, Math.Min(room - edge, Theme.S(560)), Theme.ControlHeight);
            }
            else
            {
                foreach (var control in row.Controls)
                {
                    control.Location = new Point(left, top);
                    if (control == _deadlock) control.Size = new Size(room - left, Theme.ControlHeight);
                    left = control.Right + (control is FlatButton && control != row.Controls[^1] || control is Picker ? Theme.S(8) : gap);
                }
            }
            if (row.Hint != null)
            {
                var width = room - left - Theme.S(4);
                var height = TextRenderer.MeasureText(row.Hint.Text, row.Hint.Font, new Size(width, 0), Ui.Wrap).Height;
                row.Hint.SetBounds(left + Theme.S(4), top + Math.Max(0, (Theme.ControlHeight - height) / 2), width, height + Theme.S(4));
            }
            top += row.Height + Theme.S(9);
            _blocks.Add(new Rectangle(0, start, _panel.Room, top - start));
            top += Theme.S(8);
        }
        _content.Size = new Size(_panel.Room, top);
        _content.Invalidate();
    }

    void DrawBlocks(Graphics g)
    {
        Ui.Fill(g, new Rectangle(Point.Empty, _content.Size), Theme.Card);
        foreach (var block in _blocks)
        {
            Ui.Fill(g, block, Theme.Clip);
            Ui.Outline(g, new Rectangle(block.X, block.Y, block.Width - 1, block.Height - 1), Theme.Track);
            Ui.Fill(g, new Rectangle(block.X, block.Y, Theme.S(7), block.Height), Theme.Side);
        }
    }

    Label? Add(string caption, string? hint, int height, params Control[] controls)
    {
        var title = new Label { UseMnemonic = false, Text = caption, Font = Ui.Caps, ForeColor = Theme.Muted, AutoSize = true, Margin = Padding.Empty };
        var note = hint == null ? null : new Label { UseMnemonic = false, Text = hint, Font = Ui.Small, ForeColor = Theme.Muted };
        _content.Controls.Add(title);
        _content.Controls.AddRange(controls);
        if (note != null) _content.Controls.Add(note);
        _rows.Add(new Row(title, controls, note, Theme.S(height)));
        return note;
    }

    static FlatButton Button(string text, Action click)
    {
        var button = Ui.Flat(text, Theme.Card, Theme.CardHover, Theme.Text, Ui.SmallButton);
        button.Width = button.FitWidth;
        button.Click += (_, _) => click();
        return button;
    }

    Toggle Switch(string text, bool value, Action<bool> save)
    {
        var toggle = new Toggle(text) { On = value };
        toggle.Changed += () =>
        {
            save(toggle.On);
            Saved();
        };
        return toggle;
    }

    void ChangeLanguage(string name, string value)
    {
        _settings.Save(name, value);
        L.Use(_settings.AppLanguage, _settings.NamesLanguage);
        BeginInvoke(() => LanguageChanged?.Invoke());
    }

    void ShowValues()
    {
        _deadlock.Text = _settings.DeadlockFound ? _settings.DeadlockDir : L.T("Не найдена — укажи папку …\\steamapps\\common\\Deadlock", "Not found — choose the folder …\\steamapps\\common\\Deadlock");
        _deadlock.ForeColor = _settings.DeadlockFound ? Theme.GoodInk : Theme.BadInk;
        _deadlock.BackColor = _settings.DeadlockFound ? Theme.GoodSoft : Theme.BadSoft;
        var found = SteamLocator.FindAccountId(_settings.SteamExe);
        _accountHint.Text = _settings.SteamAccountId != 0
            ? L.T("Номер задан вручную. Очисти поле — лаунчер возьмёт последнего вошедшего в Steam на этом компьютере.", "Set by hand. Clear the field to use the last account signed in to Steam on this computer.")
            : found != 0
                ? L.T($"Пусто — берётся последний вошедший в Steam на этом компьютере: {found}. Другой аккаунт — впиши его SteamID64 или номер и нажми Enter.", $"Empty — the last account signed in to Steam on this computer is used: {found}. For another one enter its SteamID64 or number and press Enter.")
                : L.T("Аккаунт Steam на этом компьютере не найден. Впиши SteamID64 или номер аккаунта и нажми Enter.", "No Steam account found on this computer. Enter a SteamID64 or an account number and press Enter.");
        if (Width > 0) Place();
    }

    void SaveAccount()
    {
        var text = _account.Value.Trim();
        var value = 0L;
        if (text.Length > 0 && (!long.TryParse(text, out value) || value <= 0))
        {
            _account.Value = _settings.SteamAccountId == 0 ? "" : _settings.SteamAccountId.ToString();
            return;
        }
        if (value > SteamIdBase) value -= SteamIdBase;
        _account.Value = value == 0 ? "" : value.ToString();
        if (value == _settings.SteamAccountId) return;
        _settings.SteamAccountId = value;
        _settings.Save(nameof(LauncherSettings.SteamAccountId), value);
        ShowValues();
        Saved();
    }

    void Saved()
    {
        Subtitle("");
        Marks(new Chip(L.T("Сохранено в", "Saved at"), Tone.Good, $"{DateTime.Now:HH:mm:ss}"));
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
