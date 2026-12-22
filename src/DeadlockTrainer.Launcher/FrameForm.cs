using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace DeadlockTrainer.Launcher;

public class FrameForm : Form
{
    readonly List<WindowButton> _buttons = new();

    static FrameForm()
    {
        var screen = SystemInformation.VirtualScreen.Size;
        BufferedGraphicsManager.Current.MaximumBuffer = new Size(screen.Width + 1, screen.Height + 1);
    }

    protected FrameForm(bool resizable, Color back)
    {
        Text = "Deadlock Trainer";
        if (Ui.AppIcon != null) Icon = Ui.AppIcon;
        BackColor = back;
        ForeColor = Theme.Text;
        Font = Ui.Text;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = resizable ? FormBorderStyle.Sizable : FormBorderStyle.FixedSingle;
        MaximizeBox = resizable;
        MinimizeBox = resizable;
        if (resizable)
        {
            AddButton(WindowButtonKind.Minimize, () => WindowState = FormWindowState.Minimized);
            AddButton(WindowButtonKind.Maximize, () => WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized);
        }
        AddButton(WindowButtonKind.Close, Close);
    }

    protected int DragHeight { get; init; } = Theme.BarHeight;

    public static int ButtonsWidth => WindowButton.ButtonWidth * 3;

    protected Size OuterSize(Size client)
    {
        var full = SizeFromClientSize(client);
        return new Size(full.Width, client.Height + (full.Width - client.Width) / 2);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.PlainFrame(Handle);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        PlaceButtons();
    }

    protected override void OnControlAdded(ControlEventArgs e)
    {
        base.OnControlAdded(e);
        if (e.Control is not WindowButton)
            foreach (var button in _buttons) button.BringToFront();
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        foreach (var button in _buttons) button.Dimmed = false;
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        foreach (var button in _buttons) button.Dimmed = true;
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case Native.WmNcCalcSize:
                var top = Marshal.ReadInt32(m.LParam, sizeof(int));
                base.WndProc(ref m);
                Marshal.WriteInt32(m.LParam, sizeof(int), Native.Zoomed(Handle) ? top + Native.Frame : top);
                m.Result = IntPtr.Zero;
                return;
            case Native.WmNcHitTest:
                base.WndProc(ref m);
                if (m.Result != Native.HitClient) return;
                var y = PointToClient(Native.ScreenPoint(m.LParam)).Y;
                if (y < Native.Frame && FormBorderStyle == FormBorderStyle.Sizable && WindowState == FormWindowState.Normal) m.Result = Native.HitTop;
                else if (y < DragHeight) m.Result = Native.HitCaption;
                return;
        }
        base.WndProc(ref m);
    }

    void AddButton(WindowButtonKind kind, Action click)
    {
        var button = new WindowButton(kind);
        button.Click += (_, _) => click();
        _buttons.Add(button);
        Controls.Add(button);
    }

    void PlaceButtons()
    {
        if (_buttons == null) return;
        var right = ClientSize.Width;
        for (var i = _buttons.Count - 1; i >= 0; i--)
        {
            right -= WindowButton.ButtonWidth;
            _buttons[i].Location = new Point(right, 0);
            _buttons[i].Restore = WindowState == FormWindowState.Maximized;
        }
    }
}

enum WindowButtonKind
{
    Minimize,
    Maximize,
    Close,
}

sealed class WindowButton : Painted
{
    static readonly Color CloseFill = Theme.Accent;

    readonly WindowButtonKind _kind;
    readonly Fade _hover;
    bool _restore;
    bool _dimmed;

    public WindowButton(WindowButtonKind kind)
    {
        _kind = kind;
        Size = new Size(ButtonWidth, Theme.BarHeight);
        TabStop = false;
        SetStyle(ControlStyles.Selectable | ControlStyles.StandardDoubleClick, false);
        _hover = Fade.Hover(this);
    }

