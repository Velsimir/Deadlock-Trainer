using System.Drawing.Drawing2D;
using System.Text.Json;

namespace DeadlockTrainer.Launcher;

public sealed class StatsPage : PageBase
{
    const int RetryMinutes = 15;

    static int DeathsHeight => Theme.S(92);
    static int Raise => Theme.S(6);
    static int StampRoom => Theme.S(24);
    static int Gap => Theme.S(10);

    readonly LauncherSettings _settings;
    readonly FlatButton _refresh;
    readonly TilesView _tiles = new();
    readonly BoardLabel _lanesCaption = new(Ui.Caps, Theme.Light, false);
    readonly DeathsPanel _deaths;
    readonly IntroSheet _intro;
    readonly List<LaneCard> _lanes = new();
    readonly ToolTip _tips = Ui.Tips();
    readonly CancellationTokenSource _cancel = new();
    readonly Picker _mode = new(L.T("Режим", "Mode"));
    readonly Picker _hero = new(L.T("Герой", "Hero"));
    readonly BoardLabel _none = new(Fonts.Large, Theme.Light, false);
    StatsReport? _full;
    StatsData? _data;
    StatsReport? _report;
    bool _busy;
    DateTime _nextTryUtc;

    public StatsPage(LauncherSettings settings) : base(L.T("Дело: статистика", "Case: statistics"), "page-stats")
    {
        _settings = settings;
        _refresh = Ui.Flat(L.T("Обновить", "Refresh"), Theme.Card, Theme.CardHover, Theme.Text, Ui.SmallButton);
        _refresh.Width = _refresh.FitWidth;
        _refresh.Click += (_, _) => _ = RefreshAsync();
        _tips.SetToolTip(_refresh, L.T(
            "Матчи берутся с deadlock-api.com. Прямо из Steam сайт получает историю только тех, у кого в друзьях его бот; остальные матчи появляются там не сразу и не все.\nПока лаунчер открыт и игра закрыта, статистика проверяется сама.",
            "Matches come from deadlock-api.com. It reads the history straight from Steam only for players who added its bot as a friend; other matches appear there later, and not all of them.\nWhile the launcher is open and the game is closed, statistics are checked automatically."));
        _mode.Width = Theme.S(150);
        _mode.Changed += Render;
        _hero.Width = Theme.S(190);
        _hero.Changed += Render;
        _none.Text = L.T("По этому отбору матчей нет.", "No matches for this filter.");
        _deaths = new DeathsPanel(settings);
        _deaths.DetailsRequested += () => ShowSurvival(null);
        _intro = new IntroSheet(L.T(
            "Здесь будут последние 50 матчей: винрейт, КДА, меткость, итоги по линиям и что тренировать.\n\nДанные берутся с сайта deadlock-api.com по номеру твоего Steam-аккаунта. Лаунчер отправляет туда только этот номер.",
            "Your last 50 matches will be here: win rate, KDA, accuracy, lane results and what to train.\n\nThe data comes from deadlock-api.com by your Steam account number. The launcher sends nothing else there."), L.T("Загрузить статистику", "Load statistics"));
        _intro.Load.Click += (_, _) => _ = RefreshAsync();
        Controls.AddRange([_tiles, _lanesCaption, _hero, _mode, _refresh, _none, _deaths, _intro]);

        Load(StatsService.ReadReport(settings.DataDir));
    }

    public event Action<TrainingMode, string>? LaunchRequested;

    public event Action? ReportChanged;

    public StatsReport? Full => _full;

    public StatsData? Data => _data;

    public int WeakLanes => _full == null ? 0 : _full.Advice.Select(a => a.Lane).Distinct().Count();

