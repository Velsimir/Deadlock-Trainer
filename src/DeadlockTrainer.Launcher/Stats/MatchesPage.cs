using System.Drawing.Drawing2D;

namespace DeadlockTrainer.Launcher;

public sealed class MatchesPage : PageBase
{
    readonly Label _empty = new() { UseMnemonic = false, Font = new Font("Segoe UI", 11f), ForeColor = Theme.Muted };
    readonly Panel _listPanel = new() { AutoScroll = true, BackColor = Theme.Back };
    readonly Panel _detailPanel = new() { AutoScroll = true, BackColor = Theme.Back };
    readonly MatchListView _list;
    readonly MatchDetailView _detail;
    readonly Picker _hero = new(L.T("Герой", "Hero"));
    readonly Picker _lane = new(L.T("Линия", "Lane"));
    readonly Picker _mode = new(L.T("Режим", "Mode"));
    readonly Picker _result = new(L.T("Итог", "Result"));
    StatsReport? _full;
    StatsData? _data;
    StatsReport? _report;

    public MatchesPage(LauncherSettings settings) : base(L.T("Матчи", "Matches"))
    {
        foreach (var (picker, width) in new[] { (_hero, 190), (_lane, 150), (_mode, 150), (_result, 160) })
        {
            picker.Width = Theme.S(width);
            picker.Changed += Apply;
            Controls.Add(picker);
        }
        Controls.Add(_empty);

        Ui.DarkScroll(_listPanel);
        _list = new MatchListView(settings);
        _list.SelectionChanged += ShowSelected;
        _listPanel.Controls.Add(_list);
        Controls.Add(_listPanel);

        Ui.DarkScroll(_detailPanel);
        _detail = new MatchDetailView(settings);
        _detailPanel.Controls.Add(_detail);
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

        var height = Height - top - Theme.S(14);
        var listWidth = Math.Clamp(Inner * 38 / 100, Theme.S(316), Theme.S(420));
        var gap = Theme.S(16);
        var bar = SystemInformation.VerticalScrollBarWidth + Theme.S(6);
        _listPanel.SetBounds(Pad, top, listWidth, height);
        _list.Width = listWidth - bar;
        _detailPanel.SetBounds(Pad + listWidth + gap, top, Inner - listWidth - gap, height);
        _detail.Fit(_detailPanel.Width - bar);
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
        if (bottom) _detailPanel.AutoScrollPosition = new Point(0, _detail.Height);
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
        Subtitle(_full == null ? "" : filtered ? L.T($"{_report!.MatchList.Count} из {_full.MatchList.Count}", $"{_report!.MatchList.Count} of {_full.MatchList.Count}") : Ui.Matches(_full.MatchList.Count));
        _listPanel.AutoScrollPosition = Point.Empty;
        _list.Display(has ? _report : null, filtered ? L.T("Отобранные матчи", "Selected matches") : L.T("Все матчи", "All matches"));
        ShowSelected();
    }

