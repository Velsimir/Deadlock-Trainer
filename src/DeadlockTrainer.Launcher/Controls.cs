using System.ComponentModel;
using System.Drawing.Drawing2D;

namespace DeadlockTrainer.Launcher;

public abstract class Painted : Control
{
    protected Painted()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
    }

    protected Graphics Prepare(PaintEventArgs e, Color back)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        Backdrop.Paint(g, this, back);
        return g;
    }
}

public sealed class FlatButton : Painted
{
    readonly Color _fill;
    readonly Color _hoverFill;
    readonly Fade _hover;
    readonly Fade _press;

    public FlatButton(string text, Color fill, Color hoverFill, Color fore, Font font)
    {
        _fill = fill;
        _hoverFill = hoverFill;
        Text = text;
        ForeColor = fore;
        Font = font;
        Cursor = Cursors.Hand;
        Height = Theme.ControlHeight;
        SetStyle(ControlStyles.Selectable | ControlStyles.StandardClick, true);
        SetStyle(ControlStyles.StandardDoubleClick, false);
        _hover = Fade.Hover(this);
        _press = new Fade(this);
    }

    public int FitWidth => TextRenderer.MeasureText(Text, Font, Size.Empty, Ui.Raw).Width + Theme.S(28);

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) _press.To(true);
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _press.To(false);
        base.OnMouseUp(e);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        return keyData == Keys.Enter || base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Space or Keys.Enter)
        {
            e.Handled = true;
            OnClick(EventArgs.Empty);
        }
        base.OnKeyDown(e);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Invalidate();
        base.OnEnabledChanged(e);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        Invalidate();
        base.OnTextChanged(e);
    }

    protected override void OnGotFocus(EventArgs e)
    {
        Invalidate();
        base.OnGotFocus(e);
    }

    protected override void OnLostFocus(EventArgs e)
    {
        Invalidate();
        base.OnLostFocus(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e, BackColor);
        var fill = _hover.Mix(_fill, _hoverFill);
        if (_press.Value > 0f) fill = Motion.Mix(fill, Color.Black, 0.12f * _press.Value);
        if (!Enabled) fill = Theme.Card;
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        Ui.Card(g, bounds, fill);
        if (!Enabled)
        {
            using var dashed = new Pen(Theme.Border) { DashPattern = [4f, 3f] };
            g.DrawRectangle(dashed, bounds);
        }
        else if (_fill == Theme.Card && (BackColor == Theme.Card || BackColor == Theme.Clip))
        {
            Ui.Outline(g, bounds, Theme.Text);
        }
        if (Focused && ShowFocusCues) Ui.Outline(g, Rectangle.Inflate(bounds, -Theme.S(3), -Theme.S(3)), ForeColor);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(0, 0, Width, Height), Enabled ? ForeColor : Theme.Muted, Ui.Plain | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

public sealed class TextLink : Painted
{
    readonly Color _color;
    readonly Fade _hover;
    bool _shown;

    public TextLink(Color color, Action click)
    {
        _color = color;
        Font = Ui.Small;
        Cursor = Cursors.Hand;
        _hover = Fade.Hover(this);
        Click += (_, _) => click();
        Visible = false;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Shown
    {
        get => _shown;
        set
        {
            _shown = value;
            Visible = value;
        }
    }

    protected override void OnTextChanged(EventArgs e)
    {
        Size = TextRenderer.MeasureText(Text, Font, Size.Empty, Ui.Raw) + new Size(Theme.S(2), Theme.S(4));
        Invalidate();
        base.OnTextChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e, BackColor);
        var color = _hover.Mix(_color, Color.White);
        TextRenderer.DrawText(g, Text, Font, Point.Empty, color, Ui.Raw);
        using var pen = new Pen(Color.FromArgb((int)(90 + 165 * _hover.Value), color));
        g.DrawLine(pen, 0, Height - Theme.S(3), Width - Theme.S(2), Height - Theme.S(3));
    }
}

public sealed class TextField : Painted
{
    readonly TextBox _box = new() { BorderStyle = BorderStyle.None, BackColor = Theme.Clip, ForeColor = Theme.Text, Font = Ui.Text };
    readonly Fade _hover;
    readonly Fade _focus;

    public TextField(string placeholder, int maxLength)
    {
        Height = Theme.ControlHeight;
        Cursor = Cursors.IBeam;
        _hover = Fade.Hover(this);
        _focus = new Fade(this);
        _box.PlaceholderText = placeholder;
        _box.MaxLength = maxLength;
        _box.MouseEnter += (_, _) => _hover.To(true);
        _box.MouseLeave += (_, _) => _hover.To(false);
        _box.GotFocus += (_, _) => _focus.To(true);
        _box.LostFocus += (_, _) =>
        {
            _focus.To(false);
            Committed?.Invoke();
        };
        _box.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            Committed?.Invoke();
        };
        Controls.Add(_box);
    }

    public event Action? Committed;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Value
    {
        get => _box.Text;
        set => _box.Text = value;
    }

    protected override void OnClick(EventArgs e)
    {
        _box.Focus();
        base.OnClick(e);
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        _box.Width = Width - Theme.S(20);
        _box.Location = new Point(Theme.S(10), (Height - _box.Height) / 2);
        base.OnSizeChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e, BackColor);
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        Ui.Card(g, bounds, Theme.Clip);
        Ui.Outline(g, bounds, _focus.Mix(_hover.Mix(Theme.Border, Theme.Text), Theme.Accent));
    }
}

