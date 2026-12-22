namespace DeadlockTrainer.Launcher;

public enum Tone
{
    Plain,
    Good,
    Mid,
    Bad,
    GoodSolid,
    BadSolid,
    Dark,
}

public readonly record struct Chip(string Text, Tone Tone = Tone.Plain, string Strong = "");

static class Plates
{
    static int Pad => Theme.S(8);
    static int Gap => Theme.S(5);

    public static int Height => Theme.S(22);

    public static Color Back(Tone tone)
    {
        return tone switch
        {
            Tone.Good => Theme.GoodSoft,
            Tone.Mid => Theme.MidSoft,
            Tone.Bad => Theme.BadSoft,
            Tone.GoodSolid => Theme.Good,
            Tone.BadSolid => Theme.Error,
            Tone.Dark => Theme.Side,
            _ => Theme.Plate,
        };
    }

    public static Color Ink(Tone tone)
    {
        return tone switch
        {
            Tone.Good => Theme.GoodInk,
            Tone.Mid => Theme.MidInk,
            Tone.Bad => Theme.BadInk,
            Tone.GoodSolid or Tone.BadSolid => Theme.OnAccent,
            Tone.Dark => Theme.DarkText,
            _ => Theme.Text,
        };
    }

    public static Tone Grade(double percent)
    {
        return percent >= 60 ? Tone.Good : percent >= 45 ? Tone.Mid : Tone.Bad;
    }

    public static int Width(Chip chip)
    {
        var font = TextFont(chip);
        var width = chip.Text.Length == 0 ? 0 : Wide(chip.Text, font);
        if (chip.Strong.Length > 0) width += Wide(chip.Strong, Ui.Strong) + (width > 0 ? Theme.S(5) : 0);
        return width + Pad * 2;
    }

    public static void Draw(Graphics g, Chip chip, int x, int y, int limit = int.MaxValue)
    {
        var bounds = new Rectangle(x, y, Math.Min(limit, Width(chip)), Height);
        Ui.Fill(g, bounds, Back(chip.Tone));
        var ink = Ink(chip.Tone);
        var left = x + Pad;
        var right = bounds.Right - Pad;
        if (chip.Text.Length > 0)
        {
            var strong = chip.Strong.Length == 0 ? 0 : Wide(chip.Strong, Ui.Strong) + Theme.S(5);
            var wide = Math.Min(Wide(chip.Text, TextFont(chip)), right - left - strong);
            TextRenderer.DrawText(g, chip.Text, TextFont(chip), new Rectangle(left, y, wide + 1, Height), ink, Ui.Plain | TextFormatFlags.VerticalCenter);
            left += wide + Theme.S(5);
        }
        if (chip.Strong.Length > 0) TextRenderer.DrawText(g, chip.Strong, Ui.Strong, new Rectangle(left, y, right - left + 1, Height), ink, Ui.Plain | TextFormatFlags.VerticalCenter);
    }

    public static void Value(Graphics g, string text, Rectangle bounds, Tone tone)
    {
        Ui.Fill(g, bounds, Back(tone));
        TextRenderer.DrawText(g, text, Ui.Strong, bounds, Ink(tone), Ui.Raw | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    public static int Flow(Graphics? g, IEnumerable<Chip> chips, int x, int y, int width, int rows = int.MaxValue)
    {
        var left = x;
        var top = y;
        var any = false;
        foreach (var chip in chips)
        {
            var wide = Math.Min(width, Width(chip));
            if (any && left + wide > x + width)
            {
                if (--rows == 0) break;
                left = x;
                top += Height + Gap;
            }
            if (g != null && Blocks.Seen(g, top, Height)) Draw(g, chip, left, top, width);
            left += wide + Gap;
            any = true;
        }
        return any ? top + Height + Gap - y : 0;
    }

    static Font TextFont(Chip chip)
    {
        return chip.Tone is Tone.GoodSolid or Tone.BadSolid ? Ui.Strong : Ui.Text;
    }

    static int Wide(string text, Font font)
    {
        return TextRenderer.MeasureText(text, font, Size.Empty, Ui.Raw).Width;
    }
}
