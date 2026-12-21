using System.Drawing.Drawing2D;
using System.Globalization;

namespace DeadlockTrainer.Launcher;

public sealed class MatchesPage : Control
{
    const string NoReport = "Сначала загрузи статистику в разделе «Статистика» — список матчей появится здесь.";
    const string OldReport = "Нажми «Обновить» в разделе «Статистика» — список матчей появится здесь.";
    const string NoMatches = "По этому отбору матчей нет.";

    readonly Label _count = new();
    readonly Label _empty = new();
    readonly Panel _listPanel = new();
    readonly Panel _detailPanel = new();
    readonly MatchListView _list;
    readonly MatchDetailView _detail;
    readonly Picker _hero = new("Герой");
    readonly Picker _lane = new("Линия");
    readonly Picker _mode = new("Режим");
    readonly Picker _result = new("Итог");
    StatsReport? _full;
    StatsData? _data;
    StatsReport? _report;

    public MatchesPage(LauncherSettings settings, Size size, int padding)
    {
        Size = size;
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        var inner = size.Width - padding * 2;

        Controls.Add(new Label { Text = "Матчи", Font = Ui.Title, AutoSize = true, Location = new Point(padding - Theme.S(4), Theme.S(14)) });

        var left = padding + Theme.S(128);
        foreach (var (picker, width) in new[] { (_hero, 176), (_lane, 136), (_mode, 132), (_result, 140) })
        {
            picker.Size = new Size(Theme.S(width), Theme.S(26));
            picker.Location = new Point(left, Theme.S(24));
            picker.Changed += Apply;
            left += picker.Width + Theme.S(8);
            Controls.Add(picker);
        }

        _count.ForeColor = Theme.Muted;
        _count.Font = Ui.Small;
        _count.TextAlign = ContentAlignment.MiddleRight;
        _count.Location = new Point(left, Theme.S(24));
        _count.Size = new Size(padding + inner - left, Theme.S(26));
        Controls.Add(_count);

        _empty.Font = new Font("Segoe UI", 11f);
        _empty.ForeColor = Theme.Muted;
        _empty.Location = new Point(padding, Theme.S(90));
        _empty.Size = new Size(Math.Min(inner, Theme.S(620)), Theme.S(80));
        Controls.Add(_empty);

        var top = Theme.S(66);
        var height = size.Height - top - Theme.S(14);
        var listWidth = Theme.S(316);
        var gap = Theme.S(16);
        var bar = SystemInformation.VerticalScrollBarWidth + Theme.S(6);

        _listPanel.Location = new Point(padding, top);
        _listPanel.Size = new Size(listWidth, height);
        _listPanel.AutoScroll = true;
        _listPanel.BackColor = Theme.Back;
        Ui.DarkScroll(_listPanel);
        _list = new MatchListView(settings) { Width = listWidth - bar };
        _list.SelectionChanged += ShowSelected;
        _listPanel.Controls.Add(_list);
        Controls.Add(_listPanel);

        _detailPanel.Location = new Point(padding + listWidth + gap, top);
        _detailPanel.Size = new Size(inner - listWidth - gap, height);
        _detailPanel.AutoScroll = true;
        _detailPanel.BackColor = Theme.Back;
        Ui.DarkScroll(_detailPanel);
        _detail = new MatchDetailView(settings) { Width = _detailPanel.Width - bar };
        _detailPanel.Controls.Add(_detail);
        Controls.Add(_detailPanel);
    }