public sealed class Picker : Painted
{
    readonly string _caption;
    readonly Fade _hover;
    List<(string Text, string Value)> _options = new();
    string _value = "";
    DateTime _closedUtc;

    public Picker(string caption)
    {
        _caption = caption;
        Height = Theme.ControlHeight;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.Selectable, true);
        SetStyle(ControlStyles.StandardDoubleClick, false);
        _hover = Fade.Hover(this);
    }

    public event Action? Changed;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string Value
    {
        get => _value;
        set
        {
            _value = _options.Any(o => o.Value == value) ? value : _options.Count > 0 ? _options[0].Value : "";
            Invalidate();
        }
    }

    public int Number => int.TryParse(_value, out var number) ? number : 0;

    public void SetOptions(IEnumerable<(string Text, string Value)> options, string value)
    {
        _options = options.ToList();
        Value = value;
    }

    public DropList CreateList()
    {
        return new DropList(_options, _value, Width);
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (_options.Count == 0 || DateTime.UtcNow - _closedUtc < TimeSpan.FromMilliseconds(200)) return;
        var list = CreateList();
        list.Picked += value =>
        {
            if (_value == value) return;
            _value = value;
            Invalidate();
            Changed?.Invoke();
        };
        list.Closed += (_, _) =>
        {
            _closedUtc = DateTime.UtcNow;
            BeginInvoke(list.Dispose);
        };
        list.Show(this, new Point(0, Height + Theme.S(4)));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e, BackColor);
        var bounds = new Rectangle(0, 0, Width - 1, Height - 1);
        Ui.Card(g, bounds, _hover.Mix(Theme.Card, Theme.CardHover));
        if (BackColor == Theme.Card || BackColor == Theme.Clip) Ui.Outline(g, bounds, Theme.Text);
        var current = _options.FirstOrDefault(o => o.Value == _value).Text ?? "";
        var arrow = Theme.S(22);
        var caption = TextRenderer.MeasureText(g, _caption, Ui.Small, Size.Empty, Ui.Raw).Width;
        var left = Theme.S(10);
        TextRenderer.DrawText(g, _caption, Ui.Small, new Rectangle(left, 0, caption, Height), Theme.Muted, Ui.Raw | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, current, Ui.Small, new Rectangle(left + caption + Theme.S(6), 0, Width - left - caption - Theme.S(6) - arrow, Height), Theme.Text, Ui.Plain | TextFormatFlags.VerticalCenter);
        using var pen = new Pen(_hover.Mix(Theme.Muted, Theme.Text), Theme.S(1) + 0.5f);
        var x = Width - arrow + Theme.S(4);
        var y = Height / 2 - Theme.S(2);
        g.DrawLines(pen, [new Point(x, y), new Point(x + Theme.S(4), y + Theme.S(4)), new Point(x + Theme.S(8), y)]);
    }
}

