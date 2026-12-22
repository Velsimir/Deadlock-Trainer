using System.Drawing.Drawing2D;

namespace DeadlockTrainer.Launcher;

public sealed class SurvivalForm : FrameForm
{
    SurvivalForm(LauncherSettings settings, SurvivalContent content) : base(false)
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
        var scroll = view.Height > limit;
        var client = new Size(view.Width + (scroll ? SystemInformation.VerticalScrollBarWidth : 0), Theme.BarHeight + Math.Min(view.Height, limit));
        var panel = new Panel { Bounds = new Rectangle(0, Theme.BarHeight, client.Width, client.Height - Theme.BarHeight), AutoScroll = scroll, BackColor = Theme.Back };
        Ui.DarkScroll(panel);
        panel.Controls.Add(view);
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

    public SurvivalView(LauncherSettings settings, SurvivalContent content)
    {
        _settings = settings;
        _content = content;
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Back);
        Arrange(g);
    }

    public int Arrange(Graphics? g)
    {
        var pad = Theme.S(24);
        var inner = Width - pad * 2;
        var y = Theme.S(2);

        y += Blocks.Text(g, _content.Title, Ui.Title, Theme.Text, pad - Theme.S(2), y, inner);
        if (_content.Subtitle.Length > 0) y += Blocks.Text(g, _content.Subtitle, Ui.Text, Theme.Muted, pad, y + Theme.S(2), inner) + Theme.S(2);
        y += Theme.S(16);

        y += Blocks.Text(g, _content.KillsCaption, Ui.Caps, Theme.Muted, pad, y, inner) + Theme.S(8);
        if (_content.Kinds.Count == 0) y += Blocks.Text(g, L.T("Смертей в этих данных нет.", "No deaths in this data."), Ui.Text, Theme.Muted, pad, y, inner);
        else y += Blocks.Kinds(g, _content.Kinds, _content.Causes, pad, y, inner);

        y += Theme.S(20);
        y += Blocks.Text(g, L.T("ЧТО ПОКУПАТЬ", "WHAT TO BUY"), Ui.Caps, Theme.Muted, pad, y, inner) + Theme.S(4);
        if (_content.Items.Count == 0)
        {
            y += Blocks.Text(g, _content.Kinds.Count == 0 ? L.T("Подсказать нечего.", "Nothing to suggest.") : L.T("Предметы появятся после кнопки «Обновить» в разделе «Статистика».", "Items will appear after you press Refresh in Statistics."), Ui.Text, Theme.Muted, pad, y + Theme.S(4), inner);
            return y + Theme.S(24);
        }

        y += Blocks.Items(g, _settings.DataDir, _content.Items, pad, y, inner, true);
        return y + Theme.S(16);
    }
}
