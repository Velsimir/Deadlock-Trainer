namespace DeadlockTrainer.Launcher;

public sealed class LauncherForm : Form
{
    static int ContentWidth => Theme.S(600);
    static int Margin24 => Theme.S(24);

    readonly LauncherSettings _settings;
    readonly TrainerSession _session;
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
            card.Click += (_, _) => Select(card.Mode);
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

        ClientSize = new Size(ContentWidth + Margin24 * 2, top + Theme.S(66 + 48) + Margin24);

        Select(_selected);
        RefreshState();
        _timer.Tick += (_, _) => OnTick();
        _timer.Start();
    }

    public void StartAutomatically(TrainingMode mode)
    {
        Select(mode);
        Shown += (_, _) => _ = LaunchAsync();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (e.CloseReason == CloseReason.UserClosing && _session.ServerRunning)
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
            SetStatus($"{how} Выбери героя — меню «{_selected.Title}» откроется само. Сервер выключится после выхода из игры.", Theme.Gold);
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
        try
        {
            Directory.CreateDirectory(_settings.LogDir);
            File.AppendAllText(Path.Combine(_settings.LogDir, "launcher.log"), $"{DateTime.Now:HH:mm:ss.fff} {text}{Environment.NewLine}");
        }
        catch (IOException)
        {
        }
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
