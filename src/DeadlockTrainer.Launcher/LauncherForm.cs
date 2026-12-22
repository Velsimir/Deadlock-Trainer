namespace DeadlockTrainer.Launcher;

public sealed class LauncherForm : FrameForm
{
    enum Page
    {
        Train,
        Stats,
        Matches,
        Results,
        Settings,
    }

    const string DeadworksSite = "https://deadworks.net";

    static readonly Size Smallest = new(1080, 668);

    static int SideWidth => Theme.S(200);
    static int LogoHeight => Theme.S(84);

    readonly LauncherSettings _settings;
    readonly TrainerSession _session;
    readonly GameInstall _install;
    readonly MenuKeyWatcher _menuKey;
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 2000 };
    readonly CancellationTokenSource _cancel = new();
    SidePanel _side = null!;
    TrainPage _train = null!;
    StatsPage _statsPage = null!;
    MatchesPage _matchesPage = null!;
    ResultsPage _resultsPage = null!;
    SettingsPage _settingsPage = null!;
    NavButton[] _nav = [];
    Panel _line = null!;
    Label _server = null!;
    FlatButton _stop = null!;
    Label _version = null!;
    TextLink _updateLink = null!;
    TextLink _deadworksLink = null!;
    TextLink _clientLink = null!;
    TextLink _removeLink = null!;
    ReleaseInfo? _selfRelease;
    ReleaseInfo? _deadworksRelease;
    bool _restarting;
    bool _busy;

    public LauncherForm(LauncherSettings settings) : base(true)
    {
        _settings = settings;
        _session = new TrainerSession(settings);
        _install = new GameInstall(settings);
        _session.GameInfoPatched += _install.MarkGameInfoPatched;
        _menuKey = new MenuKeyWatcher(settings, _session);

        DragHeight = LogoHeight;
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = OuterSize(new Size(Theme.S(Smallest.Width), Theme.S(Smallest.Height)));
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Size = settings.WindowWidth > 0
            ? new Size(Math.Min(area.Width, Theme.S(settings.WindowWidth)), Math.Min(area.Height, Theme.S(settings.WindowHeight)))
            : MinimumSize;

        Build(Page.Train);
        _timer.Tick += (_, _) => OnTick();
        _timer.Start();
    }

    void Build(Page page)
    {
        SuspendLayout();
        _side = new SidePanel(LogoHeight);
        _side.Controls.Add(new Caption
        {
            Text = "DEADLOCK\nTRAINER",
            Font = new Font("Segoe UI Semibold", 15f),
            ForeColor = Theme.Gold,
            Location = new Point(Theme.S(18), Theme.S(14)),
        });

        _nav =
        [
            new NavButton(L.T("Тренировки", "Trainings")),
            new NavButton(L.T("Статистика", "Statistics")),
            new NavButton(L.T("Матчи", "Matches")),
            new NavButton(L.T("Результаты", "Results")),
            new NavButton(L.T("Настройки", "Settings")),
        ];
        var top = LogoHeight + Theme.S(4);
        for (var i = 0; i < _nav.Length; i++)
        {
            var target = (Page)i;
            _nav[i].SetBounds(Theme.S(10), top, SideWidth - Theme.S(20), Theme.S(42));
            _nav[i].Click += (_, _) => ShowPage(target);
            _side.Controls.Add(_nav[i]);
            top += Theme.S(48);
        }

        _line = new Panel { BackColor = Theme.Card, Bounds = new Rectangle(Theme.S(20), top + Theme.S(6), SideWidth - Theme.S(40), 1) };
        _server = new Label { UseMnemonic = false, Font = Ui.Small, Bounds = new Rectangle(Theme.S(20), _line.Bottom + Theme.S(12), SideWidth - Theme.S(30), Theme.S(22)) };
        _stop = Ui.Flat(L.T("Выключить сервер", "Stop server"), Theme.Card, Theme.CardHover, Theme.Text, Ui.Small);
        _stop.SetBounds(Theme.S(10), _server.Bottom + Theme.S(6), SideWidth - Theme.S(20), Theme.S(32));
        _stop.Click += (_, _) => StopServer();
        _version = new Label { UseMnemonic = false, Text = L.T("Версия ", "Version ") + SelfUpdate.CurrentText, ForeColor = Theme.Border, Font = Ui.Small, AutoSize = true };
        _side.Controls.AddRange([_line, _server, _stop, _version]);
        Controls.Add(_side);

        _updateLink = new TextLink(Theme.Gold, () => _ = UpdateSelfAsync());
        _deadworksLink = new TextLink(Theme.Gold, () => _ = UpdateDeadworksAsync());
        _clientLink = new TextLink(Theme.Muted, () => OpenLink(DeadworksSite)) { Text = L.T("Меню в игре: нужен клиент Deadworks", "In-game menu: the Deadworks client is needed") };
        _removeLink = new TextLink(Theme.Muted, RemoveFromGame) { Text = L.T("Удалить из игры", "Remove from the game") };
        _train = new TrainPage(Run, [_updateLink, _deadworksLink, _clientLink, _removeLink]);

        _statsPage = new StatsPage(_settings);
        _statsPage.LaunchRequested += (mode, location) =>
        {
            if (_busy) return;
            ShowPage(Page.Train);
            _ = LaunchAsync(mode, location);
        };
        _matchesPage = new MatchesPage(_settings);
        _statsPage.ReportChanged += ShowReport;
        _resultsPage = new ResultsPage(_settings);
        _settingsPage = new SettingsPage(_settings, AskDeadlockDir);
        _settingsPage.Changed += RefreshState;
        _settingsPage.LanguageChanged += Rebuild;

        ShowPage(page);
        Controls.AddRange(Pages());
        ResumeLayout(true);
        ShowReport();
        RefreshState();
    }

    Control[] Pages()
    {
        return [_train, _statsPage, _matchesPage, _resultsPage, _settingsPage];
    }

    void Rebuild()
    {
        _statsPage.Cancel();
        var old = Pages().Append(_side).ToList();
        Build(Page.Settings);
        foreach (var control in old)
        {
            Controls.Remove(control);
            control.Dispose();
        }
        _statsPage.LoadNames();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (_settingsPage == null || ClientSize.Width == 0) return;
        _side.SetBounds(0, 0, SideWidth, ClientSize.Height);
        foreach (var page in Pages()) page.SetBounds(SideWidth, 0, ClientSize.Width - SideWidth, ClientSize.Height);
    }

    void Run(TrainingMode mode)
    {
        if (mode.Link != null) OpenLink(mode.Link);
        else _ = LaunchAsync(mode);
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Offline { get; set; }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (Offline) return;
        if (_settings.WindowMaximized) WindowState = FormWindowState.Maximized;
        _statsPage.LoadNames();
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

    void ShowReport()
    {
        _nav[(int)Page.Stats].Badge = _statsPage.WeakLanes;
        _matchesPage.Display(_statsPage.Full, _statsPage.Data);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_restarting && e.CloseReason == CloseReason.UserClosing && !Offline && _session.ServerRunning)
        {
            if (_session.GameRunning)
            {
                var answer = Dialog.Ask(this, L.T("Закрыть лаунчер?", "Close the launcher?"), L.T("Deadlock ещё запущен. Если закрыть лаунчер, сервер тренировок выключится и тренировка прервётся.", "Deadlock is still running. Closing the launcher stops the training server and interrupts the training."), false, L.T("Закрыть", "Close"), L.T("Остаться", "Stay"));
                if (answer != 0)
                {
                    e.Cancel = true;
                    return;
                }
            }
            _session.StopServer();
        }

        if (!Offline) SaveWindow();
        _menuKey.Dispose();
        _cancel.Cancel();
        _statsPage.Cancel();
        base.OnFormClosing(e);
    }

    void SaveWindow()
    {
        var bounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        var unit = Theme.S(1000) / 1000f;
        try
        {
            _settings.Save(nameof(LauncherSettings.WindowWidth), (long)MathF.Round(bounds.Width / unit));
            _settings.Save(nameof(LauncherSettings.WindowHeight), (long)MathF.Round(bounds.Height / unit));
            _settings.Save(nameof(LauncherSettings.WindowMaximized), WindowState == FormWindowState.Maximized);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log("Размер окна не сохранён: " + e.Message);
        }
    }

    void ShowPage(Page page)
    {
        if (page == Page.Results) _resultsPage.Reload();
        var pages = Pages();
        for (var i = 0; i < pages.Length; i++)
        {
            pages[i].Visible = i == (int)page;
            _nav[i].Selected = i == (int)page;
        }
    }

    async Task LaunchAsync(TrainingMode mode, string location = "")
    {
        if (_busy) return;
        _busy = true;
        _session.Location = location;
        _train.CanRun = false;
        try
        {
            if (!_settings.DeadlockFound && !AskDeadlockDir())
            {
                SetStatus(L.T("Не указана папка Deadlock. Игра должна быть установлена в Steam.", "The Deadlock folder is not set. The game must be installed in Steam."), Theme.Error);
                return;
            }

            await _install.PrepareAsync(ConfirmDeadworks, text => SetStatus(text, Theme.Muted), _cancel.Token);

            var result = await _session.StartAsync(mode, false, text => SetStatus(text, Theme.Muted), _cancel.Token);
            if (result == LaunchResult.GameWithoutPanels)
            {
                Activate();
                var answer = Dialog.Ask(this, L.T("Перезапустить Deadlock?", "Restart Deadlock?"), L.T("Игра запущена без панелей Deadworks: меню тренировки в ней не покажется, пока игру не перезапустить. Это около 30 секунд.", "The game was started without Deadworks panels: the training menu will not show until it is restarted. It takes about 30 seconds."), false, L.T("Перезапустить", "Restart"), L.T("Зайти без меню", "Join without the menu"), L.T("Отмена", "Cancel"));
                if (answer is not (0 or 1))
                {
                    SetStatus(L.T("Запуск отменён.", "Start cancelled."), Theme.Muted);
                    return;
                }

                if (answer == 0)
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
                var answer = Dialog.Ask(this, L.T("Перезапустить Deadlock?", "Restart Deadlock?"), L.T("Не получилось зайти на сервер через консоль открытой игры. Можно перезапустить Deadlock сразу с заходом на сервер — это около 30 секунд.", "Could not join the server through the console of the open game. Deadlock can be restarted straight into the server — it takes about 30 seconds."), false, L.T("Перезапустить", "Restart"), L.T("Зайду сам", "I'll join myself"));
                if (answer != 0)
                {
                    Clipboard.SetText(_settings.ConnectCommand);
                    SetStatus(L.T($"Зайди вручную: открой консоль игры и вставь {_settings.ConnectCommand} (скопировано). Меню «{mode.Title}» откроется само.", $"Join by hand: open the game console and paste {_settings.ConnectCommand} (copied). The {mode.Title} menu will open by itself."), Theme.Gold);
                    return;
                }

                await _session.RestartGameAsync(mode, text => SetStatus(text, Theme.Muted), _cancel.Token);
                result = LaunchResult.GameStarted;
            }

            var how = result switch
            {
                LaunchResult.JoinedThroughConsole => L.T("Зашёл на сервер через консоль игры.", "Joined the server through the game console."),
                LaunchResult.AlreadyOnServer => L.T("Ты уже на сервере.", "You are already on the server."),
                _ => L.T("Deadlock запускается и заходит на сервер.", "Deadlock is starting and joining the server."),
            };
            var next = GameInfoPatcher.BootstrapInstalled(_settings.DeadlockDir)
                ? L.T($"Выбери героя — меню «{mode.Title}» откроется само. Клавиша {_settings.MenuKey} открывает его снова, лаунчер не закрывай.", $"Pick a hero — the {mode.Title} menu opens by itself. The {_settings.MenuKey} key opens it again; keep the launcher running.")
                : L.T("Клиента Deadworks нет, меню в игре не покажется: выбери героя — команды придут в чат.", "There is no Deadworks client, so the in-game menu will not show: pick a hero and the commands will come in chat.");
            SetStatus($"{how} {next}", Theme.Gold);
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
            _train.CanRun = true;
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
            SetStatus(L.T("Сначала выключи сервер, потом обновляй лаунчер.", "Stop the server first, then update the launcher."), Theme.Error);
            return;
        }

        _busy = true;
        RefreshState();
        try
        {
            await SelfUpdate.ApplyAsync(_selfRelease, text => SetStatus(text, Theme.Muted), _cancel.Token);
            SetStatus(L.T($"Обновление {_selfRelease.Tag} установлено, перезапускаюсь…", $"Update {_selfRelease.Tag} installed, restarting…"), Theme.Gold);
            SelfUpdate.Restart();
            _restarting = true;
            Close();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            SetStatus(L.T("Обновление не установлено: ", "Update not installed: ") + e.Message, Theme.Error);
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
            SetStatus(L.T("Сначала выключи сервер, потом обновляй Deadworks.", "Stop the server first, then update Deadworks."), Theme.Error);
            return;
        }

        var known = _install.DeadworksTag.Length > 0;
        var question = known
            ? L.T($"Сейчас стоит {_install.DeadworksTag}, доступна {_deadworksRelease.Tag}.", $"{_install.DeadworksTag} is installed, {_deadworksRelease.Tag} is available.")
            : L.T($"Версия установленного Deadworks неизвестна: его ставил не этот лаунчер. Версия {_deadworksRelease.Tag} встанет поверх.", $"The installed Deadworks version is unknown: this launcher did not install it. {_deadworksRelease.Tag} will be installed over it.");
        var files = L.T("Файлы сервера в папке игры будут заменены:", "Server files in the game folder will be replaced:");
        if (Dialog.Ask(this, L.T("Обновить Deadworks?", "Update Deadworks?"), $"{question}\n\n{files}\n{_settings.ServerDir}", false, L.T("Обновить", "Update"), L.T("Не сейчас", "Not now")) != 0) return;

        _busy = true;
        RefreshState();
        try
        {
            await _install.InstallDeadworksAsync(_deadworksRelease, text => SetStatus(text, Theme.Muted), _cancel.Token);
            SetStatus(L.T($"Deadworks {_deadworksRelease.Tag} установлен.", $"Deadworks {_deadworksRelease.Tag} installed."), Theme.Gold);
            _deadworksRelease = null;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e)
        {
            SetStatus(L.T("Deadworks не обновлён: ", "Deadworks not updated: ") + e.Message, Theme.Error);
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
            SetStatus(L.T("Сначала закрой игру и выключи сервер.", "Close the game and stop the server first."), Theme.Error);
            return;
        }

        var text = L.T(
            $"Из папки игры уйдёт всё, что поставил этот лаунчер: сервер Deadworks, плагин тренажёра и блок в gameinfo.gi.\n\n{_settings.DeadlockDir}\n\nРезультаты тренировок и сам лаунчер останутся.",
            $"Everything this launcher put into the game folder will be removed: the Deadworks server, the trainer plugin and the gameinfo.gi block.\n\n{_settings.DeadlockDir}\n\nTraining results and the launcher itself will stay.");
        if (Dialog.Ask(this, L.T("Удалить тренажёр из игры?", "Remove the trainer from the game?"), text, true, L.T("Удалить", "Remove"), L.T("Отмена", "Cancel")) != 0) return;

        try
        {
            var removed = _install.Uninstall();
            foreach (var item in removed) LauncherLog.Line(_settings, "Удалено: " + item);
            SetStatus(L.T($"Из папки игры убрано файлов: {removed.Count}. Список — в журнале лаунчера.", $"Files removed from the game folder: {removed.Count}. The list is in the launcher log."), Theme.Muted);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            SetStatus(L.T("Удаление не закончено: ", "Removal not finished: ") + e.Message, Theme.Error);
        }
        RefreshState();
    }

    bool ConfirmDeadworks(ReleaseInfo release)
    {
        Activate();
        var text = L.T(
            $"В папке игры нет сервера Deadworks — без него тренировки не запускаются. Лаунчер скачает его с GitHub и распакует в папку игры:\n\n{_settings.DeadlockDir}",
            $"There is no Deadworks server in the game folder, and trainings do not start without it. The launcher will download it from GitHub and unpack it into the game folder:\n\n{_settings.DeadlockDir}");
        if (Dialog.Ask(this, L.T($"Скачать Deadworks {release.Tag}?", $"Download Deadworks {release.Tag}?"), text, false, L.T("Скачать", "Download"), L.T("Отмена", "Cancel")) == 0) return true;
        SetStatus(L.T("Запуск отменён: сервер Deadworks не установлен.", "Start cancelled: the Deadworks server is not installed."), Theme.Muted);
        return false;
    }

    bool AskDeadlockDir()
    {
        using var dialog = new FolderBrowserDialog { Description = L.T("Укажи папку Deadlock (…\\steamapps\\common\\Deadlock)", "Choose the Deadlock folder (…\\steamapps\\common\\Deadlock)"), UseDescriptionForTitle = true };
        while (dialog.ShowDialog(this) == DialogResult.OK)
        {
            if (SteamLocator.IsDeadlockDir(dialog.SelectedPath))
            {
                _settings.SetDeadlockDir(dialog.SelectedPath);
                _install.Reload();
                return true;
            }
            Dialog.Ask(this, L.T("Это не папка Deadlock", "This is not the Deadlock folder"), L.T("В ней нет файла game\\citadel\\gameinfo.gi.", "It has no game\\citadel\\gameinfo.gi file."), false, L.T("Выбрать другую", "Choose another"));
        }
        return false;
    }

    void OpenLink(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            SetStatus(L.T("Не получилось открыть ссылку: ", "Could not open the link: ") + url, Theme.Error);
        }
    }

    void StopServer()
    {
        _session.StopServer();
        SetStatus(L.T("Сервер выключен.", "Server stopped."), Theme.Muted);
        RefreshState();
    }

    void OnTick()
    {
        if (_busy) return;
        switch (_session.Tick())
        {
            case SessionEvent.GameClosedServerStopped:
                SetStatus(L.T("Игра закрыта, сервер выключен.", "The game is closed, the server is stopped."), Theme.Muted);
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                break;
            case SessionEvent.GameClosed:
                SetStatus(L.T("Игра закрыта. Сервер ещё работает.", "The game is closed. The server is still running."), Theme.Muted);
                break;
            case SessionEvent.ServerLost:
                SetStatus(L.T("Сервер закрылся.", "The server has closed."), Theme.Error);
                break;
        }
        RefreshState();
    }

    void RefreshState()
    {
        var server = _session.ServerRunning;
        _stop.Visible = server;
        _stop.Enabled = !_busy;
        _server.Text = server ? L.T("●  Сервер работает", "●  Server running") : L.T("●  Сервер выключен", "●  Server stopped");
        _server.ForeColor = server ? Theme.AccentHover : Theme.Muted;
        _version.Location = new Point(Theme.S(20), (server ? _stop.Bottom + Theme.S(6) : _server.Bottom) + Theme.S(2));

        _updateLink.Text = _selfRelease == null ? "" : L.T("Обновить до ", "Update to ") + _selfRelease.Tag;
        _updateLink.Shown = _selfRelease != null;
        _deadworksLink.Text = _deadworksRelease == null ? "" : (_install.DeadworksTag.Length > 0 ? L.T("Обновить Deadworks до ", "Update Deadworks to ") : L.T("Deadworks: поставить ", "Deadworks: install ")) + _deadworksRelease.Tag;
        _deadworksLink.Shown = _deadworksRelease != null;
        _clientLink.Shown = _settings.DeadlockFound && !GameInfoPatcher.BootstrapInstalled(_settings.DeadlockDir);
        _removeLink.Shown = _install.AnythingInstalled;
        _train.PlaceLinks();
        if (_train.Status.Length == 0) SetStatus(server ? L.T("Сервер уже работает.", "The server is already running.") : L.T("Сервер выключен. «Запустить» поднимет сервер и игру.", "The server is stopped. Start brings up the server and the game."), Theme.Muted);
    }

    void SetStatus(string text, Color color)
    {
        if (_train.Status != text) Log(text);
        _train.SetStatus(text, color);
    }

    void Log(string text)
    {
        LauncherLog.Line(_settings, text);
    }
}

