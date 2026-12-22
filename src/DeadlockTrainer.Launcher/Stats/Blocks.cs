using System.Drawing.Drawing2D;

namespace DeadlockTrainer.Launcher;

readonly record struct BarRow(string Label, double Percent, Color Color, string Value, Image? Icon = null, bool Marker = false);

static class Blocks
{
    public static bool Seen(Graphics g, int y, int height)
    {
        var clip = g.VisibleClipBounds;
        var margin = Theme.S(8);
        return y - margin < clip.Bottom && y + height + margin > clip.Top;
    }

    public static int Text(Graphics? g, string text, Font font, Color color, int x, int y, int width)
    {
        if (text.Length == 0) return 0;
        var height = TextRenderer.MeasureText(text, font, new Size(width, int.MaxValue), Ui.Wrap).Height;
        if (g != null && Seen(g, y, height)) TextRenderer.DrawText(g, text, font, new Rectangle(x, y, width, height), color, Ui.Wrap);
        return height;
    }

    public static int Bars(Graphics? g, IReadOnlyList<BarRow> rows, int x, int y, int width, int labelWidth, int valueWidth)
    {
        var row = Theme.S(24);
        if (g == null || !Seen(g, y, row * rows.Count)) return row * rows.Count;
        for (var i = 0; i < rows.Count; i++)
        {
            var top = y + row * i;
            var left = x;
            if (rows[i].Icon is { } icon)
            {
                var size = Theme.S(20);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(icon, new Rectangle(x, top + (row - size) / 2, size, size));
                left += size + Theme.S(8);
            }
            TextRenderer.DrawText(g, rows[i].Label, Ui.Text, new Rectangle(left, top, x + labelWidth - left - Theme.S(8), row), Theme.Text, Ui.Plain | TextFormatFlags.VerticalCenter);
            Ui.Bar(g, new Rectangle(x + labelWidth, top + (row - Theme.S(10)) / 2, width - labelWidth - valueWidth, Theme.S(10)), rows[i].Percent, rows[i].Color, rows[i].Marker);
            TextRenderer.DrawText(g, rows[i].Value, Ui.Strong, new Rectangle(x + width - valueWidth, top, valueWidth, row), rows[i].Color, Ui.Raw | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
        return row * rows.Count;
    }

    public static int Bought(Graphics? g, string dataDir, List<BoughtReport> items, int x, int y, int width)
    {
        var icon = Theme.S(34);
        var cellWidth = Theme.S(46);
        var cellHeight = Theme.S(58);
        var perRow = Math.Max(1, width / cellWidth);
        var rows = (items.Count + perRow - 1) / perRow;
        if (g == null || !Seen(g, y, rows * cellHeight)) return rows * cellHeight;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        using var veil = new SolidBrush(Color.FromArgb(170, Theme.Back));
        for (var i = 0; i < items.Count; i++)
        {
            var left = x + i % perRow * cellWidth;
            var top = y + i / perRow * cellHeight;
            var frame = new Rectangle(left, top, icon, icon);
            Ui.Card(g, frame, Theme.Track);
            var inset = Theme.S(3);
            if (Pictures.Item(dataDir, items[i].Class) is { } image) g.DrawImage(image, new Rectangle(frame.X + inset, frame.Y + inset, frame.Width - inset * 2, frame.Height - inset * 2));
            else TextRenderer.DrawText(g, items[i].Name.Length > 0 ? items[i].Name[..1] : "?", Ui.Strong, frame, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            var gone = items[i].Sold > 0;
            if (gone) g.FillRectangle(veil, frame);
            TextRenderer.DrawText(g, Ui.Clock(items[i].Time), Ui.Caps, new Rectangle(left - Theme.S(4), top + icon + Theme.S(2), icon + Theme.S(8), Theme.S(16)), gone ? Theme.Border : Theme.Muted, Ui.Raw | TextFormatFlags.HorizontalCenter);
        }
        return rows * cellHeight;
    }

    public static void Tile(Graphics g, Rectangle bounds, string caption, string value, string note, Color color, Font valueFont)
    {
        Ui.Card(g, bounds, Theme.Card);
        var left = bounds.X + Theme.S(14);
        TextRenderer.DrawText(g, caption, Ui.Small, new Rectangle(left, bounds.Y + Theme.S(7), bounds.Width - Theme.S(20), Theme.S(18)), Theme.Muted, Ui.Plain);
        var size = TextRenderer.MeasureText(g, value, valueFont, Size.Empty, Ui.Raw);
        TextRenderer.DrawText(g, value, valueFont, new Point(left - Theme.S(1), bounds.Y + Theme.S(25)), color, Ui.Raw);
        TextRenderer.DrawText(g, note, Ui.Small, new Rectangle(left + size.Width + Theme.S(8), bounds.Y + Theme.S(37), bounds.Width - size.Width - Theme.S(30), Theme.S(18)), Theme.Muted, Ui.Plain);
    }

    public static int Kinds(Graphics? g, List<KindShare> kinds, List<DeathCause> causes, int x, int y, int width)
    {
        var rows = kinds.Select(k => new BarRow(char.ToUpperInvariant(k.Title[0]) + k.Title[1..], k.Percent, Theme.Gold, $"{k.Percent:0}%")).ToList();
        var height = Bars(g, rows, x, y, width, Theme.S(190), Theme.S(52));
        if (causes.Count == 0) return height;
        height += Theme.S(8);
        return height + Text(g, L.T("Чаще всего: ", "Most often: ") + string.Join("; ", causes.Select(StatsCalculator.Describe)) + ".", Ui.Text, Theme.Muted, x, y + height, width);
    }

    public static int Items(Graphics? g, string dataDir, IEnumerable<DefenseItem> items, int x, int y, int width, bool headings)
    {
        var pad = Theme.S(14);
        var start = y;
        foreach (var group in items.GroupBy(i => i.Against))
        {
            if (headings)
            {
                y += Theme.S(6);
                y += Text(g, group.Key, Ui.Strong, Theme.Gold, x, y, width) + Theme.S(6);
            }
            foreach (var item in group)
            {
                var height = ItemPainter.Measure(item, width - pad * 2);
                var card = new Rectangle(x, y, width, height + pad * 2);
                if (g != null && Seen(g, card.Y, card.Height))
                {
                    Ui.Card(g, card, Theme.Card);
                    ItemPainter.Draw(g, new Rectangle(card.X + pad, card.Y + pad, card.Width - pad * 2, height), item, Pictures.Item(dataDir, item.Class), false);
                }
                y += card.Height + Theme.S(8);
            }
        }
        return y - start;
    }
}
