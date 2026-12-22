using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace DeadlockTrainer.Launcher;

public class FrameForm : Form
{
    readonly List<WindowButton> _buttons = new();

    protected FrameForm(bool resizable)
    {
        Text = "Deadlock Trainer";
        if (Ui.AppIcon != null) Icon = Ui.AppIcon;
        BackColor = Theme.Back;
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
        Native.DarkFrame(Handle);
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
    static readonly Color CloseFill = Color.FromArgb(196, 60, 50);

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
        var g = Prepare(e, Theme.Back);
        var inset = Theme.S(3);
        var plate = new Rectangle(inset, inset, Width - inset * 2 - 1, Height - inset * 2 - 1);
        Ui.Card(g, plate, _hover.Mix(Theme.Back, _kind == WindowButtonKind.Close ? CloseFill : Theme.CardHover));
        using var pen = new Pen(_hover.Mix(_dimmed ? Theme.Border : Theme.Muted, Theme.Text), Math.Max(1f, Theme.S(12) / 10f));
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
                using (var path = Ui.Round(new Rectangle((int)x - half - (_restore ? 1 : 0), (int)y - half + shift, half * 2 - shift, half * 2 - shift), Theme.S(1)))
                    g.DrawPath(pen, path);
                if (_restore) g.DrawLines(pen, [new PointF(x - half + shift, y - half - 1), new PointF(x + half, y - half - 1), new PointF(x + half, y + half - shift - 1)]);
                break;
        }
    }
}

sealed class Dialog : FrameForm
{
    int _answer = -1;

    Dialog(string title, string text, bool danger, string[] buttons) : base(false)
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
                : danger ? Ui.Flat(buttons[i], Theme.Danger, Theme.DangerHover, Theme.Text, Ui.Strong)
                : Ui.Flat(buttons[i], Theme.Accent, Theme.AccentHover, Theme.Text, Ui.Strong);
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

sealed class SidePanel : Panel
{
    readonly int _drag;

    public SidePanel(int drag)
    {
        _drag = drag;
        BackColor = Theme.Side;
        DoubleBuffered = true;
    }

    protected override void WndProc(ref Message m)
    {
        if (!Native.PassToWindow(ref m, this, _drag)) base.WndProc(ref m);
    }
}

public abstract class PageBase : Control
{
    readonly Caption _title = new() { Font = Ui.Title };
    readonly Caption _subtitle = new() { Font = Ui.Text, ForeColor = Theme.Muted, AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };

    protected PageBase(string title)
    {
        BackColor = Theme.Back;
        ForeColor = Theme.Text;
        DoubleBuffered = true;
        _title.Text = title;
        _title.Location = new Point(Pad - Theme.S(4), Theme.S(12));
        Controls.Add(_title);
        Controls.Add(_subtitle);
    }

    protected static int Pad => Theme.S(24);

    protected static int Top1 => Theme.S(62);

    protected int Inner => Width - Pad * 2;

    protected void Subtitle(string text, Color? color = null)
    {
        _subtitle.ForeColor = color ?? Theme.Muted;
        _subtitle.Text = text;
    }

    protected abstract void Place();

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Width == 0 || Height == 0) return;
        var left = _title.Left + _title.PreferredWidth + Theme.S(8);
        _subtitle.SetBounds(left, Theme.S(20), Width - left - FrameForm.ButtonsWidth - Theme.S(8), Theme.S(28));
        SuspendLayout();
        Place();
        ResumeLayout(false);
    }

    protected override void WndProc(ref Message m)
    {
        if (!Native.PassToWindow(ref m, this, Theme.BarHeight)) base.WndProc(ref m);
    }
}
