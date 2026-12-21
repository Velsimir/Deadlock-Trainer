namespace DeadlockTrainer.Launcher;

public sealed class LauncherForm : Form
{
    enum Page
    {
        Train,
        Stats,
        Matches,
        Results,
        Settings,
    }

    static int SideWidth => Theme.S(200);
    static int PageWidth => Theme.S(880);
    static int PageHeight => Theme.S(610);
    static int Pad => Theme.S(24);

    const string DeadworksSite = "https://deadworks.net";
    const string ChatHint = "/drill aim";
    const string AimKey = "aim";

    readonly LauncherSettings _settings;
    readonly TrainerSession _session;
    readonly GameInstall _install;
    readonly Panel _side = new();
    readonly Panel _train = new();
    readonly StatsPage _statsPage;
    readonly MatchesPage _matchesPage;
    readonly ResultsPage _resultsPage;
    readonly SettingsPage _settingsPage;
    readonly NavButton _navTrain = new("Тренировки");
    readonly NavButton _navStats = new("Статистика");
    readonly NavButton _navMatches = new("Матчи");
    readonly NavButton _navResults = new("Результаты");
    readonly NavButton _navSettings = new("Настройки");
    readonly Label _server = new();
    readonly Button _stop;
    readonly FlowLayoutPanel _footer = new();
    readonly LinkLabel _updateLink = new();
    readonly LinkLabel _deadworksLink = new();
    readonly LinkLabel _clientLink = new();
    readonly LinkLabel _removeLink = new();
    ReleaseInfo? _selfRelease;
    ReleaseInfo? _deadworksRelease;
    bool _restarting;
    readonly List<ModeCard> _cards = new();
    readonly Label _status = new();
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 2000 };
    readonly CancellationTokenSource _cancel = new();
    bool _busy;

    public LauncherForm(LauncherSettings settings)
    {
        _settings = settings;
        _session = new TrainerSession(settings);
        _install = new GameInstall(settings);
        _session.GameInfoPatched += _install.MarkGameInfoPatched;

        Text = "Deadlock Trainer";
        if (Ui.AppIcon != null) Icon = Ui.AppIcon;
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        Font = Ui.Text;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(SideWidth + PageWidth, PageHeight);

        _side.Location = Point.Empty;
        _side.Size = new Size(SideWidth, PageHeight);
        _side.BackColor = Theme.Side;
        _side.Controls.Add(new Label
        {
            Text = "DEADLOCK\nTRAINER",
            Font = new Font("Segoe UI Semibold", 15f),
            ForeColor = Theme.Gold,
            AutoSize = true,
            Location = new Point(Theme.S(18), Theme.S(18)),
        });

        var navTop = Theme.S(98);
        foreach (var nav in new[] { _navTrain, _navStats, _navMatches, _navResults, _navSettings })
        {
            nav.Location = new Point(Theme.S(10), navTop);
            nav.Size = new Size(SideWidth - Theme.S(20), Theme.S(42));
            navTop += nav.Height + Theme.S(6);
            _side.Controls.Add(nav);
        }
        _navTrain.Click += (_, _) => ShowPage(Page.Train);
        _navStats.Click += (_, _) => ShowPage(Page.Stats);
        _navMatches.Click += (_, _) => ShowPage(Page.Matches);
        _navResults.Click += (_, _) => ShowPage(Page.Results);
        _navSettings.Click += (_, _) => ShowPage(Page.Settings);

        _server.Location = new Point(Theme.S(20), PageHeight - Theme.S(108));
        _server.Size = new Size(SideWidth - Theme.S(30), Theme.S(22));
        _server.Font = Ui.Small;
        _side.Controls.Add(_server);

        _stop = Ui.Flat("Выключить сервер", Theme.Card, Theme.CardHover, Theme.Text, Ui.Small);
        _stop.Location = new Point(Theme.S(10), PageHeight - Theme.S(82));
        _stop.Size = new Size(SideWidth - Theme.S(20), Theme.S(32));
        _stop.Click += (_, _) => StopServer();
        _side.Controls.Add(_stop);

        _side.Controls.Add(new Label { Text = SelfUpdate.CurrentText, ForeColor = Theme.Border, Font = Ui.Small, AutoSize = true, Location = new Point(Theme.S(20), PageHeight - Theme.S(34)) });
        Controls.Add(_side);

        var inner = PageWidth - Pad * 2;
        _train.Location = new Point(SideWidth, 0);
        _train.Size = new Size(PageWidth, PageHeight);
        _train.BackColor = Theme.Back;
        _train.Controls.Add(new Label { Text = "Тренировки", Font = Ui.Title, AutoSize = true, Location = new Point(Pad - Theme.S(4), Theme.S(14)) });
        _train.Controls.Add(new Label
        {
            Text = "Нажми на режим — сервер и игра поднимутся сами. Настройки режима можно выбрать заранее на его карточке.",
            ForeColor = Theme.Muted,
            AutoSize = true,
            Location = new Point(Pad, Theme.S(62)),
        });

        var top = Theme.S(98);
        foreach (var mode in TrainingMode.All)
        {
            var card = new ModeCard(mode) { Location = new Point(Pad, top), Width = inner };
            card.Click += (_, _) =>
            {
                if (card.Mode.Link != null) OpenLink(card.Mode.Link);
                else if (card.Mode.Available) _ = LaunchAsync(card.Mode);
            };
            if (mode.Key == AimKey) AddAimOptions(card);
            else if (mode.Options != null) AddModeOptions(card);
            _cards.Add(card);
            _train.Controls.Add(card);
            top += card.Height + Theme.S(8);
        }

        _status.Location = new Point(Pad, top + Theme.S(6));
        _status.Size = new Size(inner, Theme.S(42));
        _status.ForeColor = Theme.Muted;
        _train.Controls.Add(_status);

        _footer.Location = new Point(Pad - Theme.S(3), PageHeight - Theme.S(34));
        _footer.Size = new Size(inner + Theme.S(6), Theme.S(24));
        _footer.WrapContents = false;
        AddFooterLink(_updateLink, Theme.Gold, () => _ = UpdateSelfAsync());
        AddFooterLink(_deadworksLink, Theme.Gold, () => _ = UpdateDeadworksAsync());
        AddFooterLink(_clientLink, Theme.Muted, () => OpenLink(DeadworksSite));
        AddFooterLink(_removeLink, Theme.Muted, () => RemoveFromGame());
        _clientLink.Text = "Меню в игре: нужен клиент Deadworks";
        _removeLink.Text = "Удалить из игры";
        _train.Controls.Add(_footer);
        Controls.Add(_train);

        _statsPage = new StatsPage(settings, new Size(PageWidth, PageHeight), Pad) { Location = new Point(SideWidth, 0), Visible = false };
        _statsPage.LaunchRequested += (mode, location) =>
        {
            if (_busy) return;
            ShowPage(Page.Train);
            _ = LaunchAsync(mode, location);
        };
        Controls.Add(_statsPage);

        _matchesPage = new MatchesPage(settings, new Size(PageWidth, PageHeight), Pad) { Location = new Point(SideWidth, 0), Visible = false };
        Controls.Add(_matchesPage);
        _statsPage.ReportChanged += ShowReport;
        ShowReport();

        _resultsPage = new ResultsPage(settings, new Size(PageWidth, PageHeight), Pad) { Location = new Point(SideWidth, 0), Visible = false };
        Controls.Add(_resultsPage);
        _settingsPage = new SettingsPage(settings, new Size(PageWidth, PageHeight), Pad, AskDeadlockDir) { Location = new Point(SideWidth, 0), Visible = false };
        _settingsPage.Changed += RefreshState;
        Controls.Add(_settingsPage);

        ShowPage(Page.Train);
        RefreshState();
        _timer.Tick += (_, _) => OnTick();
        _timer.Start();
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Offline { get; set; }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (Offline) return;
        if (_settings.CheckUpdates) _ = CheckUpdatesAsync();
        _statsPage.AutoRefresh();
    }

    public void StartAutomatically(TrainingMode mode, string location = "")
    {
        Shown += (_, _) => _ = LaunchAsync(mode, location);
    }

    public void ShowStats(MatchFilter filter)
    {
        ShowPage(Page.Stats);
        if (!filter.IsEmpty) _statsPage.ApplyFilter(filter);
    }

    public void ShowMatches(int index, bool bottom, MatchFilter filter)
    {
        ShowPage(Page.Matches);
        if (!filter.IsEmpty) _matchesPage.ApplyFilter(filter);
        _matchesPage.Select(index, bottom);
    }

    public void ShowResults(string drill = "")
    {
        ShowPage(Page.Results);
        if (drill.Length > 0) _resultsPage.Select(drill);
    }

    public void ShowSettings()
    {
        ShowPage(Page.Settings);
    }

    void AddAimOptions(ModeCard card)
    {
        var right = card.Width - Theme.S(160);
        foreach (var (caption, options, name, width) in new[]
        {
            ("Бот", AimOptions.Moves, nameof(LauncherSettings.AimMove), 124),
            ("Цель", AimOptions.Targets, nameof(LauncherSettings.AimTarget), 124),
            ("Место", AimOptions.Locations, nameof(LauncherSettings.AimLocation), 166),
        })
        {
            var picker = new Picker(caption) { Width = Theme.S(width), Fill = Theme.Back };
            picker.Location = new Point(right - picker.Width, (card.Height - picker.Height) / 2);
            picker.SetOptions(options, AimValue(name));
            picker.Changed += () =>
            {
                switch (name)
                {
                    case nameof(LauncherSettings.AimMove): _settings.AimMove = picker.Value; break;
                    case nameof(LauncherSettings.AimTarget): _settings.AimTarget = picker.Value; break;
                    default: _settings.AimLocation = picker.Value; break;
                }
                _settings.Save(name, picker.Value);
            };
            card.Controls.Add(picker);
            right = picker.Left - Theme.S(8);
        }
        card.Reserved = card.Width - Theme.S(230) - right + Theme.S(24);
    }

    void AddModeOptions(ModeCard card)
    {
        var mode = card.Mode;
        var right = card.Width - Theme.S(160);
        foreach (var option in mode.Options!.Reverse())
        {
            var picker = new Picker(option.Caption) { Width = Theme.S(option.Width), Fill = Theme.Back };
            picker.Location = new Point(right - picker.Width, (card.Height - picker.Height) / 2);
            picker.SetOptions(option.Choices, _settings.Option(mode, option));
            picker.Changed += () => _settings.SaveOption(mode, option, picker.Value);
            card.Controls.Add(picker);
            right = picker.Left - Theme.S(8);
        }
        card.Reserved = card.Width - Theme.S(230) - right + Theme.S(24);
    }

    string AimValue(string name)
    {
        return name switch
        {
            nameof(LauncherSettings.AimMove) => _settings.AimMove,
            nameof(LauncherSettings.AimTarget) => _settings.AimTarget,
            _ => _settings.AimLocation,
        };
    }

    void ShowReport()
    {
        _navStats.Badge = _statsPage.WeakLanes;
        _matchesPage.Display(_statsPage.Full, _statsPage.Data);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_restarting && e.CloseReason == CloseReason.UserClosing && _session.ServerRunning)
        {
            if (_session.GameRunning)
            {
                var answer = MessageBox.Show(this, "Deadlock ещё запущен. Если закрыть лаунчер, сервер тренировок выключится и тренировка прервётся.\n\nЗакрыть лаунчер?", "Deadlock Trainer", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
            }
            _session.StopServer();
        }

        _cancel.Cancel();
        _statsPage.Cancel();
        base.OnFormClosing(e);
    }

    void ShowPage(Page page)
    {
        _train.Visible = page == Page.Train;
        _statsPage.Visible = page == Page.Stats;
        _matchesPage.Visible = page == Page.Matches;
        _navTrain.Selected = page == Page.Train;
        _navStats.Selected = page == Page.Stats;
        _navMatches.Selected = page == Page.Matches;
        _navResults.Selected = page == Page.Results;
        _navSettings.Selected = page == Page.Settings;
        if (page == Page.Results) _resultsPage.Reload();
        _resultsPage.Visible = page == Page.Results;
        _settingsPage.Visible = page == Page.Settings;
    }

    async Task LaunchAsync(TrainingMode mode, string location = "")
    {
        if (_busy) return;
        _busy = true;
        _session.Location = location.Length > 0 ? location : _settings.AimLocation;
        _session.Target = _settings.AimTarget;
        _session.Move = _settings.AimMove;
        _session.Options = mode.Options == null ? Array.Empty<string>() : mode.Options.Select((o, i) => i == 0 && o.Choices.Any(c => c.Value == location) ? location : _settings.Option(mode, o)).ToArray();
        foreach (var card in _cards) card.Selected = card.Mode == mode;
        try
        {
            if (!_settings.DeadlockFound && !AskDeadlockDir())
            {
                SetStatus("Не указана папка Deadlock. Игра должна быть установлена в Steam.", Theme.Error);
                return;
            }

            await _install.PrepareAsync(ConfirmDeadworks, text => SetStatus(text, Theme.Muted), _cancel.Token);

            var result = await _session.StartAsync(mode, false, text => SetStatus(text, Theme.Muted), _cancel.Token);
            if (result == LaunchResult.GameWithoutPanels)
            {
                Activate();
                var answer = MessageBox.Show(this, "Deadlock запущен без панелей Deadworks: меню тренировки в игре не покажется, пока игру не перезапустить.\n\nПерезапустить Deadlock сейчас? Это около 30 секунд.\n\n«Нет» — зайти так и запускать тренировку командами в чате.", "Deadlock Trainer", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (answer == DialogResult.Cancel)
                {
                    SetStatus("Запуск отменён.", Theme.Muted);
                    return;
                }

                if (answer == DialogResult.Yes)
                {
                    await _session.RestartGameAsync(mode, text => SetStatus(text, Theme.Muted), _cancel.Token);
                    result = LaunchResult.GameStarted;
                }
                else
                {
                    result = await _session.StartAsync(mode, true, text => SetStatus(text, Theme.Muted), _cancel.Token);
                }
            }

            if (result == LaunchResult.ConsoleFailed)
            {
                Activate();
                var answer = MessageBox.Show(this, "Не получилось зайти на сервер через консоль открытой игры.\n\nПерезапустить Deadlock сразу с заходом на сервер? Это около 30 секунд.", "Deadlock Trainer", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes)
                {
                    Clipboard.SetText(_settings.ConnectCommand);
                    SetStatus($"Зайди вручную: открой консоль игры и вставь {_settings.ConnectCommand} (скопировано). Меню «{mode.Title}» откроется само.", Theme.Gold);
                    return;
                }

                await _session.RestartGameAsync(mode, text => SetStatus(text, Theme.Muted), _cancel.Token);
                result = LaunchResult.GameStarted;
            }

            var how = result switch
            {
                LaunchResult.JoinedThroughConsole => "Зашёл на сервер через консоль игры.",
                LaunchResult.AlreadyOnServer => "Ты уже на сервере.",
                _ => "Deadlock запускается и заходит на сервер.",
            };
            var next = GameInfoPatcher.BootstrapInstalled(_settings.DeadlockDir)
                ? $"Выбери героя — меню «{mode.Title}» откроется само."
                : $"Клиента Deadworks нет, меню в игре не покажется: выбери героя и напиши в чат {ChatHint}.";
            SetStatus($"{how} {next} Сервер выключится после выхода из игры.", Theme.Gold);
            if (result != LaunchResult.AlreadyOnServer || WindowState != FormWindowState.Minimized) WindowState = FormWindowState.Minimized;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            SetStatus(e.Message, Theme.Error);
        }
        finally
        {
            _busy = false;
            RefreshState();
        }
    }

    async Task CheckUpdatesAsync()
    {
        try
        {
            _selfRelease = await SelfUpdate.CheckAsync(_settings, _cancel.Token);
            if (_install.DeadworksPresent)
            {
                var latest = await GitHubReleases.LatestAsync(_settings.ReleaseApi, _settings.DeadworksRepo, _cancel.Token);
                _deadworksRelease = latest != null && latest.Tag != _install.DeadworksTag && latest.Zip(GameInstall.DeadworksAssetPrefix) != null ? latest : null;
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
        {
            LauncherLog.Line(_settings, "Проверка обновлений не удалась: " + e.Message);
        }

        if (!IsDisposed) RefreshState();
    }

    async Task UpdateSelfAsync()
    {
        if (_busy || _selfRelease == null) return;
        if (_session.ServerRunning)
        {
            SetStatus("Сначала выключи сервер, потом обновляй лаунчер.", Theme.Error);
            return;
        }

        _busy = true;
        RefreshState();
        try
        {
            await SelfUpdate.ApplyAsync(_selfRelease, text => SetStatus(text, Theme.Muted), _cancel.Token);
            SetStatus($"Обновление {_selfRelease.Tag} установлено, перезапускаюсь…", Theme.Gold);
            SelfUpdate.Restart();
            _restarting = true;
            Close();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            SetStatus("Обновление не установлено: " + e.Message, Theme.Error);
        }
        finally
        {
            _busy = false;
            if (!IsDisposed) RefreshState();
        }
    }

    async Task UpdateDeadworksAsync()
    {
        if (_busy || _deadworksRelease == null) return;
        if (_session.ServerRunning)
        {
            SetStatus("Сначала выключи сервер, потом обновляй Deadworks.", Theme.Error);
            return;
        }

        var known = _install.DeadworksTag.Length > 0;
        var question = known
            ? $"Обновить Deadworks с {_install.DeadworksTag} до {_deadworksRelease.Tag}?"
            : $"Версия установленного Deadworks неизвестна: его ставил не этот лаунчер.\n\nПоставить Deadworks {_deadworksRelease.Tag} поверх?";
        if (MessageBox.Show(this, question + $"\n\nФайлы сервера в папке игры будут заменены:\n{_settings.ServerDir}", "Deadlock Trainer", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

        _busy = true;
        RefreshState();
        try
        {
            await _install.InstallDeadworksAsync(_deadworksRelease, text => SetStatus(text, Theme.Muted), _cancel.Token);
            SetStatus($"Deadworks {_deadworksRelease.Tag} установлен.", Theme.Gold);
            _deadworksRelease = null;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            SetStatus("Deadworks не обновлён: " + e.Message, Theme.Error);
        }
        finally
        {
            _busy = false;
            RefreshState();
        }
    }

    void RemoveFromGame()
    {
        if (_busy) return;
        if (_session.ServerRunning || _session.GameRunning)
        {
            SetStatus("Сначала закрой игру и выключи сервер.", Theme.Error);
            return;
        }

        var answer = MessageBox.Show(this, $"Убрать из папки игры всё, что поставил этот лаунчер: сервер Deadworks, плагин тренажёра и блок в gameinfo.gi?\n\n{_settings.DeadlockDir}\n\nРезультаты тренировок и сам лаунчер останутся.", "Deadlock Trainer", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (answer != DialogResult.Yes) return;

        try
        {
            var removed = _install.Uninstall();
            foreach (var item in removed) LauncherLog.Line(_settings, "Удалено: " + item);
            SetStatus($"Из папки игры убрано файлов: {removed.Count}. Список — в журнале лаунчера.", Theme.Muted);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            SetStatus("Удаление не закончено: " + e.Message, Theme.Error);
        }
        RefreshState();
    }

    bool ConfirmDeadworks(ReleaseInfo release)
    {
        Activate();
        var answer = MessageBox.Show(this, $"В папке игры нет сервера Deadworks — без него тренировки не запускаются.\n\nСкачать Deadworks {release.Tag} с GitHub и распаковать в папку игры?\n{_settings.DeadlockDir}", "Deadlock Trainer", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer == DialogResult.Yes) return true;
        SetStatus("Запуск отменён: сервер Deadworks не установлен.", Theme.Muted);
        return false;
    }

    bool AskDeadlockDir()
    {
        using var dialog = new FolderBrowserDialog { Description = "Укажи папку Deadlock (…\\steamapps\\common\\Deadlock)", UseDescriptionForTitle = true };
        while (dialog.ShowDialog(this) == DialogResult.OK)
        {
            if (SteamLocator.IsDeadlockDir(dialog.SelectedPath))
            {
                _settings.SetDeadlockDir(dialog.SelectedPath);
                _install.Reload();
                return true;
            }
            MessageBox.Show(this, "В этой папке нет game\\citadel\\gameinfo.gi — это не папка Deadlock.", "Deadlock Trainer", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        return false;
    }

    void AddFooterLink(LinkLabel link, Color color, Action click)
    {
        link.AutoSize = true;
        link.LinkColor = color;
        link.ActiveLinkColor = Theme.Text;
        link.VisitedLinkColor = color;
        link.LinkBehavior = LinkBehavior.HoverUnderline;
        link.Margin = new Padding(0, 0, Theme.S(14), 0);
        link.Visible = false;
        link.LinkClicked += (_, _) => click();
        _footer.Controls.Add(link);
    }

    void OpenLink(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            SetStatus("Не получилось открыть ссылку: " + url, Theme.Error);
        }
    }

    void StopServer()
    {
        _session.StopServer();
        SetStatus("Сервер выключен.", Theme.Muted);
        RefreshState();
    }

    void OnTick()
    {
        if (_busy) return;
        switch (_session.Tick())
        {
            case SessionEvent.GameClosedServerStopped:
                SetStatus("Игра закрыта, сервер выключен.", Theme.Muted);
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                break;
            case SessionEvent.GameClosed:
                SetStatus("Игра закрыта. Сервер ещё работает.", Theme.Muted);
                break;
            case SessionEvent.ServerLost:
                SetStatus("Сервер закрылся.", Theme.Error);
                break;
        }
        RefreshState();
    }

    void RefreshState()
    {
        var server = _session.ServerRunning;
        _stop.Visible = server;
        _stop.Enabled = !_busy;
        _server.Text = server ? "●  Сервер работает" : "●  Сервер выключен";
        _server.ForeColor = server ? Theme.AccentHover : Theme.Muted;

        _updateLink.Text = _selfRelease == null ? "" : $"Обновить до {_selfRelease.Tag}";
        _updateLink.Visible = _selfRelease != null;
        _deadworksLink.Text = _deadworksRelease == null ? "" : _install.DeadworksTag.Length > 0 ? $"Обновить Deadworks до {_deadworksRelease.Tag}" : $"Deadworks: поставить {_deadworksRelease.Tag}";
        _deadworksLink.Visible = _deadworksRelease != null;
        _clientLink.Visible = _settings.DeadlockFound && !GameInfoPatcher.BootstrapInstalled(_settings.DeadlockDir);
        _removeLink.Visible = _install.AnythingInstalled;
        if (_status.Text.Length == 0) SetStatus(server ? "Сервер уже работает." : "Сервер выключен. «Запустить» поднимет сервер и игру.", Theme.Muted);
    }

    void SetStatus(string text, Color color)
    {
        _status.ForeColor = color;
        if (_status.Text != text) Log(text);
        _status.Text = text;
    }

    void Log(string text)
    {
        LauncherLog.Line(_settings, text);
    }
}
