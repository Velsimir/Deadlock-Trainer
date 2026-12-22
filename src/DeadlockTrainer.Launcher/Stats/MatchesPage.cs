using System.Drawing.Drawing2D;

namespace DeadlockTrainer.Launcher;

public sealed class MatchesPage : PageBase
{
    readonly BoardLabel _empty = new(Fonts.Large, Theme.Light, true);
    readonly ScrollSheet _listPanel;
    readonly ScrollSheet _detailPanel;
    readonly MatchListView _list;
    readonly MatchDetailView _detail;
    readonly Picker _hero = new(L.T("Герой", "Hero"));
    readonly Picker _lane = new(L.T("Линия", "Lane"));
    readonly Picker _mode = new(L.T("Режим", "Mode"));
    readonly Picker _result = new(L.T("Итог", "Result"));
    StatsReport? _full;
    StatsData? _data;
    StatsReport? _report;

    public MatchesPage(LauncherSettings settings) : base(L.T("Дело: матчи", "Case: matches"), "page-matches")
    {
        foreach (var (picker, width) in new[] { (_hero, 190), (_lane, 150), (_mode, 150), (_result, 160) })
        {
            picker.Width = Theme.S(width);
            picker.Changed += Apply;
            Controls.Add(picker);
        }
        Controls.Add(_empty);

        _list = new MatchListView(settings);
        _list.SelectionChanged += ShowSelected;
        _listPanel = new ScrollSheet(_list);
        Controls.Add(_listPanel);

        _detail = new MatchDetailView(settings);
        _detailPanel = new ScrollSheet(_detail);
        Controls.Add(_detailPanel);
    }

    protected override void Place()
    {
        var left = Pad;
        foreach (var picker in new[] { _hero, _lane, _mode, _result })
        {
            picker.Location = new Point(left, Top1);
            left = picker.Right + Theme.S(8);
        }
        var top = Top1 + (_data == null ? 0 : Theme.ControlHeight + Theme.S(12));
        _empty.SetBounds(Pad, top + Theme.S(14), Math.Min(Inner, Theme.S(620)), Theme.S(80));

        var height = Height - top - Theme.S(20);
        var listWidth = Math.Clamp(Inner * 38 / 100, Theme.S(316), Theme.S(420));
        var gap = Theme.S(16);
        _listPanel.SetBounds(Pad, top, listWidth, height);
        _list.Width = _listPanel.Room;
        _detailPanel.SetBounds(Pad + listWidth + gap, top, Inner - listWidth - gap, height);
        _detail.Fit(_detailPanel.Room);
    }

    public void Display(StatsReport? full, StatsData? data)
    {
        _full = full is { MatchList.Count: > 0 } ? full : null;
        _data = _full == null ? null : data;
        _empty.Text = full is { Matches: > 0 }
            ? L.T("Нажми «Обновить» в разделе «Статистика» — список матчей появится здесь.", "Press Refresh in Statistics — the match list will appear here.")
            : L.T("Сначала загрузи статистику в разделе «Статистика» — список матчей появится здесь.", "Load your statistics in Statistics first — the match list will appear here.");
        var all = L.T("все", "all");
        _hero.SetOptions(new[] { (all, "0") }.Concat(_data?.Heroes() ?? []), "0");
        _lane.SetOptions(new[] { (all, "0") }.Concat(_data?.Lanes() ?? []), "0");
        _mode.SetOptions([(all, "0"), (L.T("рейтинг", "ranked"), MatchFilter.Ranked.ToString()), (L.T("обычные", "unranked"), MatchFilter.Normal.ToString())], "0");
        _result.SetOptions([(all, "0"), (L.T("победы", "wins"), MatchFilter.Win.ToString()), (L.T("поражения", "losses"), MatchFilter.Loss.ToString())], "0");
        foreach (var picker in new[] { _hero, _lane, _mode, _result }) picker.Visible = _data != null;
        if (Width > 0) Place();
        Apply();
    }