    public void AutoRefresh()
    {
        if (_full == null || _busy || !_settings.AutoRefreshStats || DateTime.UtcNow < _nextTryUtc) return;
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
        _tiles.Bounds = Blocks.RowBounds(Pad, Top1, Inner);
        var row = Top1 + Blocks.TileHeight + Theme.S(14);
        var right = Pad + Inner;
        foreach (var control in new Control[] { _refresh, _mode, _hero })
        {
            right -= control.Width;
            control.Location = new Point(right, row);
            right -= Theme.S(8);
        }
        _lanesCaption.SetBounds(Pad, row, right - Pad, Theme.ControlHeight);
        _none.SetBounds(Pad, row + Theme.S(48), Inner, Theme.S(28));
        _intro.SetBounds(Pad, Top1, Math.Min(Inner, Theme.S(660)), Theme.S(236));

        var top = row + Theme.ControlHeight + Theme.S(10);
        var room = Height - top - Gap - DeathsHeight - Theme.S(18);
        var needed = _lanes.Count == 0 ? 0 : _lanes.Max(c => c.HeightFor(0)) + StampRoom;
        var stretch = _lanes.Count == 0 ? 0 : Math.Clamp((room - needed) / LaneCard.Bars, 0, Theme.S(18));
        var height = _lanes.Count == 0 ? 0 : _lanes.Max(c => c.HeightFor(stretch)) + StampRoom;
        var width = (Inner - Gap * 2) / 3;
        for (var i = 0; i < _lanes.Count; i++)
        {
            _lanes[i].Stretch = stretch;
            var raise = _lanes[i].Weak ? Raise : 0;
            _lanes[i].SetBounds(Pad + (width + Gap) * i, top - raise, i == 2 ? Inner - (width + Gap) * 2 : width, height + raise * 2);
        }
        _deaths.SetBounds(Pad, top + (_lanes.Count == 0 ? 0 : height + Gap), Inner, DeathsHeight);
    }

    void Load(StatsReport? full)
    {
        _full = full is { Matches: > 0 } ? full : null;
        _data = StatsData.Load(_settings, _full);
        if (_data != null && _full is { InCurrentLanguage: false } or { Version: not StatsReport.CurrentVersion }) _full = _data.Build(new MatchFilter());
        var all = L.T("все", "all");
        var hero = _hero.Value;
        var mode = _mode.Value;
        _mode.SetOptions([(all, "0"), (L.T("рейтинг", "ranked"), MatchFilter.Ranked.ToString()), (L.T("обычные", "unranked"), MatchFilter.Normal.ToString())], _data != null && mode is { Length: > 0 } ? mode : "0");
        var heroes = _data?.Heroes() ?? [];
        _hero.SetOptions(new[] { (all, "0") }.Concat(heroes), heroes.Any(h => h.Value == hero) ? hero : "0");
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
        if (_full == null)
        {
            Subtitle("");
            return;
        }

        var updated = L.T("проверено", "checked") + $" {_full.BuiltUtc.ToLocalTime():dd.MM HH:mm}";
        if (_report is not { Matches: > 0 } r)
        {
            Subtitle(L.T($"Отобрано 0 из {_full.Matches} · {updated}", $"0 of {_full.Matches} selected · {updated}"));
            return;
        }

        var note = r.Note.Length > 0 ? " · " + r.Note : "";
        var shown = filtered ? L.T($"Отобрано {r.Matches} из {_full.Matches}", $"{r.Matches} of {_full.Matches} selected") : L.T($"Последние {Ui.Matches(r.Matches)}", $"Last {Ui.Matches(r.Matches)}");
        Subtitle($"{shown} · {L.T("последний на сайте", "latest on the site")} {Day(r.ToUnix):dd.MM HH:mm} · {updated}{note}");
        _tiles.Display(r);
        _deaths.Display(r);
        _lanesCaption.Text = L.T($"К {Ui.Clock(r.SnapshotSeconds)} НЕ ХУЖЕ СОПЕРНИКОВ, % МАТЧЕЙ", $"LEVEL OR AHEAD BY {Ui.Clock(r.SnapshotSeconds)}, % OF MATCHES");

        var weak = r.Advice.Select(a => r.Lanes.FirstOrDefault(l => l.Lane == a.Lane)).FirstOrDefault(l => l != null && l.Wins * 2 < l.Matches);
        for (var i = 0; i < r.Lanes.Count && i < 3; i++)
        {
            var lane = r.Lanes[i];
            _lanes.Add(new LaneCard(lane, r.Advice.Where(a => a.Lane == lane.Lane).ToList(), lane == weak, _tips, Act));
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
            Subtitle(L.T("Загружаю названия героев и предметов…", "Loading hero and item names…"), Theme.Note);
            var rules = StatsRules.Load();
            await Task.Run(() => Catalog.LoadAsync(new DeadlockApi(rules), rules, _settings.DataDir, _cancel.Token));
            if (IsDisposed) return;
            Load(_full);
            if (_full is { InCurrentLanguage: false }) Subtitle(L.T("Названия не загружены: проверь интернет и нажми «Обновить».", "Names were not loaded: check the internet and press Refresh."), Theme.Error);
        }
        catch (OperationCanceledException) when (_cancel.IsCancellationRequested)
        {
        }
        catch (Exception e)
        {
            LauncherLog.Line(_settings, "Названия не загружены: " + e.Message);
            if (!IsDisposed) Subtitle(L.T("Названия не загружены: ", "Names were not loaded: ") + e.Message, Theme.Error);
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
        _nextTryUtc = DateTime.UtcNow.AddMinutes(RetryMinutes);
        _refresh.Enabled = false;
        _intro.Load.Enabled = false;
        var before = _full?.ToUnix ?? 0;
        try
        {
            var report = await Task.Run(() => StatsService.RunAsync(_settings, StatsRules.Load(), Progress, _cancel.Token));
            LauncherLog.Line(_settings, $"Статистика обновлена: матчей {report.Matches}, с подробностями {report.Detailed}, советов {report.Advice.Count}.");
            if (IsDisposed) return;
            Load(report);
            if (report.Note.Length == 0 && report.ToUnix == before) Subtitle(L.T($"Новых матчей на deadlock-api.com нет, последний — {Day(before):dd.MM HH:mm}. Почему — подсказка на кнопке «Обновить».", $"No new matches on deadlock-api.com, the latest is {Day(before):dd.MM HH:mm}. The Refresh button hint explains why."), Theme.Note);
        }
        catch (OperationCanceledException) when (_cancel.IsCancellationRequested)
        {
        }
        catch (Exception e)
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
                _intro.Load.Enabled = true;
            }
        }
    }

    void Progress(string text)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            BeginInvoke(() => Subtitle(text, Theme.Note));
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

