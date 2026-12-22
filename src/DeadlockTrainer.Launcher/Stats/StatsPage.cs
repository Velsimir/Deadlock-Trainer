using System.Drawing.Drawing2D;
using System.Text.Json;

namespace DeadlockTrainer.Launcher;

public sealed class StatsPage : PageBase
{
    static int TilesHeight => Theme.S(68);
    static int DeathsHeight => Theme.S(106);
    static int Gap => Theme.S(10);

    readonly LauncherSettings _settings;
    readonly FlatButton _refresh;
    readonly TilesView _tiles = new();
    readonly Label _lanesCaption = new() { UseMnemonic = false, Font = Ui.Caps, ForeColor = Theme.Muted, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    readonly DeathsPanel _deaths;
    readonly Label _intro = new() { UseMnemonic = false, Font = new Font("Segoe UI", 11f), ForeColor = Theme.Muted };
    readonly FlatButton _load;
    readonly List<LaneCard> _lanes = new();
    readonly ToolTip _tips = Ui.Tips();
    readonly CancellationTokenSource _cancel = new();
    readonly Picker _mode = new(L.T("Режим", "Mode"));
    readonly Picker _hero = new(L.T("Герой", "Hero"));
    readonly Label _none = new() { UseMnemonic = false, Font = new Font("Segoe UI", 11f), ForeColor = Theme.Muted, AutoSize = true };
    StatsReport? _full;
    StatsData? _data;
    StatsReport? _report;
    bool _busy;

    public StatsPage(LauncherSettings settings) : base(L.T("Статистика", "Statistics"))
    {
        _settings = settings;
        _refresh = Ui.Flat(L.T("Обновить", "Refresh"), Theme.Card, Theme.CardHover, Theme.Text, Ui.Small);
        _refresh.Width = _refresh.FitWidth;
        _refresh.Click += (_, _) => _ = RefreshAsync();
        _mode.Width = Theme.S(150);
        _mode.Changed += Render;
        _hero.Width = Theme.S(190);
        _hero.Changed += Render;
        _none.Text = L.T("По этому отбору матчей нет.", "No matches for this filter.");
        _deaths = new DeathsPanel(settings);
        _deaths.DetailsRequested += () => ShowSurvival(null);
        _intro.Text = L.T(
            "Здесь будут последние 50 матчей: винрейт, КДА, меткость, итоги по линиям и что тренировать.\n\nДанные берутся с сайта deadlock-api.com по номеру твоего Steam-аккаунта. Лаунчер отправляет туда только этот номер.",
            "Your last 50 matches will be here: win rate, KDA, accuracy, lane results and what to train.\n\nThe data comes from deadlock-api.com by your Steam account number. The launcher sends nothing else there.");
        _load = Ui.Flat(L.T("Загрузить статистику", "Load statistics"), Theme.Accent, Theme.AccentHover, Theme.Text, new Font("Segoe UI Semibold", 13f));
        _load.Size = new Size(Theme.S(280), Theme.S(48));
        _load.Click += (_, _) => _ = RefreshAsync();
        Controls.AddRange([_tiles, _lanesCaption, _hero, _mode, _refresh, _none, _deaths, _intro, _load]);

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

    public void LoadNames()
    {
        if (_full is { InCurrentLanguage: false } && !_busy) _ = NamesAsync();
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

    protected override void Place()
    {
        _tiles.SetBounds(Pad, Top1, Inner, TilesHeight);
        var row = _tiles.Bottom + Theme.S(12);
        var right = Pad + Inner;
        foreach (var control in new Control[] { _refresh, _mode, _hero })
        {
            right -= control.Width;
            control.Location = new Point(right, row);
            right -= Theme.S(8);
        }
        _lanesCaption.SetBounds(Pad, row, right - Pad, Theme.ControlHeight);
        _none.Location = new Point(Pad, row + Theme.S(48));
        _intro.SetBounds(Pad, Theme.S(76), Math.Min(Inner, Theme.S(620)), Theme.S(120));
        _load.Location = new Point(Pad, _intro.Bottom + Theme.S(12));

        var top = row + Theme.ControlHeight + Theme.S(10);
        var room = Height - top - Gap - DeathsHeight - Theme.S(18);
        var needed = _lanes.Count == 0 ? 0 : _lanes.Max(c => c.HeightFor(0));
        var stretch = _lanes.Count == 0 ? 0 : Math.Clamp((room - needed) / LaneCard.Bars, 0, Theme.S(18));
        var height = _lanes.Count == 0 ? 0 : _lanes.Max(c => c.HeightFor(stretch));
        var width = (Inner - Gap * 2) / 3;
        for (var i = 0; i < _lanes.Count; i++)
        {
            _lanes[i].Stretch = stretch;
            _lanes[i].SetBounds(Pad + (width + Gap) * i, top, i == 2 ? Inner - (width + Gap) * 2 : width, height);
        }
        _deaths.SetBounds(Pad, top + (_lanes.Count == 0 ? 0 : height + Gap), Inner, DeathsHeight);
    }

    void Load(StatsReport? full)
    {
        _full = full is { Matches: > 0 } ? full : null;
        _data = StatsData.Load(_settings, _full);
        if (_full is { InCurrentLanguage: false } && _data != null) _full = _data.Build(new MatchFilter());
        var all = L.T("все", "all");
        _mode.SetOptions([(all, "0"), (L.T("рейтинг", "ranked"), MatchFilter.Ranked.ToString()), (L.T("обычные", "unranked"), MatchFilter.Normal.ToString())], "0");
        _hero.SetOptions(new[] { (all, "0") }.Concat(_data?.Heroes() ?? []), "0");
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
            Subtitle("");
            return;
        }

        var updated = L.T("обновлено", "updated") + $" {_full.BuiltUtc.ToLocalTime():dd.MM HH:mm}";
        if (_report is not { Matches: > 0 } r)
        {
            Subtitle(L.T($"Отобрано 0 из {_full.Matches} · {updated}", $"0 of {_full.Matches} selected · {updated}"));
            return;
        }

        var note = r.Note.Length > 0 ? " · " + r.Note : "";
        var shown = filtered ? L.T($"Отобрано {r.Matches} из {_full.Matches}", $"{r.Matches} of {_full.Matches} selected") : L.T($"Последние {Ui.Matches(r.Matches)}", $"Last {Ui.Matches(r.Matches)}");
        Subtitle($"{shown} · {Day(r.FromUnix):dd.MM} – {Day(r.ToUnix):dd.MM} · {updated}{note}");
        _tiles.Display(r);
        _deaths.Display(r);
        _lanesCaption.Text = L.T($"ЛИНИИ · К {Ui.Clock(r.SnapshotSeconds)} НЕ ХУЖЕ СОПЕРНИКОВ, % МАТЧЕЙ", $"LANES · LEVEL OR AHEAD BY {Ui.Clock(r.SnapshotSeconds)}, % OF MATCHES");

        for (var i = 0; i < r.Lanes.Count && i < 3; i++)
        {
            var lane = r.Lanes[i];
            _lanes.Add(new LaneCard(lane, r.Advice.Where(a => a.Lane == lane.Lane).ToList(), _tips, Act));
        }
        Controls.AddRange(_lanes.ToArray<Control>());
        if (Width > 0) Place();
    }

    async Task NamesAsync()
    {
        _busy = true;
        _refresh.Enabled = false;
        try
        {
            Subtitle(L.T("Загружаю названия героев и предметов…", "Loading hero and item names…"), Theme.Gold);
            var rules = StatsRules.Load();
            await Task.Run(() => Catalog.LoadAsync(new DeadlockApi(rules.ApiBase), rules, _settings.DataDir, _cancel.Token));
            if (IsDisposed) return;
            Load(_full);
            if (_full is { InCurrentLanguage: false }) Subtitle(L.T("Названия не загружены: проверь интернет и нажми «Обновить».", "Names were not loaded: check the internet and press Refresh."), Theme.Error);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _busy = false;
            if (!IsDisposed) _refresh.Enabled = true;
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
            if (!IsDisposed) Subtitle(L.T("Не загружено: ", "Not loaded: ") + e.Message, Theme.Error);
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
            BeginInvoke(() => Subtitle(text, Theme.Gold));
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
            case AdviceKind.Farm:
                if (TrainingMode.Find(advice.Mode.Length > 0 ? advice.Mode : advice.Kind == AdviceKind.Farm ? "lane" : "aim") is { Available: true } mode) LaunchRequested?.Invoke(mode, advice.Location);
                break;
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
        Tile(g, 0, width, L.T("Винрейт", "Win rate"), $"{r.All.Percent:0}%", Of(r.All), Rate(r.All));
        Tile(g, width + gap, width, L.T("Рейтинг", "Ranked"), r.Ranked.Matches == 0 ? "—" : $"{r.Ranked.Percent:0}%", Of(r.Ranked), Rate(r.Ranked));
        Tile(g, (width + gap) * 2, width, L.T("Обычные", "Unranked"), r.Normal.Matches == 0 ? "—" : $"{r.Normal.Percent:0}%", Of(r.Normal), Rate(r.Normal));
        Tile(g, (width + gap) * 3, width, L.T("КДА", "KDA"), $"{r.Kda:0.00}", $"{r.Kills:0.0} / {r.Deaths:0.0} / {r.Assists:0.0}", Theme.Gold);
        Tile(g, (width + gap) * 4, width, L.T("Меткость по героям", "Hero accuracy"), r.HeroAccuracy > 0 ? $"{r.HeroAccuracy:0}%" : "—", L.T($"в голову {r.HeadshotShare:0}%", $"head {r.HeadshotShare:0}%"), Theme.Gold);
    }

    void Tile(Graphics g, int x, int width, string caption, string value, string note, Color color)
    {
        Blocks.Tile(g, new Rectangle(x, 0, width - 1, Height - 1), caption, value, note, color, ValueFont);
    }

    static string Of(WinRate rate)
    {
        return L.T($"{rate.Wins} из {rate.Matches}", $"{rate.Wins} of {rate.Matches}");
    }

    static Color Rate(WinRate rate)
    {
        return rate.Matches == 0 ? Theme.Muted : rate.Wins * 2 >= rate.Matches ? Theme.AccentHover : Theme.Error;
    }
}

sealed class LaneCard : Painted
{
    public const int Bars = 6;

    static readonly Font PercentFont = new("Segoe UI Semibold", 20f);

    static int Pad => Theme.S(16);
    static int BarsTop => Theme.S(66);
    static int TodoRow => Theme.S(32);
    static int TodoHead => Theme.S(28);

    readonly LaneReport _lane;
    readonly List<Advice> _advice;
    int _stretch;

    public LaneCard(LaneReport lane, List<Advice> advice, ToolTip tips, Action<Advice> act)
    {
        _lane = lane;
        _advice = advice;
        BackColor = Theme.Card;
        for (var i = 0; i < advice.Count; i++)
        {
            var item = advice[i];
            var button = item.Kind switch
            {
                AdviceKind.Aim or AdviceKind.Farm => Ui.Flat(L.T("Запустить", "Start"), Theme.Accent, Theme.AccentHover, Theme.Text, Ui.Strong),
                AdviceKind.Movement => Ui.Flat("Hyperline", Theme.Link, Theme.LinkHover, Theme.Text, Ui.Strong),
                _ => Ui.Flat(L.T("Что купить", "What to buy"), Theme.CardHover, Theme.Border, Theme.Text, Ui.Small),
            };
            button.Size = new Size(Theme.S(100), Theme.S(24));
            button.Tag = i;
            button.Click += (_, _) => act(item);
            tips.SetToolTip(button, string.Join("\n", item.Reasons));
            Controls.Add(button);
        }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int Stretch
    {
        get => _stretch;
        set
        {
            _stretch = value;
            PlaceButtons();
            Invalidate();
        }
    }

    int BarRow => Theme.S(18) + _stretch;

    int TodoTop => BarsTop + BarRow * Bars + Theme.S(10);

    int AdviceRow => Math.Max(TodoRow, (Height - TodoTop - TodoHead - Theme.S(8)) / Math.Max(1, _advice.Count));

    public int HeightFor(int stretch)
    {
        return BarsTop + (Theme.S(18) + stretch) * Bars + Theme.S(10) + TodoHead + TodoRow * Math.Max(1, _advice.Count) + Theme.S(8);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        PlaceButtons();
    }

    void PlaceButtons()
    {
        foreach (Control control in Controls)
            if (control.Tag is int index) control.Location = new Point(Width - Pad - control.Width, TodoTop + TodoHead + AdviceRow * index + (TodoRow - control.Height) / 2);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e, Theme.Back);
        var card = new Rectangle(0, 0, Width - 1, Height - 1);
        Ui.Card(g, card, Theme.Card);
        using (var top = new SolidBrush(Ui.LaneColor(_lane.Lane)))
        using (var clip = Ui.Round(card, Theme.Radius))
        {
            g.SetClip(clip);
            g.FillRectangle(top, 0, 0, Width, Theme.S(5));
            g.ResetClip();
        }

        var n = Math.Max(1, _lane.Matches);
        var win = 100.0 * _lane.Wins / n;
        var inner = Width - Pad * 2;
        TextRenderer.DrawText(g, _lane.Name, Ui.Heading, new Point(Pad - Theme.S(1), Theme.S(15)), Theme.Text, Ui.Raw);
        TextRenderer.DrawText(g, $"{win:0}%", PercentFont, new Rectangle(Pad, Theme.S(8), inner, Theme.S(40)), Ui.Grade(win >= 50 ? 60 : win >= 45 ? 45 : 0), Ui.Raw | TextFormatFlags.Right);
        TextRenderer.DrawText(g, Ui.Matches(_lane.Matches) + L.T(" · доля побед", " · win rate"), Ui.Small, new Point(Pad, Theme.S(42)), Theme.Muted, Ui.Raw);

        var rows = new[]
        {
            (L.T("Души", "Souls"), _lane.SoulsAhead),
            (L.T("Урон", "Damage"), _lane.DamageAhead),
            (L.T("Крипы", "Troopers"), _lane.CreepsAhead),
            (L.T("Денаи", "Denies"), _lane.DeniesAhead),
            (L.T("Смерти", "Deaths"), _lane.DeathsAhead),
            (L.T("Урон по тебе", "Damage taken"), _lane.DamageTakenAhead),
        };
        var label = Theme.S(94);
        var value = Theme.S(42);
        for (var i = 0; i < rows.Length; i++)
        {
            var y = BarsTop + BarRow * i;
            var percent = 100.0 * rows[i].Item2 / n;
            TextRenderer.DrawText(g, rows[i].Item1, Ui.Small, new Rectangle(Pad, y, label, BarRow), Theme.Text, Ui.Plain | TextFormatFlags.VerticalCenter);
            Ui.Bar(g, new Rectangle(Pad + label, y + (BarRow - Theme.S(9)) / 2, inner - label - value, Theme.S(9)), percent, Ui.Grade(percent), true);
            TextRenderer.DrawText(g, $"{percent:0}%", Ui.Strong, new Rectangle(Pad, y, inner, BarRow), Ui.Grade(percent), Ui.Raw | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }

        using (var line = new Pen(Theme.Border))
            g.DrawLine(line, Pad, TodoTop, Width - Pad, TodoTop);
        TextRenderer.DrawText(g, L.T("ТРЕНИРУЙ", "TRAIN"), Ui.Caps, new Point(Pad, TodoTop + Theme.S(9)), Theme.Muted, Ui.Raw);
        if (_advice.Count == 0)
        {
            TextRenderer.DrawText(g, L.T("Слабых мест не найдено", "No weak spots found"), Ui.Text, new Rectangle(Pad, TodoTop + TodoHead, inner, TodoRow), Theme.Muted, Ui.Plain | TextFormatFlags.VerticalCenter);
            return;
        }

        for (var i = 0; i < _advice.Count; i++)
        {
            var text = _advice[i].Kind switch
            {
                AdviceKind.Aim => L.T("Аим", "Aim"),
                AdviceKind.Farm => L.T("Денаи и добивание", "Last hits & denies"),
                AdviceKind.Movement => L.T("Мувмент", "Movement"),
                _ => L.T("Выживание", "Survival"),
            };
            var y = TodoTop + TodoHead + AdviceRow * i;
            TextRenderer.DrawText(g, text, Ui.Text, new Rectangle(Pad, y, inner - Theme.S(108), TodoRow), Theme.Text, Ui.Plain | TextFormatFlags.VerticalCenter);
            var lead = Theme.S(28);
            var room = AdviceRow - lead;
            if (room >= Theme.S(18) && _advice[i].Reasons.Count > 0)
                TextRenderer.DrawText(g, _advice[i].Reasons[0], Ui.Small, new Rectangle(Pad, y + lead, inner, room), Theme.Muted, Ui.Wrap | TextFormatFlags.EndEllipsis);
        }
    }
}

sealed class DeathsPanel : Painted
{
    static int Pad => Theme.S(16);
    static int Row => Theme.S(20);
    static int ContentTop => Theme.S(40);

    readonly LauncherSettings _settings;
    readonly FlatButton _more;
    StatsReport? _report;

    public DeathsPanel(LauncherSettings settings)
    {
        _settings = settings;
        BackColor = Theme.Card;
        _more = Ui.Flat(L.T("Подробнее", "Details"), Theme.CardHover, Theme.Border, Theme.Text, Ui.Small);
        _more.Size = new Size(Math.Max(Theme.S(96), _more.FitWidth), Theme.S(24));
        _more.Click += (_, _) => DetailsRequested?.Invoke();
        Controls.Add(_more);
    }

    public event Action? DetailsRequested;

    public void Display(StatsReport report)
    {
        _report = report;
        _more.Visible = report.DeathKinds.Count > 0;
        Invalidate();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        _more.Location = new Point(Width - _more.Width - Theme.S(12), Theme.S(9));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e, Theme.Back);
        Ui.Card(g, new Rectangle(0, 0, Width - 1, Height - 1), Theme.Card);
        if (_report is not { } r) return;

        var left = Theme.S(290) + (Width - Theme.S(832)) / 4;
        var label = Theme.S(160);
        var value = Theme.S(40);
        TextRenderer.DrawText(g, L.T("ОТ ЧЕГО УМИРАЮ", "WHAT KILLS ME"), Ui.Caps, new Point(Pad, Theme.S(13)), Theme.Muted, Ui.Raw);
        if (r.DeathKinds.Count == 0)
        {
            TextRenderer.DrawText(g, L.T("В загруженных матчах данных о смертях нет.", "No death data in the loaded matches."), Ui.Text, new Point(Pad, ContentTop), Theme.Muted, Ui.Raw);
            return;
        }

        for (var i = 0; i < r.DeathKinds.Count && i < 3; i++)
        {
            var kind = r.DeathKinds[i];
            var y = ContentTop - Theme.S(4) + Row * i;
            var name = char.ToUpperInvariant(kind.Title[0]) + kind.Title[1..];
            TextRenderer.DrawText(g, name, Ui.Small, new Rectangle(Pad, y, label, Row), Theme.Text, Ui.Plain | TextFormatFlags.VerticalCenter);
            Ui.Bar(g, new Rectangle(Pad + label, y + (Row - Theme.S(8)) / 2, left - label - value, Theme.S(8)), kind.Percent, Theme.Gold, false);
            TextRenderer.DrawText(g, $"{kind.Percent:0}%", Ui.Small, new Rectangle(Pad, y, left, Row), Theme.Gold, Ui.Raw | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }

        var x = Pad + left + Theme.S(32);
        var against = r.DeathItems.Count > 0 ? " · " + r.DeathItems[0].Against.ToUpperInvariant() : "";
        TextRenderer.DrawText(g, L.T("ЧТО ПОКУПАТЬ", "WHAT TO BUY") + against, Ui.Caps, new Rectangle(x, Theme.S(13), _more.Left - x - Theme.S(8), Theme.S(18)), Theme.Muted, Ui.Plain);
        var items = r.DeathItems.Where(i => i.Against == r.DeathItems[0].Against).Take(Width > Theme.S(1100) ? 3 : 2).ToList();
        if (items.Count == 0) return;
        var gap = Theme.S(18);
        var width = (Width - x - Pad - gap * (items.Count - 1)) / items.Count;
        for (var i = 0; i < items.Count; i++)
            ItemPainter.Draw(g, new Rectangle(x + (width + gap) * i, ContentTop + Theme.S(4), width, Theme.S(46)), items[i], Pictures.Item(_settings.DataDir, items[i].Class), true);
    }
}
