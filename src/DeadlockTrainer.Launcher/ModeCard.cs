using System.Drawing.Drawing2D;

namespace DeadlockTrainer.Launcher;

public sealed class ModeCard : Control
{
    static readonly Font TitleFont = new("Segoe UI Semibold", 15f);
    static readonly Font TextFont = new("Segoe UI", 10f);
    static readonly Font BadgeFont = new("Segoe UI Semibold", 10f);

    bool _selected;
    bool _hover;

    public ModeCard(TrainingMode mode)
    {
        Mode = mode;
        Height = Theme.S(78);
        DoubleBuffered = true;
        Cursor = mode.Available || mode.Link != null ? Cursors.Hand : Cursors.Default;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.StandardDoubleClick, true);
    }

    public TrainingMode Mode { get; }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int Reserved { get; set; }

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
        g.Clear(Theme.Back);

        var bounds = new Rectangle(1, 1, Width - 3, Height - 3);
        var active = Mode.Available || Mode.Link != null;
        var fill = !active ? Theme.CardDisabled : _selected ? Theme.CardSelected : _hover ? Theme.CardHover : Theme.Card;
        using (var path = Rounded(bounds, Theme.S(8)))
        using (var brush = new SolidBrush(fill))
        using (var pen = new Pen(_selected ? Theme.Accent : Theme.Border, _selected ? 2f : 1f))
        {
            g.FillPath(brush, path);
            g.DrawPath(pen, path);
        }

        var titleColor = active ? Theme.Text : Theme.Muted;
        TextRenderer.DrawText(g, Mode.Title, TitleFont, new Point(Theme.S(16), Theme.S(9)), titleColor, TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, Mode.Description, TextFont, new Rectangle(Theme.S(17), Theme.S(44), Width - Theme.S(230) - Reserved, Theme.S(26)), Theme.Muted, TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis);

        var badge = Mode.Badge ?? (Mode.Available ? "Запустить" : "В разработке");
        var badgeColor = Mode.Available ? Theme.Accent : Mode.Link != null ? Theme.Link : Theme.Border;
        var size = TextRenderer.MeasureText(g, badge, BadgeFont, Size.Empty, TextFormatFlags.NoPadding);
        var badgeBounds = new Rectangle(Width - size.Width - Theme.S(52), (Height - size.Height - Theme.S(16)) / 2, size.Width + Theme.S(36), size.Height + Theme.S(16));
        using (var path = Rounded(badgeBounds, Theme.S(6)))
        using (var brush = new SolidBrush(badgeColor))
            g.FillPath(brush, path);
        TextRenderer.DrawText(g, badge, BadgeFont, new Point(badgeBounds.X + Theme.S(18), badgeBounds.Y + Theme.S(8)), active ? Theme.Text : Theme.Muted, TextFormatFlags.NoPadding);
    }

    static GraphicsPath Rounded(Rectangle bounds, int radius)
    {
        var d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

public static class Theme
{
    static readonly float Scale = ReadScale();

    public static int S(int value)
    {
        return (int)MathF.Round(value * Scale);
    }

    static float ReadScale()
    {
        using var graphics = Graphics.FromHwnd(IntPtr.Zero);
        return graphics.DpiX / 96f;
    }

    public static readonly Color Back = Color.FromArgb(16, 20, 24);
    public static readonly Color Card = Color.FromArgb(31, 39, 47);
    public static readonly Color CardHover = Color.FromArgb(40, 50, 60);
    public static readonly Color CardSelected = Color.FromArgb(34, 56, 45);
    public static readonly Color CardDisabled = Color.FromArgb(22, 27, 32);
    public static readonly Color Border = Color.FromArgb(58, 70, 82);
    public static readonly Color Accent = Color.FromArgb(47, 125, 79);
    public static readonly Color Link = Color.FromArgb(52, 98, 140);
    public static readonly Color AccentHover = Color.FromArgb(60, 156, 100);
    public static readonly Color Gold = Color.FromArgb(242, 213, 138);
    public static readonly Color Text = Color.White;
    public static readonly Color Muted = Color.FromArgb(159, 170, 180);
    public static readonly Color Error = Color.FromArgb(229, 138, 127);
    public static readonly Color Side = Color.FromArgb(11, 14, 17);
    public static readonly Color Track = Color.FromArgb(20, 26, 32);
    public static readonly Color Mid = Color.FromArgb(217, 180, 74);
    public static readonly Color LaneYellow = Color.FromArgb(217, 180, 74);
    public static readonly Color LaneBlue = Color.FromArgb(79, 143, 208);
    public static readonly Color LaneGreen = Color.FromArgb(60, 156, 100);
}