sealed class IntroSheet : Painted, ISheets
{
    readonly string _text;

    public IntroSheet(string text, string button)
    {
        _text = text;
        BackColor = Theme.Card;
        Load = Ui.Flat(button, Theme.Accent, Theme.AccentHover, Theme.OnAccent, Fonts.Mono(13f));
        Load.Size = new Size(Load.FitWidth + Theme.S(16), Theme.S(48));
        Controls.Add(Load);
    }

    public FlatButton Load { get; }

    public IEnumerable<Rectangle> Sheets => [new Rectangle(0, 0, Width, Height)];

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        Load.Location = new Point(Theme.S(24), Height - Load.Height - Theme.S(24));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e, Theme.Card);
        TextRenderer.DrawText(g, _text, Fonts.Large, new Rectangle(Theme.S(24), Theme.S(20), Width - Theme.S(48), Load.Top - Theme.S(20)), Theme.Text, Ui.Wrap);
    }
}

sealed class TilesView : Painted, ISheets
{
    const int FormShown = 10;

    static readonly int[] Shares = [270, 130, 130, 130, 132];

    StatsReport? _report;

    public TilesView()
    {
        BackColor = Theme.Back;
    }

    public IEnumerable<Rectangle> Sheets => _report == null ? [] : Blocks.Cells(Width, Height, Shares);

    public void Display(StatsReport report)
    {
        _report = report;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e, Theme.Back);
        if (_report is not { } r) return;