    void ShowSelected()
    {
        if (_report is not { MatchList.Count: > 0 }) return;
        _detailPanel.AutoScrollPosition = Point.Empty;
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
        if (Parent is ScrollableControl panel)
        {
            var top = _selected * Row;
            var offset = -panel.AutoScrollPosition.Y;
            if (top < offset) panel.AutoScrollPosition = new Point(0, top);
            else if (top + Row > offset + panel.ClientSize.Height) panel.AutoScrollPosition = new Point(0, top + Row - panel.ClientSize.Height);
        }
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
        g.Clear(Theme.Back);

        var first = Math.Max(0, e.ClipRectangle.Top / Row);
        var last = Math.Min(_matches.Count, e.ClipRectangle.Bottom / Row);
        for (var i = first; i <= last; i++)
        {
            var y = i * Row;
            var bounds = new Rectangle(0, y + Theme.S(2), Width - 1, Row - Theme.S(4));
            if (i == _selected || _rows[i] > 0f) Ui.Card(g, bounds, i == _selected ? Motion.Mix(Theme.Card, Theme.CardHover, _rows[i] * 0.4f) : Motion.Mix(Theme.Back, Theme.Card, _rows[i] * 0.75f));
            if (i == _selected)
            {
                using var gold = new SolidBrush(Theme.Gold);
                g.FillRectangle(gold, 0, y + Theme.S(8), Theme.S(3), Row - Theme.S(16));
            }

            if (i == 0)
            {
                TextRenderer.DrawText(g, _title, Ui.Strong, new Point(Theme.S(14), y + Theme.S(7)), Theme.Text, Ui.Raw);
                TextRenderer.DrawText(g, L.T("Кто убивает чаще и что покупать", "Who kills you most and what to buy"), Ui.Small, new Rectangle(Theme.S(14), y + Theme.S(26), Width - Theme.S(20), Theme.S(18)), Theme.Muted, Ui.Plain);
                continue;
            }

            var match = _matches[i - 1];
            var size = Theme.S(32);
            HeroPainter.Draw(g, new Rectangle(Theme.S(12), y + (Row - size) / 2, size, size), Pictures.Hero(_settings.DataDir, match.HeroId), match.Hero);
            var x = Theme.S(54);
            var right = Theme.S(92);
            TextRenderer.DrawText(g, match.Hero, Ui.Strong, new Rectangle(x, y + Theme.S(7), Width - x - right, Theme.S(18)), Theme.Text, Ui.Plain);
            var day = DateTimeOffset.FromUnixTimeSeconds(match.StartTime).LocalDateTime;
            var lane = match.LaneName.Length > 0 ? $" · {match.LaneName}" : "";
            TextRenderer.DrawText(g, $"{day:dd.MM}{lane} · {Mode(match)}", Ui.Small, new Rectangle(x, y + Theme.S(26), Width - x - right, Theme.S(18)), Theme.Muted, Ui.Plain);
            var edge = new Rectangle(Width - right - Theme.S(10), y + Theme.S(7), right, Theme.S(18));
            TextRenderer.DrawText(g, MatchListView.Result(match), Ui.Strong, edge, match.Win ? Theme.AccentHover : Theme.Error, Ui.Raw | TextFormatFlags.Right);
            edge.Y = y + Theme.S(26);
            TextRenderer.DrawText(g, $"{match.Kills}/{match.Deaths}/{match.Assists}", Ui.Small, edge, Theme.Muted, Ui.Raw | TextFormatFlags.Right);
        }
    }
}

sealed class MatchDetailView : Control
{
    readonly LauncherSettings _settings;
    StatsReport? _report;
    MatchReport? _match;

    public MatchDetailView(LauncherSettings settings)
    {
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
        g.Clear(Theme.Back);
        Arrange(g);
    }

    int Arrange(Graphics? g)
    {
        if (_report == null) return Theme.S(10);
        return (_match == null ? Overall(g, _report) : Match(g, _report, _match)) + Theme.S(12);
    }

    int Overall(Graphics? g, StatsReport report)
    {
        var width = Width;
        var y = Theme.S(4);
        y += Blocks.Text(g, L.T("Кто убивает чаще всего", "Who kills you most"), Ui.Heading, Theme.Text, 0, y, width) + Theme.S(4);
        y += Blocks.Text(g, L.T($"Доля смертельного урона по тебе за {Ui.Matches(report.MatchList.Count)}. Предметы — те, что на твоём герое берут против него заметно чаще обычного: все игроки, последние 30 дней.", $"Share of lethal damage to you over {Ui.Matches(report.MatchList.Count)}. The items are those bought on your hero against this one clearly more often than usual: all players, last 30 days."), Ui.Small, Theme.Muted, 0, y, width);
        if (report.Killers.Count == 0) return y + Theme.S(12) + Blocks.Text(g, L.T("Данных о смертях нет.", "No death data."), Ui.Text, Theme.Muted, 0, y + Theme.S(12), width);

        foreach (var killer in report.Killers) y += Killer(g, killer, y, width, Ui.InMatches(killer.Matches), L.T("Статистики предметов против этого героя пока нет.", "No item statistics against this hero yet."));
        return y;
    }

