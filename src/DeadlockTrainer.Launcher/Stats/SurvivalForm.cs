using System.Drawing.Drawing2D;

namespace DeadlockTrainer.Launcher;

public sealed class SurvivalForm : FrameForm
{
    SurvivalForm(LauncherSettings settings, SurvivalContent content) : base(false, Theme.Card)
    {
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) Close();
        };

        var view = new SurvivalView(settings, content) { Width = Theme.S(680) };
        view.Height = view.Arrange(null);
        var limit = Theme.S(680);
        var panel = new ScrollSheet(view);
        var client = new Size(view.Width + panel.Width - panel.Room, Theme.BarHeight + Math.Min(view.Height + Theme.S(20), limit));
        panel.SetBounds(0, Theme.BarHeight, client.Width, client.Height - Theme.BarHeight);
        Controls.Add(panel);
        Size = OuterSize(client);
    }

    public static SurvivalForm Overall(LauncherSettings settings, StatsReport report)
    {
        return new SurvivalForm(settings, new SurvivalContent
        {
            Title = L.T("От чего умираю", "What kills me"),
            Subtitle = L.T($"Последние {Ui.Matches(report.Matches)} · смертельный урон за весь матч", $"Last {Ui.Matches(report.Matches)} · lethal damage over the whole match"),
            KillsCaption = L.T("ЧТО УБИВАЕТ", "WHAT KILLS YOU"),
            Kinds = report.DeathKinds,
            Causes = report.DeathCauses,
            Items = report.DeathItems,
        });
    }

    public static SurvivalForm ForLane(LauncherSettings settings, Advice advice, int snapshotSeconds)
    {
        var time = $"{snapshotSeconds / 60}:{snapshotSeconds % 60:00}";
        return new SurvivalForm(settings, new SurvivalContent
        {
            Title = advice.Title,
            Subtitle = string.Join(" ", advice.Reasons),
            KillsCaption = L.T($"ЧТО УБИВАЕТ ДО {time}", $"WHAT KILLS YOU BEFORE {time}"),
            Kinds = advice.Kinds,
            Causes = advice.Causes,
            Items = advice.Items,
        });
    }
}

sealed class SurvivalContent
{
    public string Title { get; init; } = "";
    public string Subtitle { get; init; } = "";
    public string KillsCaption { get; init; } = "";
    public List<KindShare> Kinds { get; init; } = new();
    public List<DeathCause> Causes { get; init; } = new();
    public List<DefenseItem> Items { get; init; } = new();
}

sealed class SurvivalView : Control
{
    readonly LauncherSettings _settings;
    readonly SurvivalContent _content;
    readonly HoverTips _tips;

    public SurvivalView(LauncherSettings settings, SurvivalContent content)
    {
        _settings = settings;
        _content = content;
        _tips = new HoverTips(this);
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Card);
        Arrange(g);
    }

    public int Arrange(Graphics? g)
    {
        var pad = Theme.S(10);
        var inner = Width - pad * 2;
        if (g == null) _tips.Clear();
        var y = Theme.S(4);

        var share = _content.Kinds.Count == 0 ? 0 : Theme.S(150);
        var text = inner - Theme.S(34) - share;
        var title = Blocks.Text(null, _content.Title, Ui.Title, Theme.DarkText, 0, 0, text);
        var subtitle = Blocks.Text(null, _content.Subtitle, Ui.Text, Theme.SideMuted, 0, 0, text);
        var header = Math.Max(Theme.S(76), title + subtitle + Theme.S(28));
        if (g != null && Blocks.Seen(g, y, header))
        {
            Ui.Fill(g, new Rectangle(pad, y, inner, header), Theme.Side);
            Blocks.Text(g, _content.Title, Ui.Title, Theme.DarkText, pad + Theme.S(16), y + Theme.S(11), text);
            Blocks.Text(g, _content.Subtitle, Ui.Text, Theme.SideMuted, pad + Theme.S(17), y + Theme.S(15) + title, text);
            if (_content.Kinds.Count > 0)
            {
                var right = new Rectangle(pad + inner - share - Theme.S(16), y + Theme.S(9), share, Theme.S(40));
                TextRenderer.DrawText(g, $"{_content.Kinds[0].Percent:0}%", Ui.Huge, right, Theme.DarkBad, Ui.Raw | TextFormatFlags.Right);
                TextRenderer.DrawText(g, DamageKind.Short(_content.Kinds[0].Kind), Ui.Text, new Rectangle(right.X, right.Bottom, share, Theme.S(20)), Theme.DarkText, Ui.Raw | TextFormatFlags.Right);
            }
        }
        y += header + Theme.S(14);

        y += Blocks.Section(g, _content.KillsCaption, pad, y, inner);
        if (_content.Kinds.Count == 0) y += Blocks.Text(g, L.T("Смертей в этих данных нет.", "No deaths in this data."), Ui.Text, Theme.Muted, pad, y, inner);
        else y += Blocks.Kinds(g, _content.Kinds, _content.Causes, pad, y, inner, true);

        y += Theme.S(10);
        if (_content.Items.Count == 0)
        {
            y += Blocks.Section(g, L.T("ЧТО ПОКУПАТЬ", "WHAT TO BUY"), pad, y, inner);
            y += Blocks.Text(g, _content.Kinds.Count == 0 ? L.T("Подсказать нечего.", "Nothing to suggest.") : L.T("Предметы появятся после кнопки «Обновить» в разделе «Статистика».", "Items will appear after you press Refresh in Statistics."), Ui.Text, Theme.Muted, pad, y, inner);
            return y + Theme.S(24);
        }

        y += Blocks.Items(g, _settings.DataDir, _content.Items, pad, y, inner, true, false, g == null ? _tips : null);
        return y + Theme.S(16);
    }
}
