using System.Drawing.Drawing2D;
using System.Text.Json;

namespace DeadlockTrainer.Launcher;

public sealed class StatsPage : Control
{
    const string Intro = "Здесь будут последние 50 матчей: винрейт, КДА, меткость, итоги по линиям и что тренировать.\n\nДанные берутся с сайта deadlock-api.com по номеру твоего Steam-аккаунта. Лаунчер отправляет туда только этот номер.";

    readonly LauncherSettings _settings;
    readonly int _inner;
    readonly Label _title = new();
    readonly Label _subtitle = new();
    readonly Button _refresh;
    readonly TilesView _tiles = new();
    readonly Label _lanesCaption = new();
    readonly DeathsPanel _deaths;
    readonly Label _intro = new();
    readonly Button _load;
    readonly List<LaneCard> _lanes = new();
    readonly ToolTip _tips = new() { AutoPopDelay = 20000, InitialDelay = 300 };
    readonly CancellationTokenSource _cancel = new();
    readonly Picker _mode = new("Режим");
    readonly Picker _hero = new("Герой");
    readonly Label _none = new();
    StatsReport? _full;
    StatsData? _data;
    StatsReport? _report;
    bool _busy;

    public StatsPage(LauncherSettings settings, Size size, int padding)
    {
        _settings = settings;
        Size = size;
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        _inner = size.Width - padding * 2;

        _title.Text = "Статистика";
        _title.Font = Ui.Title;
        _title.AutoSize = true;
        _title.Location = new Point(padding - Theme.S(4), Theme.S(14));
        Controls.Add(_title);

        _refresh = Ui.Flat("Обновить", Theme.Card, Theme.CardHover, Theme.Text);
        _refresh.Size = new Size(Theme.S(120), Theme.S(34));
        _refresh.Location = new Point(padding + _inner - _refresh.Width, Theme.S(20));
        _refresh.Click += (_, _) => _ = RefreshAsync();
        Controls.Add(_refresh);

        _subtitle.ForeColor = Theme.Muted;
        _subtitle.Font = Ui.Text;
        _subtitle.TextAlign = ContentAlignment.MiddleLeft;
        _subtitle.AutoEllipsis = true;
        _subtitle.Location = new Point(padding + Theme.S(190), Theme.S(22));
        _subtitle.Size = new Size(_inner - Theme.S(190) - _refresh.Width - Theme.S(12), Theme.S(30));
        Controls.Add(_subtitle);

        _tiles.Location = new Point(padding, Theme.S(66));
        _tiles.Size = new Size(_inner, Theme.S(68));
        Controls.Add(_tiles);

        _lanesCaption.Font = Ui.Caps;
        _lanesCaption.ForeColor = Theme.Muted;
        _lanesCaption.AutoSize = true;
        _lanesCaption.Location = new Point(padding, Theme.S(146));
        Controls.Add(_lanesCaption);

        _mode.Size = new Size(Theme.S(150), Theme.S(24));
        _mode.Location = new Point(padding + _inner - _mode.Width, Theme.S(140));
        _mode.Changed += Render;
        Controls.Add(_mode);
        _hero.Size = new Size(Theme.S(200), Theme.S(24));
        _hero.Location = new Point(_mode.Left - _hero.Width - Theme.S(8), Theme.S(140));
        _hero.Changed += Render;
        Controls.Add(_hero);

        _none.Text = "По этому отбору матчей нет.";
        _none.Font = new Font("Segoe UI", 11f);
        _none.ForeColor = Theme.Muted;
        _none.AutoSize = true;
        _none.Location = new Point(padding, Theme.S(190));
        Controls.Add(_none);

        _deaths = new DeathsPanel(settings) { Location = new Point(padding, Theme.S(518)), Size = new Size(_inner, Theme.S(78)) };
        _deaths.DetailsRequested += () => ShowSurvival(null);
        Controls.Add(_deaths);

        _intro.Text = Intro;
        _intro.Font = new Font("Segoe UI", 11f);
        _intro.ForeColor = Theme.Muted;
        _intro.Location = new Point(padding, Theme.S(90));
        _intro.Size = new Size(Math.Min(_inner, Theme.S(620)), Theme.S(120));
        Controls.Add(_intro);

        _load = Ui.Flat("Загрузить статистику", Theme.Accent, Theme.AccentHover, Theme.Text, new Font("Segoe UI Semibold", 13f));
        _load.Size = new Size(Theme.S(280), Theme.S(48));
        _load.Location = new Point(padding, Theme.S(220));
        _load.Click += (_, _) => _ = RefreshAsync();
        Controls.Add(_load);

        Load(StatsService.ReadReport(settings.DataDir));
    }