    int Killer(Graphics? g, KillerReport killer, int top, int width, string where, string nothing)
    {
        var y = top + Theme.S(18);
        if (g != null && Blocks.Seen(g, top, Theme.S(66)))
        {
            using var line = new Pen(Theme.Border);
            g.DrawLine(line, 0, y - Theme.S(8), width, y - Theme.S(8));
            var icon = Theme.S(40);
            HeroPainter.Draw(g, new Rectangle(0, y, icon, icon), Pictures.Hero(_settings.DataDir, killer.HeroId), killer.Hero);
            var x = icon + Theme.S(12);
            var share = Theme.S(70);
            TextRenderer.DrawText(g, killer.Hero, Ui.Heading, new Rectangle(x, y - Theme.S(2), width - x - share, Theme.S(26)), Theme.Text, Ui.Plain);
            TextRenderer.DrawText(g, $"{killer.Percent:0}%", Ui.Heading, new Rectangle(width - share, y - Theme.S(2), share, Theme.S(26)), Theme.Gold, Ui.Raw | TextFormatFlags.Right);
            var kinds = killer.Kinds.Count == 0 ? L.T("тебя не убивал", "did not kill you") : string.Join(", ", killer.Kinds.Select(k => $"{k.Title} {k.Percent:0}%"));
            TextRenderer.DrawText(g, where.Length > 0 ? $"{where} · {kinds}" : kinds, Ui.Small, new Rectangle(x, y + Theme.S(24), width - x, Theme.S(18)), Theme.Muted, Ui.Plain);
        }
        y += Theme.S(48);
        if (killer.Causes.Count > 0) y += Blocks.Text(g, L.T("Чаще всего: ", "Most often: ") + string.Join("; ", killer.Causes.Select(c => $"{c.Name} {c.Percent:0}%")) + ".", Ui.Small, Theme.Muted, 0, y, width) + Theme.S(8);
        y += Correct(g, killer.Correct, y, width);
        if (killer.Items.Count > 0) y += Blocks.Items(g, _settings.DataDir, killer.Items, 0, y, width, false);
        else if (killer.Correct.Length == 0) y += Blocks.Text(g, nothing, Ui.Small, Theme.Muted, 0, y, width) + Theme.S(4);
        return y - top;
    }

    static int Correct(Graphics? g, string items, int y, int width)
    {
        return items.Length == 0 ? 0 : Blocks.Text(g, L.T("Верно купил: ", "Bought right: ") + items + ".", Ui.Text, Theme.AccentHover, 0, y, width) + Theme.S(8);
    }

    int Match(Graphics? g, StatsReport report, MatchReport match)
    {
        var width = Width;
        var y = Theme.S(4);
        if (g != null)
        {
            var icon = Theme.S(44);
            HeroPainter.Draw(g, new Rectangle(0, y, icon, icon), Pictures.Hero(_settings.DataDir, match.HeroId), match.Hero);
            var x = icon + Theme.S(12);
            var result = Theme.S(130);
            TextRenderer.DrawText(g, match.Hero, Ui.Heading, new Rectangle(x, y - Theme.S(1), width - x - result, Theme.S(26)), Theme.Text, Ui.Plain);
            TextRenderer.DrawText(g, MatchListView.Result(match), Ui.Heading, new Rectangle(width - result, y - Theme.S(1), result, Theme.S(26)), match.Win ? Theme.AccentHover : Theme.Error, Ui.Raw | TextFormatFlags.Right);
            var day = DateTimeOffset.FromUnixTimeSeconds(match.StartTime).LocalDateTime;
            var accuracy = match.Accuracy > 0 ? L.T($" · меткость по героям {match.Accuracy:0}%", $" · hero accuracy {match.Accuracy:0}%") : "";
            TextRenderer.DrawText(g, $"{day:dd.MM.yyyy HH:mm} · {MatchListView.Mode(match)} · {L.T("КДА", "KDA")} {match.Kills}/{match.Deaths}/{match.Assists}{accuracy}", Ui.Small, new Rectangle(x, y + Theme.S(26), width - x, Theme.S(18)), Theme.Muted, Ui.Plain);
        }
        y += Theme.S(56);

        if (!match.Details) return y + Blocks.Text(g, L.T("Подробностей этого матча на сайте нет: известны только итог и КДА.", "The site has no details for this match: only the result and KDA are known."), Ui.Text, Theme.Muted, 0, y, width);

        y += Caption(g, L.T("ЧТО КУПИТЬ В ЭТОЙ ИГРЕ", "WHAT TO BUY IN THIS GAME"), y, width);
        y += Correct(g, match.Correct, y, width);
        if (!match.Lineup) y += Blocks.Text(g, match.Items.Count > 0 ? L.T("Явного совета против этого состава нет. Общая защита от того, чем убивали чаще:", "No clear advice against this lineup. General protection from what killed you most:") : L.T("Явного совета против этого состава нет.", "No clear advice against this lineup."), Ui.Small, Theme.Muted, 0, y, width) + Theme.S(8);
        else if (match.Items.Count == 0) y += Blocks.Text(g, L.T("Всё, что берут против такого состава, у тебя было.", "You had everything players buy against such a lineup."), Ui.Text, Theme.Muted, 0, y, width);
        y += Blocks.Items(g, _settings.DataDir, match.Items, 0, y, width, false) + Theme.S(12);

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
            y += Blocks.Bars(g, rows, 0, y, width, Theme.S(130), Theme.S(132));
            y += Theme.S(4) + Blocks.Text(g, L.T("Числа: твоё и среднее двух соперников по линии. Шкала правее черты — ты впереди.", "Numbers: yours and the average of the two lane enemies. A bar past the mark means you are ahead."), Ui.Small, Theme.Muted, 0, y + Theme.S(4), width);
            y += Theme.S(18);
        }

