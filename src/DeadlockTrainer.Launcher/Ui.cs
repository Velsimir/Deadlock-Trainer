using System.Drawing.Drawing2D;

namespace DeadlockTrainer.Launcher;

public static class Ui
{
    public const TextFormatFlags Raw = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
    public const TextFormatFlags Plain = Raw | TextFormatFlags.EndEllipsis;
    public const TextFormatFlags Wrap = Raw | TextFormatFlags.WordBreak;

    public static readonly Font Title = Fonts.Mono(20f);
    public static readonly Font Heading = Fonts.Mono(14f);
    public static readonly Font Text = Fonts.Serif(10.5f);
    public static readonly Font Strong = Fonts.Serif(10.5f, true);
    public static readonly Font Small = Fonts.Serif(9.5f);
    public static readonly Font Caps = Fonts.Mono(8.5f);
    public static readonly Font Button = Fonts.Mono(10.5f);
    public static readonly Font SmallButton = Fonts.Mono(9.5f);
    public static readonly Font Number = Fonts.Mono(18f);
    public static readonly Font ItemName = Fonts.Mono(12.5f);
    public static readonly Font Huge = Fonts.Mono(25f);

    public static readonly Icon? AppIcon = ReadIcon();

    static Icon? ReadIcon()
    {
        try
        {
            return Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch (Exception e) when (e is IOException or ArgumentException)
        {
            return null;
        }
    }

    public static Color Grade(double percent)
    {
        return percent >= 60 ? Theme.Good : percent >= 45 ? Theme.Mid : Theme.Error;
    }

    public static Color LaneColor(int lane)
    {
        return lane switch
        {
            1 => Theme.LaneYellow,
            4 => Theme.LaneBlue,
            6 => Theme.LaneGreen,
            _ => Theme.Border,
        };
    }

    public static string Matches(int count)
    {
        return Count(count, "матч", "матча", "матчей", "match", "matches");
    }

    public static string Wins(int count)
    {
        return Count(count, "победа", "победы", "побед", "win", "wins");
    }

    public static string Losses(int count)
    {
        return Count(count, "поражение", "поражения", "поражений", "loss", "losses");
    }

    static string Count(int count, string one, string few, string many, string single, string plural)
    {
        if (L.English) return count == 1 ? $"1 {single}" : $"{count} {plural}";
        var tail = count % 100 is >= 11 and <= 14 ? 5 : count % 10;
        return $"{count} {(tail == 1 ? one : tail is >= 2 and <= 4 ? few : many)}";
    }

    public static string InMatches(int count)
    {
        if (L.English) return "in " + Matches(count);
        return count % 10 == 1 && count % 100 != 11 ? $"в {count} матче" : $"в {count} матчах";
    }

    public static void Bar(Graphics g, Rectangle bounds, double percent, Color color, bool marker)
    {
        Fill(g, bounds, Theme.Track);

        var width = (int)Math.Round(bounds.Width * Math.Clamp(percent, 0, 100) / 100.0);
        if (width > 0) Fill(g, new Rectangle(bounds.X, bounds.Y, width, bounds.Height), color);

        if (!marker) return;
        using var pen = new Pen(Theme.Text, 1f);
        var middle = bounds.X + bounds.Width / 2;
        g.DrawLine(pen, middle, bounds.Y - 2, middle, bounds.Bottom + 1);
    }

    public static GraphicsPath Round(Rectangle bounds, int radius)
    {
        var d = Math.Max(2, radius * 2);
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void Card(Graphics g, Rectangle bounds, Color fill)
    {
        Fill(g, new Rectangle(bounds.X, bounds.Y, bounds.Width + 1, bounds.Height + 1), fill);
    }

    public static void Fill(Graphics g, Rectangle bounds, Color color)
    {
        var mode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.None;
        using var brush = new SolidBrush(color);
        g.FillRectangle(brush, bounds);
        g.SmoothingMode = mode;
    }

    public static void Outline(Graphics g, Rectangle bounds, Color color)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.None;
        using var pen = new Pen(color);
        g.DrawRectangle(pen, bounds);
        g.Restore(state);
    }

    public static FlatButton Flat(string text, Color fill, Color hover, Color fore, Font? font = null)
    {
        return new FlatButton(text, fill, hover, fore, font ?? Button);
    }

    public static ToolTip Tips()
    {
        const TextFormatFlags flags = Raw | TextFormatFlags.WordBreak;
        var limit = Theme.S(360);
        var tips = new ToolTip { AutoPopDelay = 20000, InitialDelay = 300, OwnerDraw = true, BackColor = Theme.Clip, ForeColor = Theme.Text };
        tips.Popup += (_, e) =>
        {
            var size = TextRenderer.MeasureText(tips.GetToolTip(e.AssociatedControl), Small, new Size(limit, int.MaxValue), flags);
            e.ToolTipSize = size + new Size(Theme.S(20), Theme.S(14));
        };
        tips.Draw += (_, e) =>
        {
            using var back = new SolidBrush(Theme.Clip);
            using var pen = new Pen(Theme.Border);
            e.Graphics.FillRectangle(back, e.Bounds);
            e.Graphics.DrawRectangle(pen, e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1);
            TextRenderer.DrawText(e.Graphics, e.ToolTipText, Small, Rectangle.Inflate(e.Bounds, -Theme.S(10), -Theme.S(7)), Theme.Text, flags);
        };
        return tips;
    }

    public static void Dashes(Graphics g, int x, int y, int width)
    {
        using var pen = new Pen(Theme.Border) { DashPattern = [4f, 3f] };
        g.DrawLine(pen, x, y, x + width, y);
    }

    public static string Clock(int seconds)
    {
        return $"{seconds / 60}:{seconds % 60:00}";
    }

    public static void Open(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
        }
    }
}