    public event Action<TrainingMode, string>? LaunchRequested;

    public event Action? ReportChanged;

    public StatsReport? Full => _full;

    public StatsData? Data => _data;

    public int WeakLanes => _full == null ? 0 : _full.Advice.Select(a => a.Lane).Distinct().Count();

    public void AutoRefresh()
    {
        if (_full == null || _busy || !_settings.AutoRefreshStats) return;
        var hours = (_data?.Rules ?? StatsRules.Load()).AutoRefreshHours;
        if (_data == null || hours > 0 && DateTime.UtcNow - _full.BuiltUtc > TimeSpan.FromHours(hours)) _ = RefreshAsync();
    }

    public void ApplyFilter(MatchFilter filter)
    {
        _hero.Value = filter.HeroId.ToString();
        _mode.Value = filter.Mode.ToString();
        Render();
    }

    public void Cancel()
    {
        _cancel.Cancel();
    }

    public void ShowSurvival(Advice? advice)
    {
        if (_report == null) return;
        using var form = advice == null ? SurvivalForm.Overall(_settings, _report) : SurvivalForm.ForLane(_settings, advice, _report.SnapshotSeconds);
        form.ShowDialog(FindForm());
    }

    void Load(StatsReport? full)
    {
        _full = full is { Matches: > 0 } ? full : null;
        _data = StatsData.Load(_settings, _full);
        _mode.SetOptions([("все", "0"), ("рейтинг", MatchFilter.Ranked.ToString()), ("обычные", MatchFilter.Normal.ToString())], "0");
        _hero.SetOptions(new[] { ("все", "0") }.Concat(_data?.Heroes() ?? []), "0");
        Render();
        ReportChanged?.Invoke();
    }

    void Render()
    {
        var filter = new MatchFilter(HeroId: _hero.Number, Mode: _mode.Number);
        var filtered = _data != null && !filter.IsEmpty;
        _report = filtered ? _data!.Build(filter) : _full;
        var has = _report is { Matches: > 0 };
        foreach (var lane in _lanes)
        {
            Controls.Remove(lane);
            lane.Dispose();
        }
        _lanes.Clear();

        _refresh.Visible = _full != null;
        _tiles.Visible = has;
        _lanesCaption.Visible = has;
        _deaths.Visible = has;
        _mode.Visible = _data != null;
        _hero.Visible = _data != null;
        _none.Visible = _full != null && !has;
        _intro.Visible = _full == null;
        _load.Visible = _full == null;
        if (_full == null)
        {
            _subtitle.Text = "";
            return;
        }

        var updated = $"обновлено {_full.BuiltUtc.ToLocalTime():dd.MM HH:mm}";
        if (_report is not { Matches: > 0 } r)
        {
            SetStatus($"Отобрано 0 из {_full.Matches} · {updated}", Theme.Muted);
            return;
        }

        var note = r.Note.Length > 0 ? " · " + r.Note : "";
        var shown = filtered ? $"Отобрано {r.Matches} из {_full.Matches}" : $"Последние {Ui.Matches(r.Matches)}";
        SetStatus($"{shown} · {Day(r.FromUnix):dd.MM} – {Day(r.ToUnix):dd.MM} · {updated}{note}", Theme.Muted);
        _tiles.Display(r);
        _deaths.Display(r);
        _lanesCaption.Text = $"ЛИНИИ · ДОЛЯ МАТЧЕЙ, ГДЕ К {Ui.Clock(r.SnapshotSeconds)} ТЫ НЕ ХУЖЕ СОПЕРНИКОВ";

        var gap = Theme.S(10);
        var width = (_inner - gap * 2) / 3;
        for (var i = 0; i < r.Lanes.Count && i < 3; i++)
        {
            var lane = r.Lanes[i];
            var card = new LaneCard(lane, r.Advice.Where(a => a.Lane == lane.Lane).ToList(), _tips, Act)
            {
                Location = new Point(_tiles.Left + (width + gap) * i, Theme.S(170)),
                Size = new Size(width, Theme.S(338)),
            };
            _lanes.Add(card);
            Controls.Add(card);
        }
    }