public sealed class DropList : ToolStripDropDown
{
    public DropList(List<(string Text, string Value)> options, string value, int width)
    {
        var rows = new DropRows(options, value, width);
        rows.Picked += picked =>
        {
            Close();
            Picked?.Invoke(picked);
        };
        AutoSize = false;
        Padding = Padding.Empty;
        BackColor = Theme.Clip;
        DropShadowEnabled = true;
        Renderer = new ToolStripProfessionalRenderer(new Colors());
        Items.Add(new ToolStripControlHost(rows) { AutoSize = false, Margin = Padding.Empty, Padding = Padding.Empty, Size = rows.Size });
        Size = rows.Size;
        Opened += (_, _) => rows.Focus();
    }

    public event Action<string>? Picked;

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.RoundPopup(Handle);
    }

    sealed class Colors : ProfessionalColorTable
    {
        public override Color MenuBorder => Theme.Border;
        public override Color ToolStripDropDownBackground => Theme.Clip;
    }
}

sealed class DropRows : Painted
{
    const int Shown = 14;

    static int Row => Theme.S(30);
    static int Edge => Theme.S(5);

    readonly List<(string Text, string Value)> _options;
    readonly string _value;
    readonly RowFade _rows;
    int _first;

    public DropRows(List<(string Text, string Value)> options, string value, int width)
    {
        _options = options;
        _value = value;
        BackColor = Theme.Clip;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.Selectable, true);
        var text = options.Count == 0 ? 0 : options.Max(o => TextRenderer.MeasureText(o.Text, Ui.Text, Size.Empty, Ui.Raw).Width);
        Size = new Size(Math.Max(width, text + Theme.S(36)), Edge * 2 + Row * Math.Min(Shown, options.Count));
        _rows = new RowFade(this, RowBounds);
        _first = Math.Clamp(options.FindIndex(o => o.Value == value) - Shown + 1, 0, Math.Max(0, options.Count - Shown));
    }

    public event Action<string>? Picked;

    Rectangle RowBounds(int index)
    {
        return new Rectangle(Edge, Edge + Row * (index - _first), Width - Edge * 2 - 1, Row);
    }

    int At(int y)
    {
        var index = (y - Edge) / Row + _first;
        return y >= Edge && index < _options.Count ? index : -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        _rows.Hover(At(e.Y));
        base.OnMouseMove(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        var first = Math.Clamp(_first - Math.Sign(e.Delta) * 2, 0, Math.Max(0, _options.Count - Shown));
        if (first != _first)
        {
            _first = first;
            Invalidate();
        }
        base.OnMouseWheel(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        var index = At(e.Y);
        if (e.Button == MouseButtons.Left && index >= 0) Picked?.Invoke(_options[index].Value);
        base.OnMouseUp(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e, Theme.Clip);
        for (var i = _first; i < _options.Count && i < _first + Shown; i++)
        {
            var bounds = RowBounds(i);
            Ui.Card(g, new Rectangle(bounds.X, bounds.Y + 1, bounds.Width, bounds.Height - 2), Motion.Mix(Theme.Clip, Theme.CardHover, _rows[i]));
            TextRenderer.DrawText(g, _options[i].Text, Ui.Text, new Rectangle(bounds.X + Theme.S(10), bounds.Y, bounds.Width - Theme.S(16), bounds.Height), _options[i].Value == _value ? Theme.Accent : Theme.Text, Ui.Plain | TextFormatFlags.VerticalCenter);
        }
    }
}

public sealed class Toggle : Painted
{
    readonly Fade _hover;
    readonly Fade _switch;
    bool _on;

    public Toggle(string text)
    {
        Text = text;
        Height = Theme.ControlHeight;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.StandardDoubleClick, false);
        _hover = Fade.Hover(this);
        _switch = new Fade(this);
    }

    public event Action? Changed;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool On
    {
        get => _on;
        set
        {
            _on = value;
            _switch.Set(value);
        }
    }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        _on = !_on;
        _switch.To(_on);
        Changed?.Invoke();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e, BackColor);
        var track = new Rectangle(0, (Height - Theme.S(18)) / 2, Theme.S(36), Theme.S(18));
        var fill = _switch.Mix(_hover.Mix(Theme.Track, Theme.CardPress), _hover.Mix(Theme.Accent, Theme.AccentHover));
        using (var brush = new SolidBrush(fill)) g.FillRectangle(brush, track);
        Ui.Outline(g, new Rectangle(track.X, track.Y, track.Width - 1, track.Height - 1), _switch.Mix(Theme.Text, fill));
        var knob = Theme.S(12);
        var from = track.X + Theme.S(3);
        var to = track.Right - knob - Theme.S(3);
        using (var brush = new SolidBrush(_switch.Mix(Theme.Text, Theme.OnAccent)))
            g.FillRectangle(brush, (int)(from + (to - from) * _switch.Value), track.Y + (track.Height - knob) / 2, knob, knob);
        TextRenderer.DrawText(g, Text, Ui.Text, new Rectangle(track.Right + Theme.S(12), 0, Width - track.Right - Theme.S(12), Height), Theme.Text, Ui.Plain | TextFormatFlags.VerticalCenter);
    }
}

