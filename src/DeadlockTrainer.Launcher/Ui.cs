using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace DeadlockTrainer.Launcher;

public static class Ui
{
    public const TextFormatFlags Plain = TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis;
    public const TextFormatFlags Wrap = TextFormatFlags.NoPadding | TextFormatFlags.WordBreak;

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
        var tail = count % 100 is >= 11 and <= 14 ? 5 : count % 10;
        return tail == 1 ? $"{count} матч" : tail is >= 2 and <= 4 ? $"{count} матча" : $"{count} матчей";
    }

    public static string InMatches(int count)
    {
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
        using var path = Round(bounds, Theme.S(6));
        g.FillPath(brush, path);
    }

    public static Button Flat(string text, Color back, Color hover, Color fore, Font? font = null)
    {
        var button = new Button
        {
            Text = text,
            FlatStyle = FlatStyle.Flat,
            BackColor = back,
            ForeColor = fore,
            Font = font ?? Text,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = hover;
        button.FlatAppearance.MouseDownBackColor = back;
        return button;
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

public sealed class NavButton : Control
{
    static readonly Font NavFont = new("Segoe UI", 12f);
    static readonly Font BadgeFont = new("Segoe UI Semibold", 8.5f);

    bool _selected;
    bool _hover;
    int _badge;

    public NavButton(string text)
    {
        Text = text;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            Invalidate();
        }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int Badge
    {
        get => _badge;
        set
        {
            _badge = value;
            Invalidate();
        }
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hover = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(Theme.Side);
        if (_selected || _hover) Ui.Card(g, new Rectangle(0, 0, Width - 1, Height - 1), _selected ? Theme.Card : Theme.CardDisabled);
        if (_selected)
        {
            using var gold = new SolidBrush(Theme.Gold);
            g.FillRectangle(gold, 0, Theme.S(6), Theme.S(3), Height - Theme.S(12));
        }

        TextRenderer.DrawText(g, Text, NavFont, new Rectangle(Theme.S(14), 0, Width - Theme.S(50), Height), _selected ? Theme.Text : Theme.Muted, Ui.Plain | TextFormatFlags.VerticalCenter);
        if (_badge <= 0) return;

        var size = Theme.S(20);
        var bounds = new Rectangle(Width - size - Theme.S(12), (Height - size) / 2, size, size);
        using (var brush = new SolidBrush(Theme.Error))
            g.FillEllipse(brush, bounds);
        TextRenderer.DrawText(g, _badge.ToString(), BadgeFont, bounds, Theme.Side, TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}