    public void ApplyFilter(MatchFilter filter)
    {
        _hero.Value = filter.HeroId.ToString();
        _lane.Value = filter.Lane.ToString();
        _mode.Value = filter.Mode.ToString();
        _result.Value = filter.Result.ToString();
        Apply();
    }

    public void Select(int index, bool bottom)
    {
        _list.Select(index);
        if (bottom) _detailPanel.ScrollTo(_detail.Height);
    }

    void Apply()
    {
        var filter = new MatchFilter(_hero.Number, _lane.Number, _mode.Number, _result.Number);
        var filtered = _data != null && !filter.IsEmpty;
        _report = filtered ? _data!.Build(filter) : _full;
        var has = _report is { MatchList.Count: > 0 };
        _listPanel.Visible = has;
        _detailPanel.Visible = has;
        _empty.Visible = !has;
        if (_full != null && !has) _empty.Text = L.T("По этому отбору матчей нет.", "No matches for this filter.");
        Subtitle(_full == null || !filtered ? "" : L.T($"{_report!.MatchList.Count} из {_full.MatchList.Count}", $"{_report!.MatchList.Count} of {_full.MatchList.Count}"));
        var wins = has ? _report!.MatchList.Count(m => m.Win) : 0;
        Marks(has ? [new Chip("", Tone.Good, Ui.Wins(wins)), new Chip("", Tone.Bad, Ui.Losses(_report!.MatchList.Count - wins))] : []);
        _listPanel.ScrollTo(0);
        _list.Display(has ? _report : null, filtered ? L.T("Отобранные матчи", "Selected matches") : L.T("Все матчи", "All matches"));
        ShowSelected();
    }

    void ShowSelected()
    {
        if (_report is not { MatchList.Count: > 0 }) return;
        _detailPanel.ScrollTo(0);
        _detail.Display(_report, _list.Selected == 0 ? null : _report.MatchList[_list.Selected - 1]);
    }
}

sealed class MatchListView : Control
{
    static int Row => Theme.S(48);

    readonly LauncherSettings _settings;
    List<MatchReport> _matches = new();
    string _title = "";
    readonly RowFade _rows;
    int _selected;

    public MatchListView(LauncherSettings settings)
    {
        _settings = settings;
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        _rows = new RowFade(this, index => new Rectangle(0, index * Row, Width, Row));
    }

    public event Action? SelectionChanged;

    public int Selected => _selected;

    public static string Mode(MatchReport match)
    {
        return match.Ranked ? L.T("рейтинг", "ranked") : L.T("обычный", "unranked");
    }

    static string ShortMode(MatchReport match)
    {
        return match.Ranked ? L.T("рейт.", "ranked") : L.T("обыч.", "unranked");
    }

    public static string Result(MatchReport match)
    {
        return match.Win ? L.T("Победа", "Win") : L.T("Поражение", "Loss");
    }

    public void Display(StatsReport? report, string title)
    {
        _matches = report?.MatchList ?? new List<MatchReport>();
        _title = title;
        _selected = 0;
        _rows.Clear();
        Height = Row * (_matches.Count + 1);
        Invalidate();
    }