public sealed class NavButton : Painted
{
    static readonly Font NavFont = Fonts.Mono(11.5f);
    static readonly Font BadgeFont = Fonts.Mono(8.5f);

    readonly Fade _hover;
    readonly Fade _select;
    bool _selected;
    int _badge;

    public NavButton(string text)
    {
        Text = text;
        Cursor = Cursors.Hand;
        _hover = Fade.Hover(this);
        _select = new Fade(this);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            if (IsHandleCreated) _select.To(value);
            else _select.Set(value);
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public int Badge
    {
        get => _badge;
        set
        {
            _badge = value;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e, Theme.Side);
        SidePanel.Edge(g, this);
        var tab = (int)MathF.Round(Width * _select.Value);
        if (tab > 0) Ui.Fill(g, new Rectangle(0, 0, tab, Height), Theme.Card);

        var ink = Motion.Mix(_hover.Mix(Theme.LightMuted, Color.White), Theme.Text, _select.Value);
        TextRenderer.DrawText(g, Text, NavFont, new Rectangle(Theme.S(22), 0, Width - Theme.S(66), Height), ink, Ui.Plain | TextFormatFlags.VerticalCenter);
        if (_badge <= 0) return;

        var size = Theme.S(20);
        var bounds = new Rectangle(Width - size - Theme.S(28), (Height - size) / 2, size, size);
        using (var brush = new SolidBrush(Theme.Accent))
            g.FillEllipse(brush, bounds);
        TextRenderer.DrawText(g, _badge.ToString(), BadgeFont, bounds, Theme.OnAccent, Ui.Raw | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

public sealed class BoardLabel : Painted
{
    readonly bool _wrap;

    public BoardLabel(Font font, Color color, bool wrap)
    {
        _wrap = wrap;
        Font = font;
        ForeColor = color;
        BackColor = Theme.Back;
        SetStyle(ControlStyles.Selectable, false);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        Invalidate();
        base.OnTextChanged(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e, BackColor);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, ForeColor, _wrap ? Ui.Wrap : Ui.Plain | TextFormatFlags.VerticalCenter);
    }
}
