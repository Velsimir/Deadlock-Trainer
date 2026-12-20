namespace DeadlockTrainer.Launcher;

public sealed class LauncherForm : Form
{
    static int ContentWidth => Theme.S(600);
    static int Margin24 => Theme.S(24);

    const string DeadworksSite = "https://deadworks.net";
    const string ChatHint = "/drill aim";

    readonly LauncherSettings _settings;
    readonly TrainerSession _session;
    readonly GameInstall _install;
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
    readonly Button _launch = new();
    readonly Button _stop = new();
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 2000 };
    readonly CancellationTokenSource _cancel = new();
    TrainingMode _selected = TrainingMode.All[0];
    bool _busy;

    public LauncherForm(LauncherSettings settings)
    {
        _settings = settings;
        _session = new TrainerSession(settings);
        _install = new GameInstall(settings);
        _session.GameInfoPatched += _install.MarkGameInfoPatched;

        Text = "Deadlock Trainer";
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        Font = new Font("Segoe UI", 10f);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.None;

        var title = new Label
        {
            Text = "DEADLOCK TRAINER",
            Font = new Font("Segoe UI Semibold", 20f),
            ForeColor = Theme.Gold,
            AutoSize = true,
            Location = new Point(Margin24 - Theme.S(4), Theme.S(16)),
        };
        var subtitle = new Label
        {
            Text = "Выбери режим тренировки. Остальное настраивается уже в игре.",
            ForeColor = Theme.Muted,
            AutoSize = true,
            Location = new Point(Margin24, Theme.S(66)),
        };
        Controls.Add(title);
        Controls.Add(subtitle);

        var top = Theme.S(104);
        foreach (var mode in TrainingMode.All)
        {
            var card = new ModeCard(mode) { Location = new Point(Margin24, top), Width = ContentWidth };
            card.Click += (_, _) =>
            {
                if (card.Mode.Link != null) OpenLink(card.Mode.Link);
                else Select(card.Mode);
            };
            card.DoubleClick += (_, _) =>
            {
                Select(card.Mode);
                if (card.Mode.Available) _ = LaunchAsync();
            };
            _cards.Add(card);
            Controls.Add(card);
            top += card.Height + Theme.S(8);
        }

        _status.Location = new Point(Margin24, top + Theme.S(8));
        _status.Size = new Size(ContentWidth, Theme.S(48));
        _status.ForeColor = Theme.Muted;
        Controls.Add(_status);

        StyleButton(_launch, "Запустить", Theme.Accent, Theme.AccentHover);
        _launch.Font = new Font("Segoe UI Semibold", 13f);
        _launch.Size = new Size(Theme.S(240), Theme.S(48));
        _launch.Location = new Point(Margin24 + ContentWidth - _launch.Width, top + Theme.S(66));
        _launch.Click += (_, _) => _ = LaunchAsync();
        Controls.Add(_launch);

        StyleButton(_stop, "Выключить сервер", Theme.Card, Theme.CardHover);
        _stop.Size = new Size(Theme.S(200), Theme.S(48));
        _stop.Location = new Point(Margin24, top + Theme.S(66));
        _stop.Click += (_, _) => StopServer();
        Controls.Add(_stop);

        _footer.Location = new Point(Margin24 - Theme.S(3), top + Theme.S(66 + 48 + 14));
        _footer.Size = new Size(ContentWidth + Theme.S(6), Theme.S(24));
        _footer.WrapContents = false;
        _footer.Controls.Add(new Label { Text = SelfUpdate.CurrentText, ForeColor = Theme.Border, AutoSize = true, Margin = new Padding(0, 0, Theme.S(14), 0) });
        AddFooterLink(_updateLink, Theme.Gold, () => _ = UpdateSelfAsync());
        AddFooterLink(_deadworksLink, Theme.Gold, () => _ = UpdateDeadworksAsync());
        AddFooterLink(_clientLink, Theme.Muted, () => OpenLink(DeadworksSite));
        AddFooterLink(_removeLink, Theme.Muted, () => RemoveFromGame());
        _clientLink.Text = "Меню в игре: нужен клиент Deadworks";
        _removeLink.Text = "Удалить из игры";
        Controls.Add(_footer);

        ClientSize = new Size(ContentWidth + Margin24 * 2, top + Theme.S(66 + 48 + 14 + 24) + Theme.S(14));

        Select(_selected);
        RefreshState();
        _timer.Tick += (_, _) => OnTick();
        _timer.Start();
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Offline { get; set; }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!Offline && _settings.CheckUpdates) _ = CheckUpdatesAsync();
    }

    public void StartAutomatically(TrainingMode mode)
    {
        Select(mode);
        Shown += (_, _) => _ = LaunchAsync();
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
        base.OnFormClosing(e);
    }

    void Select(TrainingMode mode)
    {
        if (!mode.Available || _busy) return;
        _selected = mode;
        foreach (var card in _cards) card.Selected = card.Mode == mode;
    }

    async Task LaunchAsync()
    {
        if (_busy) return;
        _busy = true;
        _launch.Enabled = false;
        try
        {
            if (!_settings.DeadlockFound && !AskDeadlockDir())
            {
                SetStatus("Не указана папка Deadlock. Игра должна быть установлена в Steam.", Theme.Error);
                return;
            }

            await _install.PrepareAsync(ConfirmDeadworks, text => SetStatus(text, Theme.Muted), _cancel.Token);

            var result = await _session.StartAsync(_selected, false, text => SetStatus(text, Theme.Muted), _cancel.Token);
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
                    await _session.RestartGameAsync(_selected, text => SetStatus(text, Theme.Muted), _cancel.Token);
                    result = LaunchResult.GameStarted;
                }
                else
                {
                    result = await _session.StartAsync(_selected, true, text => SetStatus(text, Theme.Muted), _cancel.Token);
                }
            }

            if (result == LaunchResult.ConsoleFailed)
            {
                Activate();
                var answer = MessageBox.Show(this, "Не получилось зайти на сервер через консоль открытой игры.\n\nПерезапустить Deadlock сразу с заходом на сервер? Это около 30 секунд.", "Deadlock Trainer", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes)
                {
                    Clipboard.SetText(_settings.ConnectCommand);
                    SetStatus($"Зайди вручную: открой консоль игры и вставь {_settings.ConnectCommand} (скопировано). Меню «{_selected.Title}» откроется само.", Theme.Gold);
                    return;
                }

                await _session.RestartGameAsync(_selected, text => SetStatus(text, Theme.Muted), _cancel.Token);
                result = LaunchResult.GameStarted;
            }

            var how = result switch
            {
                LaunchResult.JoinedThroughConsole => "Зашёл на сервер через консоль игры.",
                LaunchResult.AlreadyOnServer => "Ты уже на сервере.",
                _ => "Deadlock запускается и заходит на сервер.",
            };
            var next = GameInfoPatcher.BootstrapInstalled(_settings.DeadlockDir)
                ? $"Выбери героя — меню «{_selected.Title}» откроется само."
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
        _stop.Enabled = server && !_busy;
        _launch.Enabled = !_busy;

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

    static void StyleButton(Button button, string text, Color back, Color hover)
    {
        button.Text = text;
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = hover;
        button.FlatAppearance.MouseDownBackColor = back;
        button.BackColor = back;
        button.ForeColor = Theme.Text;
        button.Cursor = Cursors.Hand;
        button.UseVisualStyleBackColor = false;
    }
}