        var cells = Blocks.Cells(Width, Height, Shares).ToArray();
        Tile(g, cells[0], L.T("Винрейт", "Win rate"), $"{r.All.Percent:0}%", Of(r.All), Rate(r.All));
        DrawForm(g, cells[0], r.MatchList.Take(FormShown).Reverse().Select(m => m.Win).ToList());
        Tile(g, cells[1], L.T("Рейтинг", "Ranked"), r.Ranked.Matches == 0 ? "—" : $"{r.Ranked.Percent:0}%", Of(r.Ranked), Rate(r.Ranked));
        Tile(g, cells[2], L.T("Обычные", "Unranked"), r.Normal.Matches == 0 ? "—" : $"{r.Normal.Percent:0}%", Of(r.Normal), Rate(r.Normal));
        Tile(g, cells[3], L.T("КДА", "KDA"), $"{r.Kda:0.00}", $"{r.Kills:0.0} / {r.Deaths:0.0} / {r.Assists:0.0}", Theme.Text);
        Tile(g, cells[4], L.T("Меткость", "Accuracy"), r.HeroAccuracy > 0 ? $"{r.HeroAccuracy:0}%" : "—", L.T($"в голову {r.HeadshotShare:0}%", $"head {r.HeadshotShare:0}%"), Theme.Text);
    }

    static void Tile(Graphics g, Rectangle bounds, string caption, string value, string note, Color color)
    {
        Blocks.Tile(g, bounds, caption, value, note, color);
    }

    static void DrawForm(Graphics g, Rectangle cell, List<bool> wins)
    {
        if (wins.Count == 0) return;
        var step = Theme.S(14);
        var tall = Theme.S(26);
        var left = cell.Right - Theme.S(14) - step * wins.Count + Theme.S(4);
        var bottom = cell.Y + Theme.S(56);
        TextRenderer.DrawText(g, L.T($"последние {wins.Count}", $"last {wins.Count}"), Ui.Small, new Rectangle(cell.X, cell.Y + Theme.S(8), cell.Width - Theme.S(14), Theme.S(18)), Theme.Muted, Ui.Raw | TextFormatFlags.Right);
        for (var i = 0; i < wins.Count; i++)
        {
            var height = wins[i] ? tall : tall / 2;
            Ui.Fill(g, new Rectangle(left + step * i, bottom - height, step - Theme.S(4), height), wins[i] ? Theme.Good : Theme.Error);
        }
        TextRenderer.DrawText(g, L.T("высокие — победы", "tall ones are wins"), Ui.Small, new Rectangle(cell.X, cell.Y + Theme.S(57), cell.Width - Theme.S(14), Theme.S(18)), Theme.Muted, Ui.Raw | TextFormatFlags.Right);
    }

    static string Of(WinRate rate)
    {
        return L.T($"{rate.Wins} из {rate.Matches}", $"{rate.Wins} of {rate.Matches}");
    }

    static Color Rate(WinRate rate)
    {
        return rate.Matches == 0 ? Theme.Muted : rate.Wins * 2 >= rate.Matches ? Theme.Good : Theme.Error;
    }
}

sealed class LaneCard : Painted, ISheets
{
    public const int Bars = 6;

    static int Pad => Theme.S(15);
    static int HeadTop => Theme.S(9);
    static int HeadBottom => Theme.S(74);
    static int BarsTop => Theme.S(83);
    static int TodoRow => Theme.S(29);
    static int TodoGap => Theme.S(8);

    readonly LaneReport _lane;
    readonly List<Advice> _advice;
    readonly HoverTips _spots;
    int _stretch;

    public LaneCard(LaneReport lane, List<Advice> advice, bool weak, ToolTip tips, Action<Advice> act)
    {
        _lane = lane;
        _advice = advice;
        Weak = weak;
        _spots = new HoverTips(this);
        BackColor = Theme.Card;
        for (var i = 0; i < advice.Count; i++)
        {
            var item = advice[i];
            var button = item.Kind switch
            {
                AdviceKind.Aim or AdviceKind.Farm => Ui.Flat(L.T("Запустить", "Start"), Theme.Accent, Theme.AccentHover, Theme.OnAccent, Ui.SmallButton),
                AdviceKind.Movement => Ui.Flat("Hyperline", Theme.Link, Theme.LinkHover, Theme.OnAccent, Ui.SmallButton),
                _ => Ui.Flat(L.T("Что купить", "What to buy"), Theme.Card, Theme.CardHover, Theme.Text, Ui.SmallButton),
            };
            button.Size = new Size(Theme.S(102), Theme.S(26));
            button.Tag = i;
            button.Click += (_, _) => act(item);
            tips.SetToolTip(button, string.Join("\n", item.Reasons));
            Controls.Add(button);
        }
    }

    public IEnumerable<Rectangle> Sheets => [new Rectangle(0, 0, Width, Height)];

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

    public bool Weak { get; }

    int BarRow => Theme.S(20) + _stretch;

    int TodoTop => BarsTop + BarRow * Bars + TodoGap;

    public int HeightFor(int stretch)
    {
        return BarsTop + (Theme.S(20) + stretch) * Bars + TodoGap * 2 + TodoRow * Math.Max(1, _advice.Count) + Theme.S(3);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        PlaceButtons();
    }