    public void Display(StatsReport? full, StatsData? data)
    {
        _full = full is { MatchList.Count: > 0 } ? full : null;
        _data = _full == null ? null : data;
        _empty.Text = full is { Matches: > 0 } ? OldReport : NoReport;
        _hero.SetOptions(new[] { ("все", "0") }.Concat(_data?.Heroes() ?? []), "0");
        _lane.SetOptions(new[] { ("все", "0") }.Concat(_data?.Lanes() ?? []), "0");
        _mode.SetOptions([("все", "0"), ("рейтинг", MatchFilter.Ranked.ToString()), ("обычные", MatchFilter.Normal.ToString())], "0");
        _result.SetOptions([("все", "0"), ("победы", MatchFilter.Win.ToString()), ("поражения", MatchFilter.Loss.ToString())], "0");
        foreach (var picker in new[] { _hero, _lane, _mode, _result }) picker.Visible = _data != null;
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
        if (_full != null && !has) _empty.Text = NoMatches;
        _count.Text = _full == null ? "" : filtered ? $"{_report!.MatchList.Count} из {_full.MatchList.Count}" : Ui.Matches(_full.MatchList.Count);
        _listPanel.AutoScrollPosition = Point.Empty;
        _list.Display(has ? _report : null, filtered ? "Отобранные матчи" : "Все матчи");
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
    int _selected;
    int _hover = -1;

    public MatchListView(LauncherSettings settings)
    {
        _settings = settings;
        DoubleBuffered = true;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
    }

    public event Action? SelectionChanged;

    public int Selected => _selected;

    public void Display(StatsReport? report, string title)
    {
        _matches = report?.MatchList ?? new List<MatchReport>();
        _title = title;
        _selected = 0;
        _hover = -1;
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
        var index = e.Y / Row;
        if (index != _hover)
        {
            _hover = index;
            Invalidate();
        }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = -1;
        Invalidate();
        base.OnMouseLeave(e);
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
            if (i == _selected || i == _hover) Ui.Card(g, bounds, i == _selected ? Theme.Card : Theme.CardDisabled);
            if (i == _selected)
            {
                using var gold = new SolidBrush(Theme.Gold);
                g.FillRectangle(gold, 0, y + Theme.S(8), Theme.S(3), Row - Theme.S(16));
            }

            if (i == 0)
            {
                TextRenderer.DrawText(g, _title, Ui.Strong, new Point(Theme.S(14), y + Theme.S(7)), Theme.Text, TextFormatFlags.NoPadding);
                TextRenderer.DrawText(g, "Кто убивает чаще и что покупать", Ui.Small, new Rectangle(Theme.S(14), y + Theme.S(26), Width - Theme.S(20), Theme.S(18)), Theme.Muted, Ui.Plain);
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
            TextRenderer.DrawText(g, $"{day:dd.MM}{lane} · {(match.Ranked ? "рейтинг" : "обычный")}", Ui.Small, new Rectangle(x, y + Theme.S(26), Width - x - right, Theme.S(18)), Theme.Muted, Ui.Plain);
            var edge = new Rectangle(Width - right - Theme.S(10), y + Theme.S(7), right, Theme.S(18));
            TextRenderer.DrawText(g, match.Win ? "Победа" : "Поражение", Ui.Strong, edge, match.Win ? Theme.AccentHover : Theme.Error, TextFormatFlags.NoPadding | TextFormatFlags.Right);
            edge.Y = y + Theme.S(26);
            TextRenderer.DrawText(g, $"{match.Kills}/{match.Deaths}/{match.Assists}", Ui.Small, edge, Theme.Muted, TextFormatFlags.NoPadding | TextFormatFlags.Right);
        }
    }
}

sealed class MatchDetailView : Control
{
    static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");

    readonly LauncherSettings _settings;
    StatsReport? _report;
    MatchReport? _match;

    public MatchDetailView(LauncherSettings settings)
    {
        _settings = settings;
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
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
        y += Blocks.Text(g, "Кто убивает чаще всего", Ui.Heading, Theme.Text, 0, y, width) + Theme.S(4);
        y += Blocks.Text(g, $"Доля смертельного урона по тебе за {Ui.Matches(report.MatchList.Count)}. Предметы — те, что на твоём герое берут против него заметно чаще обычного: все игроки, последние 30 дней.", Ui.Small, Theme.Muted, 0, y, width);
        if (report.Killers.Count == 0) return y + Theme.S(12) + Blocks.Text(g, "Данных о смертях нет.", Ui.Text, Theme.Muted, 0, y + Theme.S(12), width);

        foreach (var killer in report.Killers)
        {
            y += Theme.S(18);
            if (g != null)
            {
                using var line = new Pen(Theme.Border);
                g.DrawLine(line, 0, y - Theme.S(8), width, y - Theme.S(8));
                var icon = Theme.S(40);
                HeroPainter.Draw(g, new Rectangle(0, y, icon, icon), Pictures.Hero(_settings.DataDir, killer.HeroId), killer.Hero);
                var x = icon + Theme.S(12);
                var share = Theme.S(70);
                TextRenderer.DrawText(g, killer.Hero, Ui.Heading, new Rectangle(x, y - Theme.S(2), width - x - share, Theme.S(26)), Theme.Text, Ui.Plain);
                TextRenderer.DrawText(g, $"{killer.Percent:0}%", Ui.Heading, new Rectangle(width - share, y - Theme.S(2), share, Theme.S(26)), Theme.Gold, TextFormatFlags.NoPadding | TextFormatFlags.Right);
                var kinds = string.Join(", ", killer.Kinds.Select(k => $"{k.Title} {k.Percent:0}%"));
                TextRenderer.DrawText(g, $"{Ui.InMatches(killer.Matches)} · {kinds}", Ui.Small, new Rectangle(x, y + Theme.S(24), width - x, Theme.S(18)), Theme.Muted, Ui.Plain);
            }
            y += Theme.S(48);
            if (killer.Causes.Count > 0) y += Blocks.Text(g, "Чаще всего: " + string.Join("; ", killer.Causes.Select(c => $"{c.Name} {c.Percent:0}%")) + ".", Ui.Small, Theme.Muted, 0, y, width) + Theme.S(8);
            if (killer.Items.Count == 0) y += Blocks.Text(g, "Статистики предметов против этого героя пока нет.", Ui.Text, Theme.Muted, 0, y, width);
            else y += Blocks.Items(g, _settings.DataDir, killer.Items, 0, y, width, false);
        }
        return y;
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
            TextRenderer.DrawText(g, match.Win ? "Победа" : "Поражение", Ui.Heading, new Rectangle(width - result, y - Theme.S(1), result, Theme.S(26)), match.Win ? Theme.AccentHover : Theme.Error, TextFormatFlags.NoPadding | TextFormatFlags.Right);
            var day = DateTimeOffset.FromUnixTimeSeconds(match.StartTime).LocalDateTime;
            var accuracy = match.Accuracy > 0 ? $" · меткость по героям {match.Accuracy:0}%" : "";
            TextRenderer.DrawText(g, $"{day:dd.MM.yyyy HH:mm} · {(match.Ranked ? "рейтинг" : "обычный")} · КДА {match.Kills}/{match.Deaths}/{match.Assists}{accuracy}", Ui.Small, new Rectangle(x, y + Theme.S(26), width - x, Theme.S(18)), Theme.Muted, Ui.Plain);
        }
        y += Theme.S(56);

