using System.Drawing.Drawing2D;

namespace DeadlockTrainer.Launcher;

public sealed class Picker : Control
{
    sealed class MenuColors : ProfessionalColorTable
    {
        public override Color MenuItemSelected => Theme.CardHover;
        public override Color MenuItemSelectedGradientBegin => Theme.CardHover;
        public override Color MenuItemSelectedGradientEnd => Theme.CardHover;
        public override Color MenuItemBorder => Theme.CardHover;
        public override Color MenuBorder => Theme.Border;
        public override Color ToolStripDropDownBackground => Theme.Card;
        public override Color ImageMarginGradientBegin => Theme.Card;
        public override Color ImageMarginGradientMiddle => Theme.Card;
        public override Color ImageMarginGradientEnd => Theme.Card;
    }

    readonly string _caption;
    readonly ContextMenuStrip _menu = new() { ShowImageMargin = false, ShowCheckMargin = false, BackColor = Theme.Card, ForeColor = Theme.Text, Font = Ui.Text, Renderer = new ToolStripProfessionalRenderer(new MenuColors()) };
    List<(string Text, string Value)> _options = new();
    string _value = "";
    bool _hover;

    public Picker(string caption)
    {
        _caption = caption;
        Height = Theme.S(26);
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
    }

    public event Action? Changed;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Color Fill { get; set; } = Theme.Card;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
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

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        _menu.Items.Clear();
        foreach (var option in _options)
        {
            var item = new ToolStripMenuItem(option.Text) { ForeColor = option.Value == _value ? Theme.Gold : Theme.Text, Padding = new Padding(Theme.S(4), Theme.S(3), Theme.S(4), Theme.S(3)) };
            item.Click += (_, _) =>
            {
                if (_value == option.Value) return;
                _value = option.Value;
                Invalidate();
                Changed?.Invoke();
            };
            _menu.Items.Add(item);
        }
        _menu.MinimumSize = new Size(Width, 0);
        _menu.Show(this, new Point(0, Height + 1));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(Parent?.BackColor ?? Theme.Back);
        Ui.Card(g, new Rectangle(0, 0, Width - 1, Height - 1), _hover ? Theme.CardHover : Fill);
        var current = _options.FirstOrDefault(o => o.Value == _value).Text ?? "";
        var arrow = Theme.S(20);
        var caption = TextRenderer.MeasureText(g, _caption, Ui.Small, Size.Empty, TextFormatFlags.NoPadding).Width;
        var left = Theme.S(9);
        TextRenderer.DrawText(g, _caption, Ui.Small, new Rectangle(left, 0, caption, Height), Theme.Muted, TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
        TextRenderer.DrawText(g, current, Ui.Small, new Rectangle(left + caption + Theme.S(5), 0, Width - left - caption - Theme.S(5) - arrow, Height), Theme.Text, Ui.Plain | TextFormatFlags.VerticalCenter);
        using var pen = new Pen(Theme.Muted, Theme.S(1) + 0.5f);
        var x = Width - arrow + Theme.S(4);
        var y = Height / 2 - Theme.S(2);
        g.DrawLines(pen, [new Point(x, y), new Point(x + Theme.S(4), y + Theme.S(4)), new Point(x + Theme.S(8), y)]);
    }
}

public sealed class Toggle : Control
{
    bool _on;
    bool _hover;

    public Toggle(string text)
    {
        Text = text;
        Height = Theme.S(28);
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
    }

    public event Action? Changed;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool On
    {
        get => _on;
        set
        {
            _on = value;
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

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        _on = !_on;
        Invalidate();
        Changed?.Invoke();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        g.Clear(Parent?.BackColor ?? Theme.Back);
        var track = new Rectangle(0, (Height - Theme.S(18)) / 2, Theme.S(36), Theme.S(18));
        using (var path = Ui.Round(track, track.Height / 2))
        using (var brush = new SolidBrush(_on ? Theme.Accent : _hover ? Theme.Border : Theme.Card))
            g.FillPath(brush, path);
        var knob = Theme.S(12);
        using (var brush = new SolidBrush(_on ? Theme.Text : Theme.Muted))
            g.FillEllipse(brush, _on ? track.Right - knob - Theme.S(3) : track.X + Theme.S(3), track.Y + (track.Height - knob) / 2, knob, knob);
        TextRenderer.DrawText(g, Text, Ui.Text, new Rectangle(track.Right + Theme.S(12), 0, Width - track.Right - Theme.S(12), Height), Theme.Text, Ui.Plain | TextFormatFlags.VerticalCenter);
    }
}
