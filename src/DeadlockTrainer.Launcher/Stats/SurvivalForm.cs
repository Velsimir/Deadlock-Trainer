using System.Drawing.Drawing2D;

namespace DeadlockTrainer.Launcher;

public sealed class SurvivalForm : Form
{
    SurvivalForm(LauncherSettings settings, SurvivalContent content)
    {
        Text = "Deadlock Trainer";
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoScaleMode = AutoScaleMode.None;
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) Close();
        };

        var view = new SurvivalView(settings, content) { Width = Theme.S(680) };
        view.Height = view.Arrange(null);
        var limit = Theme.S(680);
        var scroll = view.Height > limit;
        var panel = new Panel { Dock = DockStyle.Fill, AutoScroll = scroll, BackColor = Theme.Back };
        panel.Controls.Add(view);
        Controls.Add(panel);
        ClientSize = new Size(view.Width + (scroll ? SystemInformation.VerticalScrollBarWidth : 0), Math.Min(view.Height, limit));
    }

    public static SurvivalForm Overall(LauncherSettings settings, StatsReport report)
    {
        return new SurvivalForm(settings, new SurvivalContent
        {
            Title = "От чего умираю",
            Subtitle = $"Последние {Ui.Matches(report.Matches)} · смертельный урон за весь матч",
            KillsCaption = "ЧТО УБИВАЕТ",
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
            KillsCaption = $"ЧТО УБИВАЕТ ДО {time}",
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
    const string NoItems = "Предметы появятся после кнопки «Обновить» в разделе «Статистика».";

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
        var y = Theme.S(18);

        y += Block(g, _content.Title, Ui.Title, Theme.Text, pad - Theme.S(2), y, inner);
        if (_content.Subtitle.Length > 0) y += Block(g, _content.Subtitle, Ui.Text, Theme.Muted, pad, y + Theme.S(2), inner) + Theme.S(2);
        y += Theme.S(16);

        y += Block(g, _content.KillsCaption, Ui.Caps, Theme.Muted, pad, y, inner) + Theme.S(8);
        if (_content.Kinds.Count == 0)
        {
            y += Block(g, "Смертей в этих данных нет.", Ui.Text, Theme.Muted, pad, y, inner);
        }
        else
        {
            var row = Theme.S(24);
            var label = Theme.S(190);
            var value = Theme.S(52);
            foreach (var kind in _content.Kinds)
            {
                if (g != null)
                {
                    var name = char.ToUpperInvariant(kind.Title[0]) + kind.Title[1..];
                    TextRenderer.DrawText(g, name, Ui.Text, new Rectangle(pad, y, label, row), Theme.Text, Ui.Plain | TextFormatFlags.VerticalCenter);
                    Ui.Bar(g, new Rectangle(pad + label, y + (row - Theme.S(10)) / 2, inner - label - value, Theme.S(10)), kind.Percent, Theme.Gold, false);
                    TextRenderer.DrawText(g, $"{kind.Percent:0}%", Ui.Strong, new Rectangle(pad, y, inner, row), Theme.Gold, TextFormatFlags.NoPadding | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
                }
                y += row;
            }

            if (_content.Causes.Count > 0)
            {
                y += Theme.S(8);
                var causes = "Чаще всего: " + string.Join("; ", _content.Causes.Select(StatsCalculator.Describe)) + ".";
                y += Block(g, causes, Ui.Text, Theme.Muted, pad, y, inner);
            }
        }

        y += Theme.S(20);
        y += Block(g, "ЧТО ПОКУПАТЬ", Ui.Caps, Theme.Muted, pad, y, inner) + Theme.S(4);
        if (_content.Items.Count == 0)
        {
            y += Block(g, _content.Kinds.Count == 0 ? "Подсказать нечего." : NoItems, Ui.Text, Theme.Muted, pad, y + Theme.S(4), inner);
            return y + Theme.S(24);
        }

        var cardPad = Theme.S(14);
        foreach (var group in _content.Items.GroupBy(i => i.Against))
        {
            y += Theme.S(6);
            y += Block(g, group.Key, Ui.Strong, Theme.Gold, pad, y, inner) + Theme.S(6);
            foreach (var item in group)
            {
                var height = ItemPainter.Measure(item, inner - cardPad * 2);
                var card = new Rectangle(pad, y, inner, height + cardPad * 2);
                if (g != null)
                {
                    Ui.Card(g, card, Theme.Card);
                    ItemPainter.Draw(g, new Rectangle(card.X + cardPad, card.Y + cardPad, card.Width - cardPad * 2, height), item, ItemImages.Get(_settings.DataDir, item), false);
                }
                y += card.Height + Theme.S(8);
            }
        }

        return y + Theme.S(16);
    }

    static int Block(Graphics? g, string text, Font font, Color color, int x, int y, int width)
    {
        if (text.Length == 0) return 0;
        var height = TextRenderer.MeasureText(text, font, new Size(width, int.MaxValue), Ui.Wrap).Height;
        if (g != null) TextRenderer.DrawText(g, text, font, new Rectangle(x, y, width, height), color, Ui.Wrap);
        return height;
    }
}