    void PlaceButtons()
    {
        _spots.Clear();
        foreach (Control control in Controls)
        {
            if (control.Tag is not int index) continue;
            var top = TodoTop + TodoGap + TodoRow * index;
            control.Location = new Point(Width - Pad - control.Width, top + (TodoRow - control.Height) / 2);
            _spots.Add(new Rectangle(0, top, Width, TodoRow), string.Join("\n", _advice[index].Reasons));
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e, Theme.Card);
        var n = Math.Max(1, _lane.Matches);
        var win = 100.0 * _lane.Wins / n;
        var inner = Width - Pad * 2;
        var tone = Weak ? Tone.BadSolid : win >= 50 ? Tone.Good : win >= 45 ? Tone.Mid : Tone.Bad;
        var ink = Plates.Ink(tone);
        Ui.Fill(g, new Rectangle(0, HeadTop, Width, HeadBottom - HeadTop), Plates.Back(tone));
        if (Weak)
        {
            var edge = Theme.S(3);
            Ui.Fill(g, new Rectangle(0, 0, edge, Height), Theme.Error);
            Ui.Fill(g, new Rectangle(Width - edge, 0, edge, Height), Theme.Error);
            Ui.Fill(g, new Rectangle(0, Height - edge, Width, edge), Theme.Error);
        }
        Ui.Fill(g, new Rectangle(0, 0, Width, HeadTop), Ui.LaneColor(_lane.Lane));
        TextRenderer.DrawText(g, _lane.Name, Fonts.Name, new Rectangle(Pad - Theme.S(1), Theme.S(17), inner - Theme.S(86), Theme.S(28)), ink, Ui.Plain);
        TextRenderer.DrawText(g, $"{win:0}%", Ui.Huge, new Rectangle(Pad, Theme.S(18), inner, Theme.S(46)), ink, Ui.Raw | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, Ui.Matches(_lane.Matches) + L.T(" · доля побед", " · win rate"), Ui.Small, new Point(Pad, Theme.S(47)), ink, Ui.Raw);

        var rows = new[]
        {
            (L.T("Души", "Souls"), _lane.SoulsAhead),
            (L.T("Урон", "Damage"), _lane.DamageAhead),
            (L.T("Крипы", "Troopers"), _lane.CreepsAhead),
            (L.T("Денаи", "Denies"), _lane.DeniesAhead),
            (L.T("Смерти", "Deaths"), _lane.DeathsAhead),
            (L.T("Урон по тебе", "Damage taken"), _lane.DamageTakenAhead),
        };
        var label = Theme.S(92);
        var value = Theme.S(44);
        for (var i = 0; i < rows.Length; i++)
        {
            var y = BarsTop + BarRow * i;
            var percent = 100.0 * rows[i].Item2 / n;
            TextRenderer.DrawText(g, rows[i].Item1, Ui.Small, new Rectangle(Pad, y, label, BarRow), Theme.Text, Ui.Plain | TextFormatFlags.VerticalCenter);
            Ui.Bar(g, new Rectangle(Pad + label, y + (BarRow - Theme.S(10)) / 2, inner - label - value - Theme.S(8), Theme.S(10)), percent, Ui.Grade(percent), true);
            Plates.Value(g, $"{percent:0}%", new Rectangle(Pad + inner - value, y + (BarRow - Theme.S(18)) / 2, value, Theme.S(18)), Plates.Grade(percent));
        }

        Ui.Dashes(g, Pad, TodoTop, inner);
        if (_advice.Count == 0)
        {
            Plates.Draw(g, new Chip(L.T("Слабых мест не найдено", "No weak spots found"), Tone.Good), Pad, TodoTop + TodoGap + (TodoRow - Plates.Height) / 2);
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
            TextRenderer.DrawText(g, text, Ui.Text, new Rectangle(Pad, TodoTop + TodoGap + TodoRow * i, inner - Theme.S(108), TodoRow), Theme.Text, Ui.Plain | TextFormatFlags.VerticalCenter);
        }

        var bottom = TodoTop + TodoGap + TodoRow * _advice.Count;
        if (Weak && Height - bottom >= Theme.S(36)) Piece.Stamp(g, L.T("слабое место", "weak spot"), new PointF(Width * 0.62f, (bottom + Height - Theme.S(2)) / 2f), -4, Theme.Factor * 12.5f);
    }
}

sealed class DeathsPanel : Painted, ISheets
{
    static int Pad => Theme.S(18);

    readonly LauncherSettings _settings;
    readonly FlatButton _more;
    StatsReport? _report;

