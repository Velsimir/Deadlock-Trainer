using System.Drawing.Drawing2D;

namespace DeadlockTrainer.Launcher;

readonly record struct BarRow(string Label, double Percent, Color Color, string Value, Tone Tone, bool Marker = false);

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
            TextRenderer.DrawText(g, rows[i].Label, Ui.Text, new Rectangle(x, top, labelWidth - Theme.S(8), row), Theme.Text, Ui.Plain | TextFormatFlags.VerticalCenter);
            Ui.Bar(g, new Rectangle(x + labelWidth, top + (row - Theme.S(10)) / 2, width - labelWidth - valueWidth - Theme.S(10), Theme.S(10)), rows[i].Percent, rows[i].Color, rows[i].Marker);
            Plates.Value(g, rows[i].Value, new Rectangle(x + width - valueWidth, top + Theme.S(2), valueWidth, row - Theme.S(4)), rows[i].Tone);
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
        using var veil = new SolidBrush(Color.FromArgb(150, Theme.Card));
        for (var i = 0; i < items.Count; i++)
        {
            var left = x + i % perRow * cellWidth;
            var top = y + i / perRow * cellHeight;
            var frame = new Rectangle(left, top, icon, icon);
            Ui.Card(g, frame, Theme.Frame);
            var inset = Theme.S(3);
            if (Pictures.Item(dataDir, items[i].Class) is { } image) g.DrawImage(image, new Rectangle(frame.X + inset, frame.Y + inset, frame.Width - inset * 2, frame.Height - inset * 2));
            else TextRenderer.DrawText(g, items[i].Name.Length > 0 ? items[i].Name[..1] : "?", Ui.Strong, frame, Theme.SideMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            var gone = items[i].Sold > 0;
            if (gone) g.FillRectangle(veil, frame);
            TextRenderer.DrawText(g, Ui.Clock(items[i].Time), Ui.Caps, new Rectangle(left - Theme.S(4), top + icon + Theme.S(2), icon + Theme.S(8), Theme.S(16)), gone ? Theme.Border : Theme.Muted, Ui.Raw | TextFormatFlags.HorizontalCenter);
        }
        return rows * cellHeight;
    }

    public static void Tile(Graphics g, Rectangle bounds, string caption, string value, string note, Color color, Tone? noteTone = null, bool dark = false)
    {
        Sheet.Draw(g, bounds, dark ? Theme.Side : Theme.Card);
        var faint = dark ? Theme.SideMuted : Theme.Muted;
        var left = bounds.X + Theme.S(14);
        TextRenderer.DrawText(g, caption, Ui.Small, new Rectangle(left, bounds.Y + Theme.S(8), bounds.Width - Theme.S(20), Theme.S(18)), faint, Ui.Plain);
        TextRenderer.DrawText(g, value, Ui.Number, new Point(left - Theme.S(1), bounds.Y + Theme.S(26)), color, Ui.Raw);
        if (note.Length == 0) return;
        if (noteTone is { } tone)
        {
            var text = TextRenderer.MeasureText(g, note, Ui.Small, Size.Empty, Ui.Raw).Width + Theme.S(12);
            var plate = new Rectangle(left - Theme.S(1), bounds.Y + Theme.S(53), Math.Min(text, bounds.Width - Theme.S(20)), Theme.S(20));
            Ui.Fill(g, plate, Plates.Back(tone));
            TextRenderer.DrawText(g, note, Ui.Small, Rectangle.Inflate(plate, -Theme.S(6), 0), Plates.Ink(tone), Ui.Plain | TextFormatFlags.VerticalCenter);
            return;
        }
        TextRenderer.DrawText(g, note, Ui.Small, new Rectangle(left, bounds.Y + Theme.S(54), bounds.Width - Theme.S(20), Theme.S(18)), faint, Ui.Plain);
    }

    public static IEnumerable<Rectangle> Row(int width, int height, int count)
    {
        return Cells(width, height, Enumerable.Repeat(1, count).ToArray());
    }

    public static IEnumerable<Rectangle> Cells(int width, int height, int[] shares)
    {
        var bleed = Theme.S(6);
        var gap = Theme.S(10);
        var room = width - bleed * 2 - gap * (shares.Length - 1);
        var whole = shares.Sum();
        var left = bleed;
        for (var i = 0; i < shares.Length; i++)
        {
            var cell = i == shares.Length - 1 ? width - bleed - left : room * shares[i] / whole;
            yield return new Rectangle(left, 0, cell, height - Theme.S(8));
            left += cell + gap;
        }
    }

    public static Rectangle RowBounds(int x, int y, int width)
    {
        var bleed = Theme.S(6);
        return new Rectangle(x - bleed, y, width + bleed * 2, TileHeight + Theme.S(8));
    }

    public static int TileHeight => Theme.S(78);

    public static int Section(Graphics? g, string text, int x, int y, int width)
    {
        var height = Theme.S(26);
        if (g != null && Seen(g, y, height))
        {
            Ui.Fill(g, new Rectangle(x, y, width, height), Theme.Plate);
            Ui.Fill(g, new Rectangle(x, y, Theme.S(7), height), Theme.Side);
            TextRenderer.DrawText(g, text, Ui.Caps, new Rectangle(x + Theme.S(17), y, width - Theme.S(24), height), Theme.Text, Ui.Plain | TextFormatFlags.VerticalCenter);
        }
        return height + Theme.S(9);
    }

    public static Color KindColor(string kind)
    {
        return kind switch
        {
            DamageKind.Bullet => Theme.Accent,
            DamageKind.Melee => Theme.Muted,
            _ => Theme.Link,
        };
    }

    public static void Shares(Graphics g, List<KindShare> kinds, Rectangle bounds, bool labels)
    {
        var whole = Math.Max(1, kinds.Sum(k => k.Percent));
        var left = bounds.X;
        for (var i = 0; i < kinds.Count; i++)
        {
            var width = i == kinds.Count - 1 ? bounds.Right - left : (int)Math.Round(bounds.Width * kinds[i].Percent / whole);
            var part = new Rectangle(left, bounds.Y, width, bounds.Height);
            Ui.Fill(g, part, KindColor(kinds[i].Kind));
            left += width;
            if (!labels) continue;
            var pad = Theme.S(7);
            var share = $"{kinds[i].Percent:0}%";
            foreach (var text in new[] { $"{DamageKind.Short(kinds[i].Kind)} {share}", share })
            {
                if (TextRenderer.MeasureText(g, text, Ui.Small, Size.Empty, Ui.Raw).Width + pad * 2 > width) continue;
                TextRenderer.DrawText(g, text, Ui.Small, new Rectangle(part.X + pad, part.Y, width - pad, part.Height), Theme.OnAccent, Ui.Raw | TextFormatFlags.VerticalCenter);
                break;
            }
        }
    }

    public static int Kinds(Graphics? g, List<KindShare> kinds, List<DeathCause> causes, int x, int y, int width, bool heroes)
    {
        if (kinds.Count == 0) return 0;
        var bar = Theme.S(22);
        if (g != null && Seen(g, y, bar)) Shares(g, kinds, new Rectangle(x, y, width, bar), true);
        var height = bar + Theme.S(8);
        return height + Plates.Flow(g, causes.Select(c => new Chip(heroes && c.Hero.Length > 0 ? $"{c.Name} — {c.Hero}" : c.Name, Tone.Plain, $"{c.Percent:0}%")), x, y + height, width) + Theme.S(3);
    }

    public static int Items(Graphics? g, string dataDir, IEnumerable<DefenseItem> items, int x, int y, int width, bool headings, bool lacking, HoverTips? tips)
    {
        var start = y;
        foreach (var group in items.GroupBy(i => i.Against))
        {
            if (headings) y += Section(g, group.Key.ToUpperInvariant(), x, y, width);
            foreach (var item in group)
            {
                var height = ItemPainter.Draw(g, item, Pictures.Item(dataDir, item.Class), x, y, width, lacking);
                tips?.Add(new Rectangle(x, y, width, height), ItemPainter.Tip(item));
                y += height + Theme.S(8);
            }
            if (headings) y += Theme.S(6);
        }
        return y - start;
    }
}