        y += Caption(g, L.T("ЧЕМ УБИВАЛИ", "WHAT KILLED YOU"), y, width);
        if (match.Kinds.Count > 0) y += Blocks.Kinds(g, match.Kinds, match.Causes, 0, y, width);
        else y += Blocks.Text(g, match.Deaths == 0 ? L.T("В этом матче ты не умирал.", "You did not die in this match.") : L.T("Данных о смертельном уроне в этом матче нет.", "No lethal damage data for this match."), Ui.Text, Theme.Muted, 0, y, width);
        y += Theme.S(18);

        y += Caption(g, L.T("ТВОИ ПОКУПКИ · ВРЕМЯ ПОКУПКИ, ТУСКЛЫЕ — ПРОДАНЫ ИЛИ УЛУЧШЕНЫ", "YOUR PURCHASES · BUY TIME, DIMMED ONES WERE SOLD OR UPGRADED"), y, width);
        if (match.Bought.Count == 0) y += Blocks.Text(g, L.T("Покупок в данных матча нет.", "No purchases in the match data."), Ui.Text, Theme.Muted, 0, y, width);
        else y += Blocks.Bought(g, _settings.DataDir, match.Bought, 0, y, width);
        if (match.Enemies.Count == 0) return y;

        y += Theme.S(14);
        y += Caption(g, L.T("ВРАГИ · ДОЛЯ СМЕРТЕЛЬНОГО УРОНА ПО ТЕБЕ И ПРЕДМЕТЫ ПРОТИВ КАЖДОГО", "ENEMIES · SHARE OF LETHAL DAMAGE TO YOU AND ITEMS AGAINST EACH"), y, width);
        foreach (var enemy in match.Enemies) y += Killer(g, enemy, y, width, "", L.T($"На герое {match.Hero} против него ничего не берут заметно чаще обычного.", $"On {match.Hero} nothing is bought against this hero clearly more often than usual."));
        return y;
    }

    static int Caption(Graphics? g, string text, int y, int width)
    {
        return Blocks.Text(g, text, Ui.Caps, Theme.Muted, 0, y, width) + Theme.S(8);
    }

    static BarRow Compare(string label, double mine, double theirs, bool moreIsBetter)
    {
        var sum = mine + theirs;
        var share = sum <= 0 ? 50 : 100 * (moreIsBetter ? mine : theirs) / sum;
        var ahead = moreIsBetter ? mine >= theirs : mine <= theirs;
        return new BarRow(label, share, ahead ? Theme.AccentHover : Theme.Error, $"{Number(mine)} : {Number(theirs)}", null, true);
    }

    static string Number(double value)
    {
        return value >= 100 ? Math.Round(value).ToString("N0", L.Culture) : value.ToString("0.#", L.Culture);
    }
}

static class HeroPainter
{
    public static void Draw(Graphics g, Rectangle bounds, Image? image, string name)
    {
        Ui.Card(g, bounds, Theme.Track);
        if (image != null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            using var clip = Ui.Round(bounds, Theme.Radius);
            var state = g.Save();
            g.SetClip(clip, CombineMode.Intersect);
            g.DrawImage(image, bounds);
            g.Restore(state);
            return;
        }
        TextRenderer.DrawText(g, name.Length > 0 ? name[..1] : "?", Ui.Strong, bounds, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}