    public DeathsPanel(LauncherSettings settings)
    {
        _settings = settings;
        BackColor = Theme.Side;
        _more = Ui.Flat(L.T("Подробнее", "Details"), Theme.Card, Theme.CardHover, Theme.Text, Ui.SmallButton);
        _more.Size = new Size(Math.Max(Theme.S(96), _more.FitWidth), Theme.S(24));
        _more.Click += (_, _) => DetailsRequested?.Invoke();
        Controls.Add(_more);
    }

    public event Action? DetailsRequested;

    public IEnumerable<Rectangle> Sheets => [new Rectangle(0, 0, Width, Height)];

    public void Display(StatsReport report)
    {
        _report = report;
        _more.Visible = report.DeathKinds.Count > 0;
        Invalidate();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        _more.Location = new Point(Width - _more.Width - Theme.S(8), Theme.S(6));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e, Theme.Side);
        if (_report is not { } r) return;

        TextRenderer.DrawText(g, L.T("ОТ ЧЕГО УМИРАЮ", "WHAT KILLS ME"), Ui.Caps, new Point(Pad, Theme.S(10)), Theme.SideMuted, Ui.Raw);
        if (r.DeathKinds.Count == 0)
        {
            TextRenderer.DrawText(g, L.T("В загруженных матчах данных о смертях нет.", "No death data in the loaded matches."), Ui.Text, new Point(Pad, Theme.S(38)), Theme.DarkText, Ui.Raw);
            return;
        }

        var left = Math.Min(Theme.S(230) + (Width - Theme.S(832)) / 4, Theme.S(420));
        var percent = $"{r.DeathKinds[0].Percent:0}%";
        TextRenderer.DrawText(g, percent, Ui.Huge, new Point(Pad - Theme.S(2), Theme.S(27)), Theme.DarkBad, Ui.Raw);
        var x = Pad + TextRenderer.MeasureText(g, percent, Ui.Huge, Size.Empty, Ui.Raw).Width + Theme.S(10);
        TextRenderer.DrawText(g, r.DeathKinds[0].Title, Ui.Text, new Rectangle(x, Theme.S(27), Pad + left - x, Theme.S(40)), Theme.DarkText, Ui.Wrap | TextFormatFlags.VerticalCenter);
        Blocks.Shares(g, r.DeathKinds, new Rectangle(Pad, Theme.S(73), left, Theme.S(8)), false);
        if (r.DeathItems.Count == 0) return;

        var start = Pad + left + Theme.S(24);
        TextRenderer.DrawText(g, r.DeathItems[0].Against.ToUpperInvariant(), Ui.Caps, new Rectangle(start, Theme.S(10), _more.Left - start - Theme.S(8), Theme.S(18)), Theme.SideMuted, Ui.Plain);
        var items = r.DeathItems.Where(i => i.Against == r.DeathItems[0].Against).Take(3).ToList();
        var cell = (Width - start - Theme.S(4)) / Math.Max(3, items.Count);
        var icon = Theme.S(48);
        for (var i = 0; i < items.Count; i++)
        {
            var at = start + cell * i;
            ItemPainter.Square(g, new Rectangle(at, Theme.S(34), icon, icon), items[i], Pictures.Item(_settings.DataDir, items[i].Class), Theme.Back);
            var text = at + icon + Theme.S(9);
            var room = cell - icon - Theme.S(13);
            var name = TextRenderer.MeasureText(g, items[i].Name, Ui.Strong, new Size(room, int.MaxValue), Ui.Wrap).Height;
            var line = Theme.S(18);
            var top = Theme.S(34) + Math.Max(0, (icon - Math.Min(name, line * 2) - line) / 2);
            TextRenderer.DrawText(g, items[i].Name, Ui.Strong, new Rectangle(text, top - Theme.S(1), room, line * 2), Theme.DarkText, Ui.Wrap | TextFormatFlags.EndEllipsis);
            var count = items[i].Missing ? Ui.Matches(items[i].Count) : items[i].Total > 0 ? L.T($"куплен в {items[i].Count} из {items[i].Total}", $"bought in {items[i].Count} of {items[i].Total}") : "";
            TextRenderer.DrawText(g, count, Ui.Small, new Rectangle(text, top + Math.Min(name, line * 2), room, line), items[i].Have ? Theme.DarkGood : Theme.DarkBad, Ui.Plain);
        }
    }
}
