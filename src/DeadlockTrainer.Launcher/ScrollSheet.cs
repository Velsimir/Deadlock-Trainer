using System.Drawing.Drawing2D;

namespace DeadlockTrainer.Launcher;

public sealed class ScrollSheet : Painted
{
    static int BarSpace => Theme.S(16);
    static int BarWidth => Theme.S(6);

    readonly Control _content;
    readonly Fade _hover;
    int _offset;
    int _grab = -1;

    public ScrollSheet(Control content)
    {
        _content = content;
        BackColor = Theme.Card;
        _hover = new Fade(this);
        Controls.Add(content);
        content.SizeChanged += (_, _) => Offset = _offset;
    }

    static int EdgeX => Theme.S(14);
    static int EdgeY => Theme.S(10);

    public int FullHeight => _content.Height + EdgeY * 2;

    public int Room => Width - EdgeX - BarSpace;

    public int Offset
    {
        get => _offset;
        private set
        {
            _offset = Math.Clamp(value, 0, Longest);
            _content.Location = new Point(EdgeX, EdgeY - _offset);
            Invalidate(new Rectangle(Width - BarSpace, 0, BarSpace, Height));
        }
    }

    int Longest => Math.Max(0, FullHeight - Height);

    Rectangle Thumb
    {
        get
        {
            if (Longest == 0) return Rectangle.Empty;
            var track = Height - Theme.S(8);
            var length = Math.Max(Theme.S(36), (int)(track * (long)Height / (Height + Longest)));
            return new Rectangle(Width - (BarSpace + BarWidth) / 2, Theme.S(4) + (int)((track - length) * (long)_offset / Longest), BarWidth, length);
        }
    }

    public void ScrollTo(int offset)
    {
        Offset = offset;
    }

    public void Reveal(int top, int bottom)
    {
        if (top < _offset) Offset = top == 0 ? 0 : top + EdgeY;
        else if (bottom + EdgeY > _offset + Height) Offset = bottom + EdgeY * 2 - Height;
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        Offset = _offset;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (Longest == 0) return;
        Offset = _offset - Math.Sign(e.Delta) * Theme.S(28) * Math.Max(1, SystemInformation.MouseWheelScrollLines);
        if (e is HandledMouseEventArgs handled) handled.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _hover.To(_grab >= 0 || e.X >= Width - BarSpace);
        if (_grab < 0) return;
        var free = Height - Theme.S(8) - Thumb.Height;
        if (free > 0) Offset = (int)((e.Y - _grab - Theme.S(4)) * (long)Longest / free);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        var thumb = Thumb;
        if (e.Button != MouseButtons.Left || thumb.IsEmpty || e.X < Width - BarSpace) return;
        if (e.Y >= thumb.Top && e.Y < thumb.Bottom) _grab = e.Y - thumb.Top;
        else Offset = _offset + (e.Y < thumb.Top ? -Height : Height) * 9 / 10;
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _grab = -1;
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_grab < 0) _hover.To(false);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e, BackColor);
        var thumb = Thumb;
        if (thumb.IsEmpty) return;
        using var brush = new SolidBrush(_hover.Mix(Theme.Track, Theme.Border));
        using var path = Ui.Round(thumb, BarWidth / 2);
        g.FillPath(brush, path);
    }
}