    async Task RefreshAsync()
    {
        if (_busy) return;
        _busy = true;
        _refresh.Enabled = false;
        _load.Enabled = false;
        try
        {
            var report = await Task.Run(() => StatsService.RunAsync(_settings, StatsRules.Load(), Progress, _cancel.Token));
            LauncherLog.Line(_settings, $"Статистика обновлена: матчей {report.Matches}, с подробностями {report.Detailed}, советов {report.Advice.Count}.");
            if (!IsDisposed) Load(report);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception e) when (e is HttpRequestException or InvalidOperationException or JsonException or IOException or RateLimitException or UnauthorizedAccessException)
        {
            LauncherLog.Line(_settings, "Статистика не загружена: " + e.Message);
            if (!IsDisposed) SetStatus("Не загружено: " + e.Message, Theme.Error);
        }
        finally
        {
            _busy = false;
            if (!IsDisposed)
            {
                _refresh.Enabled = true;
                _load.Enabled = true;
            }
        }
    }

    void Progress(string text)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            BeginInvoke(() => SetStatus(text, Theme.Gold));
        }
        catch (InvalidOperationException)
        {
        }
    }

    void Act(Advice advice)
    {
        switch (advice.Kind)
        {
            case AdviceKind.Movement:
                if (advice.Link.Length > 0) Ui.Open(advice.Link);
                break;
            case AdviceKind.Survival:
                ShowSurvival(advice);
                break;
            case AdviceKind.Aim:
                if (TrainingMode.Find(advice.Mode) is { Available: true } mode) LaunchRequested?.Invoke(mode, advice.Location);
                break;
        }
    }

    void SetStatus(string text, Color color)
    {
        _subtitle.ForeColor = color;
        _subtitle.Text = text;
        _subtitle.Visible = true;
        if (_full == null && color != Theme.Muted)
        {
            _subtitle.Location = new Point(_load.Left, _load.Bottom + Theme.S(12));
            _subtitle.Width = _inner;
        }
        else
        {
            _subtitle.Location = new Point(_tiles.Left + Theme.S(190), Theme.S(22));
            _subtitle.Width = _inner - Theme.S(190) - _refresh.Width - Theme.S(12);
        }
    }

    static DateTime Day(long unix)
    {
        return DateTimeOffset.FromUnixTimeSeconds(unix).LocalDateTime;
    }
}

sealed class TilesView : Control
{
    static readonly Font ValueFont = new("Segoe UI Semibold", 17f);

    StatsReport? _report;

    public TilesView()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
    }

    public void Display(StatsReport report)
    {
        _report = report;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Back);
        if (_report is not { } r) return;

        var gap = Theme.S(10);
        var width = (Width - gap * 4) / 5;
        Tile(g, 0, width, "Винрейт", $"{r.All.Percent:0}%", $"{r.All.Wins} из {r.All.Matches}", Rate(r.All));
        Tile(g, width + gap, width, "Рейтинг", r.Ranked.Matches == 0 ? "—" : $"{r.Ranked.Percent:0}%", $"{r.Ranked.Wins} из {r.Ranked.Matches}", Rate(r.Ranked));
        Tile(g, (width + gap) * 2, width, "Обычные", r.Normal.Matches == 0 ? "—" : $"{r.Normal.Percent:0}%", $"{r.Normal.Wins} из {r.Normal.Matches}", Rate(r.Normal));
        Tile(g, (width + gap) * 3, width, "КДА", $"{r.Kda:0.00}", $"{r.Kills:0.0} / {r.Deaths:0.0} / {r.Assists:0.0}", Theme.Gold);
        Tile(g, (width + gap) * 4, width, "Меткость по героям", r.HeroAccuracy > 0 ? $"{r.HeroAccuracy:0}%" : "—", $"в голову {r.HeadshotShare:0}%", Theme.Gold);
    }

    void Tile(Graphics g, int x, int width, string caption, string value, string note, Color color)
    {
        Blocks.Tile(g, new Rectangle(x, 0, width - 1, Height - 1), caption, value, note, color, ValueFont);
    }

    static Color Rate(WinRate rate)
    {
        return rate.Matches == 0 ? Theme.Muted : rate.Wins * 2 >= rate.Matches ? Theme.AccentHover : Theme.Error;
    }
}

sealed class LaneCard : Control
{
    static readonly Font PercentFont = new("Segoe UI Semibold", 20f);
    static readonly string[] Names = ["Души", "Урон", "Крипы", "Денаи", "Смерти", "Урон по тебе"];