    public void Select(int index)
    {
        index = Math.Clamp(index, 0, _matches.Count);
        if (index == _selected) return;
        _selected = index;
        Invalidate();
        (Parent as ScrollSheet)?.Reveal(_selected * Row, (_selected + 1) * Row);
        SelectionChanged?.Invoke();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        Focus();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        _rows.Hover(e.Y / Row);
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        Select(e.Y / Row);
        base.OnMouseDown(e);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        return keyData is Keys.Up or Keys.Down or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown || base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var page = Parent == null ? 1 : Math.Max(1, Parent.ClientSize.Height / Row - 1);
        switch (e.KeyCode)
        {
            case Keys.Up: Select(_selected - 1); break;
            case Keys.Down: Select(_selected + 1); break;
            case Keys.PageUp: Select(_selected - page); break;
            case Keys.PageDown: Select(_selected + page); break;
            case Keys.Home: Select(0); break;
            case Keys.End: Select(_matches.Count); break;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Card);

        var first = Math.Max(0, e.ClipRectangle.Top / Row);
        var last = Math.Min(_matches.Count, e.ClipRectangle.Bottom / Row);
        for (var i = first; i <= last; i++)
        {
            var y = i * Row;
            var bounds = new Rectangle(0, y + Theme.S(2), Width, Row - Theme.S(4));
            var match = i == 0 ? null : _matches[i - 1];
            var back = match == null ? Theme.Side : match.Win ? Theme.WinRow : Theme.LossRow;
            Ui.Fill(g, bounds, Motion.Mix(back, match == null ? Theme.Muted : Theme.CardPress, i == _selected ? 0.35f : _rows[i] * 0.35f));
            if (match != null) Ui.Fill(g, new Rectangle(0, bounds.Y, Theme.S(7), bounds.Height), match.Win ? Theme.Good : Theme.Error);
            if (i == _selected)
            {
                var thick = Theme.S(2);
                for (var step = 0; step < thick; step++) Ui.Outline(g, new Rectangle(step, bounds.Y + step, bounds.Width - 1 - step * 2, bounds.Height - 1 - step * 2), match == null ? Theme.Accent : Theme.Text);
            }

            if (match == null)
            {
                TextRenderer.DrawText(g, L.T("Кто убивает чаще всего", "Who kills you most"), Ui.Strong, new Rectangle(Theme.S(14), y + Theme.S(6), Width - Theme.S(20), Theme.S(19)), Theme.DarkText, Ui.Plain);
                TextRenderer.DrawText(g, _title + L.T(" · что покупать", " · what to buy"), Ui.Small, new Rectangle(Theme.S(14), y + Theme.S(25), Width - Theme.S(20), Theme.S(18)), Theme.SideMuted, Ui.Plain);
                continue;
            }

            var size = Theme.S(34);
            HeroPainter.Draw(g, new Rectangle(Theme.S(13), y + (Row - size) / 2, size, size), Pictures.Hero(_settings.DataDir, match.HeroId), match.Hero);
            var x = Theme.S(56);
            var right = Theme.S(92);
            TextRenderer.DrawText(g, match.Hero, Ui.Strong, new Rectangle(x, y + Theme.S(7), Width - x - right, Theme.S(18)), Theme.Text, Ui.Plain);
            var day = DateTimeOffset.FromUnixTimeSeconds(match.StartTime).LocalDateTime;
            var score = $"{match.Kills}/{match.Deaths}/{match.Assists}";
            var tail = TextRenderer.MeasureText(g, Result(match), Ui.Small, Size.Empty, Ui.Raw).Width + Theme.S(16);
            var date = $"{day:dd.MM}";
            TextRenderer.DrawText(g, date, Ui.Small, new Point(x, y + Theme.S(26)), Theme.Muted, Ui.Raw);
            var next = x + TextRenderer.MeasureText(g, date, Ui.Small, Size.Empty, Ui.Raw).Width + Theme.S(8);
            if (match.LaneName.Length > 0)
            {
                Ui.Fill(g, new Rectangle(next, y + Theme.S(31), Theme.S(9), Theme.S(9)), Ui.LaneColor(match.Lane));
                next += Theme.S(14);
            }
            TextRenderer.DrawText(g, match.LaneName.Length > 0 ? $"{match.LaneName} · {ShortMode(match)}" : Mode(match), Ui.Small, new Rectangle(next, y + Theme.S(26), Width - next - tail, Theme.S(18)), Theme.Muted, Ui.Plain);
            var edge = new Rectangle(Width - right - Theme.S(10), y + Theme.S(5), right, Theme.S(20));
            TextRenderer.DrawText(g, score, Ui.Button, edge, Theme.Text, Ui.Raw | TextFormatFlags.Right);
            edge.Y = y + Theme.S(26);
            TextRenderer.DrawText(g, Result(match), Ui.Small, edge, match.Win ? Theme.GoodInk : Theme.BadInk, Ui.Raw | TextFormatFlags.Right);
        }
    }
}

sealed class MatchDetailView : Control
{
    readonly LauncherSettings _settings;
    readonly HoverTips _tips;
    StatsReport? _report;
    MatchReport? _match;