    public static int ButtonWidth => Theme.S(44);

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Restore
    {
        get => _restore;
        set
        {
            if (_restore == value) return;
            _restore = value;
            Invalidate();
        }
    }

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Dimmed
    {
        get => _dimmed;
        set
        {
            _dimmed = value;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var board = Parent?.BackColor == Theme.Back;
        var g = Prepare(e, board ? Theme.Back : Theme.Card);
        var close = _kind == WindowButtonKind.Close;
        using (var plate = new SolidBrush(Color.FromArgb((int)(_hover.Value * (close ? 255 : board ? 70 : 255)), close ? CloseFill : board ? Color.Black : Theme.CardHover)))
            g.FillRectangle(plate, ClientRectangle);
        var idle = board ? Theme.Light : Theme.Text;
        if (_dimmed) idle = Motion.Mix(idle, board ? Theme.Back : Theme.Card, 0.4f);
        using var pen = new Pen(_hover.Mix(idle, close ? Theme.OnAccent : board ? Color.White : Theme.Text), Math.Max(1f, Theme.S(12) / 10f));
        var half = Theme.S(5);
        var x = Width / 2f;
        var y = Height / 2f;
        switch (_kind)
        {
            case WindowButtonKind.Minimize:
                g.DrawLine(pen, x - half, y, x + half, y);
                break;
            case WindowButtonKind.Close:
                g.DrawLine(pen, x - half, y - half, x + half, y + half);
                g.DrawLine(pen, x - half, y + half, x + half, y - half);
                break;
            default:
                var shift = _restore ? Theme.S(2) : 0;
                g.DrawRectangle(pen, (int)x - half - (_restore ? 1 : 0), (int)y - half + shift, half * 2 - shift, half * 2 - shift);
                if (_restore) g.DrawLines(pen, [new PointF(x - half + shift, y - half - 1), new PointF(x + half, y - half - 1), new PointF(x + half, y + half - shift - 1)]);
                break;
        }
    }
}

sealed class Dialog : FrameForm
{
    int _answer = -1;

    Dialog(string title, string text, bool danger, string[] buttons) : base(false, Theme.Card)
    {
        DragHeight = Theme.S(64);
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        KeyPreview = true;
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) Close();
        };

        var pad = Theme.S(24);
        var width = Theme.S(440);
        var heading = new Caption { Text = title, Font = Ui.Heading, MaximumSize = new Size(width - WindowButton.ButtonWidth, 0), Location = new Point(pad - Theme.S(1), Theme.S(18)) };
        Controls.Add(heading);
        var body = new Caption { Text = text, Font = Ui.Text, ForeColor = Theme.Muted, MaximumSize = new Size(width, 0), Location = new Point(pad, heading.Bottom + Theme.S(12)) };
        Controls.Add(body);

        var top = body.Bottom + Theme.S(24);
        var right = pad + width;
        for (var i = buttons.Length - 1; i >= 0; i--)
        {
            var index = i;
            var button = i > 0 ? Ui.Flat(buttons[i], Theme.Card, Theme.CardHover, Theme.Text)
                : danger ? Ui.Flat(buttons[i], Theme.Danger, Theme.DangerHover, Theme.OnAccent)
                : Ui.Flat(buttons[i], Theme.Accent, Theme.AccentHover, Theme.OnAccent);
            button.Size = new Size(Math.Max(Theme.S(96), button.FitWidth), Theme.S(34));
            right -= button.Width;
            button.Location = new Point(right, top);
            button.TabIndex = i;
            right -= Theme.S(8);
            button.Click += (_, _) =>
            {
                _answer = index;
                Close();
            };
            Controls.Add(button);
        }
        Size = OuterSize(new Size(width + pad * 2, top + Theme.S(34) + Theme.S(22)));
    }

    public static int Ask(IWin32Window owner, string title, string text, bool danger, params string[] buttons)
    {
        using var dialog = new Dialog(title, text, danger, buttons);
        dialog.ShowDialog(owner);
        return dialog._answer;
    }

    public static Form Sample(string title, string text, bool danger, params string[] buttons)
    {
        return new Dialog(title, text, danger, buttons);
    }
}

sealed class Caption : Label
{
    public Caption()
    {
        AutoSize = true;
        UseMnemonic = false;
        Margin = Padding.Empty;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WmNcHitTest)
        {
            m.Result = Native.HitTransparent;
            return;
        }
        base.WndProc(ref m);
    }
}

sealed class SidePanel : Painted
{
    readonly int _drag;

    public SidePanel(int drag)
    {
        _drag = drag;
        BackColor = Theme.Side;
    }

    public static int Overlap => Theme.S(8);