    static int Pad => Theme.S(16);
    static int BarsTop => Theme.S(66);
    static int BarRow => Theme.S(19);
    static int TodoTop => BarsTop + BarRow * 6 + Theme.S(12);
    static int TodoRow => Theme.S(27);

    readonly LaneReport _lane;
    readonly List<Advice> _advice;

    public LaneCard(LaneReport lane, List<Advice> advice, ToolTip tips, Action<Advice> act)
    {
        _lane = lane;
        _advice = advice;
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);

        SizeChanged += (_, _) => Place();
        for (var i = 0; i < advice.Count; i++)
        {
            var item = advice[i];
            var button = item.Kind switch
            {
                AdviceKind.Aim => Ui.Flat("Запустить", Theme.Accent, Theme.AccentHover, Theme.Text, Ui.Strong),
                AdviceKind.Movement => Ui.Flat("Hyperline", Theme.Link, Theme.Border, Theme.Text, Ui.Strong),
                AdviceKind.Survival => Ui.Flat("Что купить", Theme.CardHover, Theme.Border, Theme.Text, Ui.Small),
                _ => Ui.Flat("скоро", Theme.CardDisabled, Theme.CardDisabled, Theme.Muted, Ui.Small),
            };
            button.Size = new Size(Theme.S(96), Theme.S(23));
            button.Tag = i;
            if (item.Kind == AdviceKind.Farm) button.Cursor = Cursors.Default;
            else button.Click += (_, _) => act(item);
            tips.SetToolTip(button, string.Join("\n", item.Reasons.Concat(item.Kind == AdviceKind.Farm ? item.Details : [])));
            Controls.Add(button);
        }
    }

    void Place()
    {
        foreach (Control control in Controls)
            if (control.Tag is int index) control.Location = new Point(Width - Pad - control.Width, TodoTop + Theme.S(24) + TodoRow * index + Theme.S(1));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Back);
        Ui.Card(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.Card);
        using (var top = new SolidBrush(Ui.LaneColor(_lane.Lane)))
        using (var clip = Ui.Round(new Rectangle(0, 0, Width - 1, Height - 1), Theme.S(6)))
        {
            g.SetClip(clip);
            g.FillRectangle(top, 0, 0, Width, Theme.S(5));
            g.ResetClip();
        }

        var n = Math.Max(1, _lane.Matches);
        var win = 100.0 * _lane.Wins / n;
        var inner = Width - Pad * 2;
        TextRenderer.DrawText(g, _lane.Name, Ui.Heading, new Point(Pad - Theme.S(1), Theme.S(15)), Theme.Text, TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, $"{win:0}%", PercentFont, new Rectangle(Pad, Theme.S(8), inner, Theme.S(40)), Ui.Grade(win >= 50 ? 60 : win >= 45 ? 45 : 0), TextFormatFlags.NoPadding | TextFormatFlags.Right);
        TextRenderer.DrawText(g, $"{Ui.Matches(_lane.Matches)} · доля побед", Ui.Small, new Point(Pad, Theme.S(42)), Theme.Muted, TextFormatFlags.NoPadding);

        var counts = new[] { _lane.SoulsAhead, _lane.DamageAhead, _lane.CreepsAhead, _lane.DeniesAhead, _lane.DeathsAhead, _lane.DamageTakenAhead };
        var label = Theme.S(94);
        var value = Theme.S(42);
        for (var i = 0; i < counts.Length; i++)
        {
            var y = BarsTop + BarRow * i;
            var percent = 100.0 * counts[i] / n;
            TextRenderer.DrawText(g, Names[i], Ui.Small, new Rectangle(Pad, y, label, BarRow), Theme.Text, Ui.Plain | TextFormatFlags.VerticalCenter);
            Ui.Bar(g, new Rectangle(Pad + label, y + (BarRow - Theme.S(9)) / 2, inner - label - value, Theme.S(9)), percent, Ui.Grade(percent), true);
            TextRenderer.DrawText(g, $"{percent:0}%", Ui.Strong, new Rectangle(Pad, y, inner, BarRow), Ui.Grade(percent), TextFormatFlags.NoPadding | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }

        using (var line = new Pen(Theme.Border))
            g.DrawLine(line, Pad, TodoTop, Width - Pad, TodoTop);
        TextRenderer.DrawText(g, "ТРЕНИРУЙ", Ui.Caps, new Point(Pad, TodoTop + Theme.S(7)), Theme.Muted, TextFormatFlags.NoPadding);
        if (_advice.Count == 0)
        {
            TextRenderer.DrawText(g, "Слабых мест не найдено", Ui.Text, new Point(Pad, TodoTop + Theme.S(28)), Theme.Muted, TextFormatFlags.NoPadding);
            return;
        }

        for (var i = 0; i < _advice.Count; i++)
        {
            var text = _advice[i].Kind switch
            {
                AdviceKind.Aim => "Аим",
                AdviceKind.Farm => "Денаи и добивание",
                AdviceKind.Movement => "Мувмент",
                _ => "Выживание",
            };
            TextRenderer.DrawText(g, text, Ui.Text, new Rectangle(Pad, TodoTop + Theme.S(24) + TodoRow * i, inner - Theme.S(104), TodoRow), Theme.Text, Ui.Plain | TextFormatFlags.VerticalCenter);
        }
    }
}