    public MatchDetailView(LauncherSettings settings)
    {
        _tips = new HoverTips(this);
        _settings = settings;
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
    }

    public void Fit(int width)
    {
        if (width == Width) return;
        Width = width;
        Height = Arrange(null);
    }

    public void Display(StatsReport report, MatchReport? match)
    {
        _report = report;
        _match = match;
        Height = Arrange(null);
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        Focus();
        base.OnMouseEnter(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Card);
        Arrange(g);
    }

    int Arrange(Graphics? g)
    {
        if (g == null) _tips.Clear();
        if (_report == null) return Theme.S(10);
        return (_match == null ? Overall(g, _report) : Match(g, _report, _match)) + Theme.S(12);
    }

    int Overall(Graphics? g, StatsReport report)
    {
        var width = Width;
        if (report.Killers.Count == 0) return Theme.S(4) + Blocks.Text(g, L.T("Данных о смертях нет.", "No death data."), Ui.Text, Theme.Muted, 0, Theme.S(4), width);

        var y = 0;
        foreach (var killer in report.Killers) y += Killer(g, killer, y, width, Ui.InMatches(killer.Matches), L.T("Статистики предметов против этого героя пока нет.", "No item statistics against this hero yet."), false) + Theme.S(10);
        return y;
    }

    int Killer(Graphics? g, KillerReport killer, int top, int width, string where, string nothing, bool lacking)
    {
        var header = Theme.S(64);
        if (g == null)
        {
            _tips.Add(new Rectangle(0, top, width, header), L.T("Доля смертельного урона по тебе. «×» у предмета — во сколько раз чаще обычного его берут на твоём герое против этого врага: все игроки, последние 30 дней.", "Share of the lethal damage to you. The × on an item shows how much more often than usual it is bought on your hero against this enemy: all players, last 30 days."));
        }
        else if (Blocks.Seen(g, top, header))
        {
            Ui.Fill(g, new Rectangle(0, top, width, header), Theme.Side);
            HeroPainter.Draw(g, new Rectangle(0, top, header, header), Pictures.Hero(_settings.DataDir, killer.HeroId), killer.Hero, Theme.Back);
            var x = header + Theme.S(14);
            var share = Theme.S(140);
            var under = where.Length > 0 ? where : killer.Kinds.Count == 0 ? L.T("тебя не убивал", "did not kill you") : "";
            TextRenderer.DrawText(g, killer.Hero, Fonts.Name, new Rectangle(x, top + Theme.S(under.Length > 0 ? 8 : 18), width - x - share, Theme.S(28)), Theme.DarkText, Ui.Plain);
            TextRenderer.DrawText(g, under, Ui.Small, new Rectangle(x, top + Theme.S(37), width - x - share, Theme.S(18)), Theme.SideMuted, Ui.Plain);
            TextRenderer.DrawText(g, $"{killer.Percent:0}%", Ui.Title, new Rectangle(width - share - Theme.S(14), top + Theme.S(5), share, Theme.S(34)), killer.Percent > 0 ? Theme.DarkBad : Theme.SideMuted, Ui.Raw | TextFormatFlags.Right);
            TextRenderer.DrawText(g, L.T("смертельного урона", "of lethal damage"), Ui.Small, new Rectangle(width - share - Theme.S(14), top + Theme.S(39), share, Theme.S(18)), Theme.SideMuted, Ui.Raw | TextFormatFlags.Right);
        }
        var y = top + header + Theme.S(8);
        y += Blocks.Kinds(g, killer.Kinds, killer.Causes, 0, y, width, false);
        y += Correct(g, killer.Correct, y, width);
        if (killer.Items.Count > 0) y += Blocks.Items(g, _settings.DataDir, killer.Items, 0, y, width, false, lacking, g == null ? _tips : null);
        else if (killer.Correct.Length == 0) y += Blocks.Text(g, nothing, Ui.Small, Theme.Muted, 0, y, width) + Theme.S(6);
        return y - top;
    }