sealed class TrainPage : PageBase
{
    readonly List<ModeCard> _cards = new();
    readonly TextLink[] _links;
    readonly Label _status = new() { UseMnemonic = false, ForeColor = Theme.Muted, Font = Ui.Text };

    public TrainPage(Action<TrainingMode> run, TextLink[] links) : base(L.T("Тренировки", "Trainings"))
    {
        _links = links;
        Subtitle(L.T("Настройки тренировки — в меню, которое откроется в игре", "Training options are in the menu that opens in the game"));
        foreach (var mode in TrainingMode.All)
        {
            var card = new ModeCard(mode, run);
            _cards.Add(card);
            Controls.Add(card);
        }
        Controls.Add(_status);
        Controls.AddRange(links);
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool CanRun
    {
        set
        {
            foreach (var card in _cards)
                if (card.Mode.Available) card.CanRun = value;
        }
    }

    public string Status => _status.Text;

    public void SetStatus(string text, Color color)
    {
        _status.ForeColor = color;
        _status.Text = text;
    }

    public void PlaceLinks()
    {
        var left = Pad;
        foreach (var link in _links)
        {
            if (!link.Shown) continue;
            link.Location = new Point(left, Height - Theme.S(30));
            left = link.Right + Theme.S(16);
        }
    }

    protected override void Place()
    {
        var top = Top1;
        foreach (var card in _cards)
        {
            card.SetBounds(Pad, top, Inner, card.Height);
            top = card.Bottom + Theme.S(10);
        }
        _status.SetBounds(Pad, top + Theme.S(6), Inner, Theme.S(44));
        PlaceLinks();
    }
}