sealed class DeathsPanel : Control
{
    readonly LauncherSettings _settings;
    readonly Button _more;
    StatsReport? _report;

    public DeathsPanel(LauncherSettings settings)
    {
        _settings = settings;
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
        _more = Ui.Flat("Подробнее", Theme.CardHover, Theme.Border, Theme.Text, Ui.Small);
        _more.Size = new Size(Theme.S(96), Theme.S(23));
        _more.Click += (_, _) => DetailsRequested?.Invoke();
        Controls.Add(_more);
    }

    public event Action? DetailsRequested;

    public void Display(StatsReport report)
    {
        _report = report;
        _more.Location = new Point(Width - _more.Width - Theme.S(14), Theme.S(8));
        _more.Visible = report.DeathKinds.Count > 0;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Back);
        Ui.Card(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.Card);
        if (_report is not { } r) return;

        var pad = Theme.S(16);
        var left = Theme.S(310);
        var label = Theme.S(156);
        TextRenderer.DrawText(g, "ОТ ЧЕГО УМИРАЮ", Ui.Caps, new Point(pad, Theme.S(8)), Theme.Muted, TextFormatFlags.NoPadding);
        if (r.DeathKinds.Count == 0)
        {
            TextRenderer.DrawText(g, "В загруженных матчах данных о смертях нет.", Ui.Text, new Point(pad, Theme.S(30)), Theme.Muted, TextFormatFlags.NoPadding);
            return;
        }

        var row = Theme.S(15);
        for (var i = 0; i < r.DeathKinds.Count && i < 3; i++)
        {
            var kind = r.DeathKinds[i];
            var y = Theme.S(27) + row * i;
            var name = char.ToUpperInvariant(kind.Title[0]) + kind.Title[1..];
            TextRenderer.DrawText(g, name, Ui.Small, new Rectangle(pad, y, label, row), Theme.Text, Ui.Plain | TextFormatFlags.VerticalCenter);
            Ui.Bar(g, new Rectangle(pad + label, y + (row - Theme.S(7)) / 2, left - label - Theme.S(40), Theme.S(7)), kind.Percent, Theme.Gold, false);
            TextRenderer.DrawText(g, $"{kind.Percent:0}%", Ui.Small, new Rectangle(pad, y, left, row), Theme.Gold, TextFormatFlags.NoPadding | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }

        var x = pad + left + Theme.S(26);
        var against = r.DeathItems.Count > 0 ? r.DeathItems[0].Against.ToUpperInvariant() : "";
        TextRenderer.DrawText(g, against.Length > 0 ? "ЧТО ПОКУПАТЬ · " + against : "ЧТО ПОКУПАТЬ", Ui.Caps, new Point(x, Theme.S(8)), Theme.Muted, TextFormatFlags.NoPadding);
        var items = r.DeathItems.Where(i => r.DeathItems.Count == 0 || i.Against == r.DeathItems[0].Against).Take(2).ToList();
        if (items.Count == 0) return;
        var gap = Theme.S(14);
        var width = (Width - x - pad - gap * (items.Count - 1)) / items.Count;
        for (var i = 0; i < items.Count; i++)
            ItemPainter.Draw(g, new Rectangle(x + (width + gap) * i, Theme.S(28), width, Theme.S(44)), items[i], Pictures.Item(_settings.DataDir, items[i].Class), true);
    }
}