    static int Correct(Graphics? g, string items, int y, int width)
    {
        if (items.Length == 0) return 0;
        var chips = items.Split(", ").Select(i => new Chip(i, Tone.Good)).Prepend(new Chip(L.T("Верно купил", "Bought right"), Tone.GoodSolid));
        return Plates.Flow(g, chips, 0, y, width) + Theme.S(3);
    }

    int Match(Graphics? g, StatsReport report, MatchReport match)
    {
        var width = Width;
        var header = Theme.S(72);
        if (g != null && Blocks.Seen(g, 0, header))
        {
            Ui.Fill(g, new Rectangle(0, 0, width, header), match.Win ? Theme.Good : Theme.Error);
            HeroPainter.Draw(g, new Rectangle(0, 0, header, header), Pictures.Hero(_settings.DataDir, match.HeroId), match.Hero);
            var x = header + Theme.S(14);
            var right = Theme.S(150);
            var day = DateTimeOffset.FromUnixTimeSeconds(match.StartTime).LocalDateTime;
            TextRenderer.DrawText(g, match.Hero, Fonts.Name, new Rectangle(x, Theme.S(11), width - x - right, Theme.S(28)), Theme.OnAccent, Ui.Plain);
            TextRenderer.DrawText(g, $"{day:dd.MM.yyyy HH:mm} · {MatchListView.Mode(match)}", Ui.Small, new Rectangle(x, Theme.S(41), width - x - right, Theme.S(18)), Theme.OnAccent, Ui.Plain);
            TextRenderer.DrawText(g, $"{match.Kills}/{match.Deaths}/{match.Assists}", Ui.Title, new Rectangle(width - right - Theme.S(14), Theme.S(7), right, Theme.S(34)), Theme.OnAccent, Ui.Raw | TextFormatFlags.Right);
            TextRenderer.DrawText(g, MatchListView.Result(match), Ui.Strong, new Rectangle(width - right - Theme.S(14), Theme.S(41), right, Theme.S(20)), Theme.OnAccent, Ui.Raw | TextFormatFlags.Right);
        }
        var y = header + Theme.S(8);
        var facts = new List<Chip>();
        if (match.LaneName.Length > 0) facts.Add(new Chip(L.T("линия", "lane"), Tone.Plain, match.LaneName.ToLowerInvariant()));
        if (match.Accuracy > 0) facts.Add(new Chip(L.T("меткость по героям", "hero accuracy"), Tone.Plain, $"{match.Accuracy:0}%"));
        y += Plates.Flow(g, facts, 0, y, width) + Theme.S(6);

        if (!match.Details) return y + Blocks.Text(g, L.T("Подробностей этого матча на сайте нет: известны только итог и КДА.", "The site has no details for this match: only the result and KDA are known."), Ui.Text, Theme.Muted, 0, y, width);

        y += Caption(g, L.T("ЧТО КУПИТЬ В ЭТОЙ ИГРЕ", "WHAT TO BUY IN THIS GAME"), y, width);
        y += Correct(g, match.Correct, y, width);
        if (!match.Lineup) y += Blocks.Text(g, match.Items.Count > 0 ? L.T("Явного совета против этого состава нет. Общая защита от того, чем убивали чаще:", "No clear advice against this lineup. General protection from what killed you most:") : L.T("Явного совета против этого состава нет.", "No clear advice against this lineup."), Ui.Small, Theme.Muted, 0, y, width) + Theme.S(8);
        else if (match.Items.Count == 0) y += Blocks.Text(g, L.T("Всё, что берут против такого состава, у тебя было.", "You had everything players buy against such a lineup."), Ui.Text, Theme.Muted, 0, y, width);
        y += Blocks.Items(g, _settings.DataDir, match.Items, 0, y, width, false, true, g == null ? _tips : null) + Theme.S(8);

        if (match is { Me: { } me, Rivals: { } rivals })
        {
            y += Caption(g, L.T($"ИТОГ ЛИНИИ К {Ui.Clock(report.SnapshotSeconds)}", $"LANE RESULT BY {Ui.Clock(report.SnapshotSeconds)}") + " · " + match.LaneName.ToUpperInvariant(), y, width);
            var rows = new List<BarRow>
            {
                Compare(L.T("Души", "Souls"), me.Souls, rivals.Souls, true),
                Compare(L.T("Урон по героям", "Hero damage"), me.Damage, rivals.Damage, true),
                Compare(L.T("Крипы", "Troopers"), me.Creeps, rivals.Creeps, true),
                Compare(L.T("Денаи", "Denies"), me.Denies, rivals.Denies, true),
                Compare(L.T("Смерти", "Deaths"), me.Deaths, rivals.Deaths, false),
                Compare(L.T("Урон по тебе", "Damage taken"), me.DamageTaken, rivals.DamageTaken, false),
            };
            y += Blocks.Bars(g, rows, 0, y, width, Theme.S(130), Theme.S(120));
            y += Theme.S(4) + Blocks.Text(g, L.T("Твоё : среднее двух соперников. Шкала за чертой — ты впереди.", "Yours : average of the two enemies. A bar past the mark — you are ahead."), Ui.Small, Theme.Muted, 0, y + Theme.S(4), width);
            y += Theme.S(14);
        }

        y += Caption(g, L.T("ЧЕМ УБИВАЛИ", "WHAT KILLED YOU"), y, width);
        if (match.Kinds.Count > 0) y += Blocks.Kinds(g, match.Kinds, match.Causes, 0, y, width, true);
        else y += Blocks.Text(g, match.Deaths == 0 ? L.T("В этом матче ты не умирал.", "You did not die in this match.") : L.T("Данных о смертельном уроне в этом матче нет.", "No lethal damage data for this match."), Ui.Text, Theme.Muted, 0, y, width);
        y += Theme.S(12);

        y += Caption(g, L.T("ТВОИ ПОКУПКИ · ТУСКЛЫЕ ПРОДАНЫ ИЛИ УЛУЧШЕНЫ", "YOUR PURCHASES · DIMMED: SOLD OR UPGRADED"), y, width);
        if (match.Bought.Count == 0) y += Blocks.Text(g, L.T("Покупок в данных матча нет.", "No purchases in the match data."), Ui.Text, Theme.Muted, 0, y, width);
        else y += Blocks.Bought(g, _settings.DataDir, match.Bought, 0, y, width);
        if (match.Enemies.Count == 0) return y;

        y += Theme.S(14);
        y += Caption(g, L.T("ВРАГИ И ПРЕДМЕТЫ ПРОТИВ КАЖДОГО", "ENEMIES AND ITEMS AGAINST EACH"), y, width);
        foreach (var enemy in match.Enemies) y += Killer(g, enemy, y, width, "", L.T("Особых предметов против него не берут.", "No special items are bought against this hero."), true) + Theme.S(6);
        return y;
    }

    static int Caption(Graphics? g, string text, int y, int width)
    {
        return Blocks.Section(g, text, 0, y, width);
    }

    static BarRow Compare(string label, double mine, double theirs, bool moreIsBetter)
    {
        var sum = mine + theirs;
        var share = sum <= 0 ? 50 : 100 * (moreIsBetter ? mine : theirs) / sum;
        var ahead = moreIsBetter ? mine >= theirs : mine <= theirs;
        return new BarRow(label, share, ahead ? Theme.Good : Theme.Error, $"{Number(mine)} : {Number(theirs)}", ahead ? Tone.Good : Tone.Bad, true);
    }

    static string Number(double value)
    {
        return value >= 100 ? Math.Round(value).ToString("N0", L.Culture) : value.ToString("0.#", L.Culture);
    }
}

static class HeroPainter
{
    public static void Draw(Graphics g, Rectangle bounds, Image? image, string name, Color? back = null)
    {
        Ui.Fill(g, bounds, back ?? Theme.Frame);
        if (image != null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(image, bounds);
            return;
        }
        TextRenderer.DrawText(g, name.Length > 0 ? name[..1] : "?", Ui.Strong, bounds, Theme.SideMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}