        if (!match.Details) return y + Blocks.Text(g, "Подробностей этого матча на сайте нет: известны только итог и КДА.", Ui.Text, Theme.Muted, 0, y, width);

        if (match is { Me: { } me, Rivals: { } rivals })
        {
            y += Caption(g, $"ИТОГ ЛИНИИ К {Ui.Clock(report.SnapshotSeconds)} · {match.LaneName.ToUpperInvariant()}", y, width);
            var rows = new List<BarRow>
            {
                Compare("Души", me.Souls, rivals.Souls, true),
                Compare("Урон по героям", me.Damage, rivals.Damage, true),
                Compare("Крипы", me.Creeps, rivals.Creeps, true),
                Compare("Денаи", me.Denies, rivals.Denies, true),
                Compare("Смерти", me.Deaths, rivals.Deaths, false),
                Compare("Урон по тебе", me.DamageTaken, rivals.DamageTaken, false),
            };
            y += Blocks.Bars(g, rows, 0, y, width, Theme.S(130), Theme.S(132));
            y += Theme.S(4) + Blocks.Text(g, "Числа: твоё и среднее двух соперников по линии. Шкала правее черты — ты впереди.", Ui.Small, Theme.Muted, 0, y + Theme.S(4), width);
            y += Theme.S(18);
        }

        y += Caption(g, "КТО УБИВАЛ", y, width);
        if (match.Killers.Count == 0)
        {
            y += Blocks.Text(g, match.Deaths == 0 ? "В этом матче ты не умирал." : "Данных о смертельном уроне в этом матче нет.", Ui.Text, Theme.Muted, 0, y, width);
        }
        else
        {
            y += Blocks.Bars(g, match.Killers.Select(k => new BarRow(k.Hero, k.Percent, Theme.Gold, $"{k.Percent:0}%", Pictures.Hero(_settings.DataDir, k.HeroId))).ToList(), 0, y, width, Theme.S(190), Theme.S(52));
            y += Theme.S(18);

            y += Caption(g, "ЧЕМ УБИВАЛИ", y, width);
            y += Blocks.Kinds(g, match.Kinds, match.Causes, 0, y, width);
            y += Theme.S(18);

            y += Caption(g, "ЧТО ПОКУПАТЬ", y, width) - Theme.S(4);
            if (match.Items.Count == 0) y += Theme.S(4) + Blocks.Text(g, "Подсказать нечего.", Ui.Text, Theme.Muted, 0, y + Theme.S(4), width);
            else y += Blocks.Items(g, _settings.DataDir, match.Items, 0, y, width, true);
        }

        y += Theme.S(18);
        y += Caption(g, "ТВОИ ПОКУПКИ · ВРЕМЯ ПОКУПКИ, ТУСКЛЫЕ — ПРОДАНЫ ИЛИ УЛУЧШЕНЫ", y, width);
        if (match.Bought.Count == 0) return y + Blocks.Text(g, "Покупок в данных матча нет.", Ui.Text, Theme.Muted, 0, y, width);
        return y + Blocks.Bought(g, _settings.DataDir, match.Bought, 0, y, width);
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
        return value >= 100 ? Math.Round(value).ToString("N0", Russian) : value.ToString("0.#", Russian);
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
            using var clip = Ui.Round(bounds, Theme.S(6));
            var state = g.Save();
            g.SetClip(clip, CombineMode.Intersect);
            g.DrawImage(image, bounds);
            g.Restore(state);
            return;
        }
        TextRenderer.DrawText(g, name.Length > 0 ? name[..1] : "?", Ui.Strong, bounds, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}
