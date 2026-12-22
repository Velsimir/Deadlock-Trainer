using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace DeadlockTrainer.Launcher;

public static class Ui
{
    public const TextFormatFlags Raw = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
    public const TextFormatFlags Plain = Raw | TextFormatFlags.EndEllipsis;
    public const TextFormatFlags Wrap = Raw | TextFormatFlags.WordBreak;

    public static readonly Font Title = new("Segoe UI Semibold", 20f);
    public static readonly Font Heading = new("Segoe UI Semibold", 14f);
    public static readonly Font Text = new("Segoe UI", 10f);
    public static readonly Font Strong = new("Segoe UI Semibold", 10f);
    public static readonly Font Small = new("Segoe UI", 9f);
    public static readonly Font Caps = new("Segoe UI Semibold", 8.5f);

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
        return percent >= 60 ? Theme.AccentHover : percent >= 45 ? Theme.Mid : Theme.Error;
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
        if (L.English) return count == 1 ? "1 match" : $"{count} matches";
        var tail = count % 100 is >= 11 and <= 14 ? 5 : count % 10;
        return tail == 1 ? $"{count} матч" : tail is >= 2 and <= 4 ? $"{count} матча" : $"{count} матчей";
    }

    public static string InMatches(int count)
    {
        if (L.English) return "in " + Matches(count);
        return count % 10 == 1 && count % 100 != 11 ? $"в {count} матче" : $"в {count} матчах";
    }

    public static void Bar(Graphics g, Rectangle bounds, double percent, Color color, bool marker)
    {
        using (var back = new SolidBrush(Theme.Track))
        using (var path = Round(bounds, bounds.Height / 2))
            g.FillPath(back, path);

        var width = (int)Math.Round(bounds.Width * Math.Clamp(percent, 0, 100) / 100.0);
        if (width > 0)
        {
            using var fill = new SolidBrush(color);
            using var path = Round(new Rectangle(bounds.X, bounds.Y, Math.Max(width, bounds.Height), bounds.Height), bounds.Height / 2);
            g.FillPath(fill, path);
        }

        if (!marker) return;
        using var pen = new Pen(Theme.Muted, 1f);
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
        using var brush = new SolidBrush(fill);
        using var path = Round(bounds, Theme.Radius);
        g.FillPath(brush, path);
    }

    public static FlatButton Flat(string text, Color fill, Color hover, Color fore, Font? font = null)
    {
        return new FlatButton(text, fill, hover, fore, font ?? Text);
    }

    public static ToolTip Tips()
    {
        const TextFormatFlags flags = Raw | TextFormatFlags.WordBreak;
        var limit = Theme.S(360);
        var tips = new ToolTip { AutoPopDelay = 20000, InitialDelay = 300, OwnerDraw = true, BackColor = Theme.CardHover, ForeColor = Theme.Text };
        tips.Popup += (_, e) =>
        {
            var size = TextRenderer.MeasureText(tips.GetToolTip(e.AssociatedControl), Small, new Size(limit, int.MaxValue), flags);
            e.ToolTipSize = size + new Size(Theme.S(20), Theme.S(14));
        };
        tips.Draw += (_, e) =>
        {
            using var back = new SolidBrush(Theme.CardHover);
            using var pen = new Pen(Theme.Border);
            e.Graphics.FillRectangle(back, e.Bounds);
            e.Graphics.DrawRectangle(pen, e.Bounds.X, e.Bounds.Y, e.Bounds.Width - 1, e.Bounds.Height - 1);
            TextRenderer.DrawText(e.Graphics, e.ToolTipText, Small, Rectangle.Inflate(e.Bounds, -Theme.S(10), -Theme.S(7)), Theme.Text, flags);
        };
        return tips;
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr handle, string? application, string? ids);

    public static void DarkScroll(Control control)
    {
        void Apply() => SetWindowTheme(control.Handle, "DarkMode_Explorer", null);
        if (control.IsHandleCreated) Apply();
        control.HandleCreated += (_, _) => Apply();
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