    public static void Edge(Graphics g, Control control)
    {
        var x = control.Width - Overlap;
        var state = g.Save();
        g.SetClip(new Rectangle(x, 0, Overlap, control.Height), CombineMode.Intersect);
        Backdrop.Paint(g, control, Theme.Back);
        for (var i = 0; i < Overlap; i++)
        {
            var fade = 1f - i / (float)Overlap;
            using var brush = new SolidBrush(Color.FromArgb((int)(90 * fade * fade), 0, 0, 0));
            g.FillRectangle(brush, x + i, 0, 1, control.Height);
        }
        g.Restore(state);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Edge(Prepare(e, Theme.Side), this);
    }

    protected override void WndProc(ref Message m)
    {
        if (!Native.PassToWindow(ref m, this, _drag)) base.WndProc(ref m);
    }
}

public abstract class PageBase : Painted
{
    const float PhotoAngle = 5f;
    static readonly SizeF PhotoSize = new(106, 120);

    readonly string _title;
    readonly Piece _photo;
    string _subtitle = "";
    Chip[] _marks = [];
    Color _subtitleColor = Theme.Muted;

    protected PageBase(string title, string photo)
    {
        _title = title;
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        _photo = Piece.Make(PhotoSize, PhotoAngle, Theme.Factor, Theme.Clip, g => Piece.Polaroid(g, PhotoSize, Art.Get(photo), ""));
    }

    protected static int Pad => Theme.S(24);

    protected static int Top1 => Theme.S(108);

    protected int Inner => Width - Pad * 2;

    Rectangle Header => new(Pad, Theme.S(16), Width - Pad - FrameForm.ButtonsWidth - Theme.S(152), Theme.S(76));

    protected void Subtitle(string text, Color? color = null)
    {
        _subtitleColor = color ?? Theme.Muted;
        _subtitle = text;
        Invalidate(Header);
    }

    protected void Marks(params Chip[] marks)
    {
        _marks = marks;
        Invalidate(Header);
    }

    protected abstract void Place();

    protected override void OnControlAdded(ControlEventArgs e)
    {
        base.OnControlAdded(e);
        if (e.Control is not { } control || Papers(control) == null) return;
        control.VisibleChanged += (_, _) => Invalidate();
        control.LocationChanged += (_, _) => Invalidate();
        control.SizeChanged += (_, _) => Invalidate();
    }

    protected override void OnControlRemoved(ControlEventArgs e)
    {
        base.OnControlRemoved(e);
        Invalidate();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Width == 0 || Height == 0) return;
        SuspendLayout();
        Place();
        ResumeLayout(false);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e, Theme.Back);
        foreach (Control control in Controls)
        {
            if (!control.Visible || Papers(control) is not { } papers) continue;
            foreach (var paper in papers) Sheet.Shadow(g, new Rectangle(control.Left + paper.X, control.Top + paper.Y, paper.Width, paper.Height));
        }

        var header = Header;
        Sheet.Draw(g, header);
        var left = header.X + Theme.S(18);
        var width = header.Width - Theme.S(30);
        TextRenderer.DrawText(g, _title, Ui.Title, new Rectangle(left, header.Y + Theme.S(11), width, Theme.S(34)), Theme.Text, Ui.Plain);
        TextRenderer.DrawText(g, _subtitle, Ui.Small, new Rectangle(left + Theme.S(1), header.Y + Theme.S(48), width, Theme.S(20)), _subtitleColor, Ui.Plain);
        if (_marks.Length > 0)
        {
            var shift = _subtitle.Length == 0 ? 0 : TextRenderer.MeasureText(g, _subtitle, Ui.Small, Size.Empty, Ui.Raw).Width + Theme.S(12);
            Plates.Flow(g, _marks, left + Theme.S(1) + shift, header.Y + Theme.S(46), width - shift);
        }
        _photo.Draw(g, new PointF(Width - FrameForm.ButtonsWidth - Theme.S(76), Theme.S(42)), Theme.Factor);
    }

    protected override void WndProc(ref Message m)
    {
        if (!Native.PassToWindow(ref m, this, Header.Bottom)) base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _photo.Dispose();
        base.Dispose(disposing);
    }

    static IEnumerable<Rectangle>? Papers(Control control)
    {
        return control switch
        {
            ISheets sheets => sheets.Sheets,
            ScrollSheet => [new Rectangle(0, 0, control.Width, control.Height)],
            _ => null,
        };
    }
}
