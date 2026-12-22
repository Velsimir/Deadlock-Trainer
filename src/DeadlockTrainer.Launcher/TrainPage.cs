using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace DeadlockTrainer.Launcher;

sealed class TrainPage : Painted
{
    const float BoardWidth = 880f;
    const float BoardHeight = 690f;
    const float LargestZoom = 1.7f;
    const float SheetAngle = -1f;
    const float NoteAngle = 0.6f;
    const float HoverLift = 3f;
    const float FogSpeed = 9f;
    const int FogInterval = 80;
    const int BusyCheckMs = 2000;
    const int SettleMs = 150;

    static readonly RectangleF SheetFrame = new(32, 44, 384, 620);
    static readonly RectangleF PhotoFrame = new(26, 100, 332, 214);
    static readonly RectangleF FactsFrame = new(26, 314, 332, 72);
    static readonly RectangleF ReasonFrame = new(26, 400, 332, 72);
    static readonly RectangleF ButtonFrame = new(26, 486, 332, 58);
    static readonly SizeF SnapSize = new(142, 180);
    static readonly PointF SheetPin = new(390, 80);
    static readonly PointF NotePlace = new(470, 490);
    static readonly SizeF NoteSize = new(376, 172);

    static readonly (PointF Corner, float Angle)[] Places =
    [
        (new PointF(470, 50), -4f),
        (new PointF(664, 40), 5f),
        (new PointF(480, 272), 3f),
        (new PointF(670, 260), -5f),
    ];

    readonly Action<TrainingMode, string> _run;
    readonly TextLink[] _links;
    readonly int[] _slots = [1, 2, 3, 4];
    readonly Fade[] _lifts;
    readonly Fade _button;
    readonly Fade _press;
    readonly Fade _turn;
    readonly System.Windows.Forms.Timer _fogTimer = new() { Interval = FogInterval };
    readonly System.Windows.Forms.Timer _settle = new() { Interval = SettleMs };
    readonly Piece?[] _snaps = new Piece?[4];
    readonly Piece?[] _oldSnaps = new Piece?[4];
    Piece? _sheet;
    Piece? _oldSheet;
    Piece? _note;
    Bitmap? _fog;
    float _fogShift;
    long _busyCheckAt;
    bool _wasBusy;
    float _zoom = 1f;
    PointF _origin;
    PointF _noteCenter;
    int _current;
    int _hover = -1;
    int _changedSlot = -1;
    bool _canRun = true;
    bool _touched;
    TrainInfo _info = new();
    string _status = "";
    Color _statusColor = Theme.Muted;

    public TrainPage(Action<TrainingMode, string> run, TextLink[] links)
    {
        _run = run;
        _links = links;
        BackColor = Theme.Back;
        SetStyle(ControlStyles.Selectable, true);
        SetStyle(ControlStyles.StandardDoubleClick, false);
        _lifts = Places.Select(_ => new Fade(this)).ToArray();
        _button = new Fade(this);
        _press = new Fade(this);
        _turn = new Fade(this, 180f);
        _turn.Set(true);
        _fogTimer.Tick += (_, _) => DriftFog();
        _settle.Tick += (_, _) => Redraw();
        Controls.AddRange(links);
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<bool> Busy { get; set; } = () => false;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool CanRun
    {
        get => _canRun;
        set
        {
            _canRun = value;
            Invalidate();
        }
    }

    public string Status => _status;

    public bool Failed => _statusColor == Theme.Error;

    public long StatusSince { get; private set; }

    TrainingMode Mode => TrainingMode.All[_current];

    float Scale1 => Theme.Factor * _zoom;

    PointF SheetCenter => new(SheetFrame.X + SheetFrame.Width / 2, SheetFrame.Y + SheetFrame.Height / 2);

    public void SetStatus(string text, Color color)
    {
        if (_status == text && _statusColor == color) return;
        _status = text;
        _statusColor = color;
        StatusSince = Environment.TickCount64;
        _note?.Dispose();
        _note = null;
        Invalidate();
    }

    public void Show(TrainInfo info)
    {
        _info = info;
        var advised = Array.FindIndex(TrainingMode.All, m => m.Key == info.Advice?.Mode);
        var slot = Array.IndexOf(_slots, advised);
        if (!_touched && slot >= 0) (_current, _slots[slot]) = (_slots[slot], _current);
        Redraw();
    }

    public void PlaceLinks()
    {
        var left = Theme.S(32);
        foreach (var link in _links)
        {
            if (!link.Shown) continue;
            link.Location = new Point(left, Height - Theme.S(34));
            left = link.Right + Theme.S(18);
        }
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        if (Width == 0 || Height == 0) return;
        var width = Width / Theme.Factor;
        var height = (Height - Theme.S(30)) / Theme.Factor;
        var zoom = Math.Clamp(Math.Min(width / BoardWidth, height / BoardHeight), 0.8f, LargestZoom);
        if (Math.Abs(zoom - _zoom) > 0.001f)
        {
            _zoom = zoom;
            _settle.Stop();
            if (_sheet != null) _settle.Start();
        }
        _origin = new PointF((width - BoardWidth * _zoom) / 2 * Theme.Factor, Math.Max(0, (height - BoardHeight * _zoom) / 2 * Theme.Factor));
        PlaceLinks();
    }

    void Redraw()
    {
        _settle.Stop();
        DropPieces();
        Invalidate();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        _fogTimer.Enabled = Visible && Motion.Allowed;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        SetHover(At(e.Location));
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        SetHover(-1);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        if (e.Button != MouseButtons.Left) return;
        var target = At(e.Location);
        if (target == Places.Length) _press.To(true);
        else if (target >= 0) Choose(target);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (_press.On && At(e.Location) == Places.Length) Run();
        _press.To(false);
    }

    protected override bool IsInputKey(Keys keyData)
    {
        return keyData is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Enter || base.IsInputKey(keyData);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.KeyCode)
        {
            case Keys.Enter or Keys.Space:
                Run();
                break;
            case Keys.Right or Keys.Down:
                Step(1);
                break;
            case Keys.Left or Keys.Up:
                Step(-1);
                break;
        }
    }

    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        Invalidate();
    }

    protected override void OnLostFocus(EventArgs e)
    {
        base.OnLostFocus(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = Prepare(e, Theme.Back);
        var turn = _turn.Value;

        _sheet ??= MakeSheet(Mode);
        _sheet.Draw(g, ToScreen(SheetCenter), Scale1);
        if (turn < 1f) _oldSheet?.Draw(g, ToScreen(SheetCenter), Scale1, 1f - turn);
        DrawFog(g);
        DrawButton(g);

        for (var i = 0; i < Places.Length; i++)
        {
            var center = SnapCenter(i);
            _snaps[i] ??= MakeSnap(i);
            _snaps[i]!.Draw(g, ToScreen(center), Scale1);
            if (turn < 1f && i == _changedSlot) _oldSnaps[i]?.Draw(g, ToScreen(center), Scale1, 1f - turn);
        }

        DrawThreads(g);
        _note ??= MakeNote();
        _note.Draw(g, ToScreen(_noteCenter), Scale1);
    }

    protected override void WndProc(ref Message m)
    {
        if (!Native.PassToWindow(ref m, this, Theme.BarHeight)) base.WndProc(ref m);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _fogTimer.Dispose();
            _settle.Dispose();
            _fog?.Dispose();
            DropPieces();
        }
        base.Dispose(disposing);
    }

    void Run()
    {
        if (_canRun || !Mode.Available) _run(Mode, Advised(Mode)?.Location ?? "");
    }

    void Step(int step)
    {
        var next = (_current + step + TrainingMode.All.Length) % TrainingMode.All.Length;
        Choose(Array.IndexOf(_slots, next));
    }

    DayAdvice? Advised(TrainingMode mode)
    {
        return _info.Advice is { } advice && advice.Mode == mode.Key ? advice : null;
    }

    void Choose(int slot)
    {
        if (slot < 0) return;
        _touched = true;
        _oldSheet?.Dispose();
        _oldSheet = _sheet;
        _sheet = null;
        for (var i = 0; i < _oldSnaps.Length; i++)
        {
            _oldSnaps[i]?.Dispose();
            _oldSnaps[i] = null;
        }
        _oldSnaps[slot] = _snaps[slot];
        _snaps[slot] = null;
        (_current, _slots[slot]) = (_slots[slot], _current);
        _changedSlot = slot;
        _turn.Set(false);
        _turn.To(true);
    }

    void SetHover(int target)
    {
        if (target == _hover) return;
        _hover = target;
        for (var i = 0; i < _lifts.Length; i++) _lifts[i].To(i == target);
        _button.To(target == Places.Length);
        if (target != Places.Length) _press.To(false);
        Cursor = target >= 0 ? Cursors.Hand : Cursors.Default;
    }

    int At(Point point)
    {
        var x = (point.X - _origin.X) / Scale1;
        var y = (point.Y - _origin.Y) / Scale1;
        for (var i = Places.Length - 1; i >= 0; i--)
        {
            var place = Unrotate(new PointF(x, y), new PointF(Places[i].Corner.X + SnapSize.Width / 2, Places[i].Corner.Y + SnapSize.Height / 2), Places[i].Angle);
            if (new RectangleF(Places[i].Corner, SnapSize).Contains(place)) return i;
        }
        var sheet = Unrotate(new PointF(x, y), SheetCenter, SheetAngle);
        sheet.X -= SheetFrame.X;
        sheet.Y -= SheetFrame.Y;
        return ButtonFrame.Contains(sheet) ? Places.Length : -1;
    }

    static PointF Unrotate(PointF point, PointF center, float angle)
    {
        var radians = -angle * MathF.PI / 180;
        var x = point.X - center.X;
        var y = point.Y - center.Y;
        return new PointF(center.X + x * MathF.Cos(radians) - y * MathF.Sin(radians), center.Y + x * MathF.Sin(radians) + y * MathF.Cos(radians));
    }

    PointF ToScreen(PointF board)
    {
        return new PointF(_origin.X + board.X * Scale1, _origin.Y + board.Y * Scale1);
    }

    PointF SnapCenter(int slot)
    {
        return new PointF(Places[slot].Corner.X + SnapSize.Width / 2, Places[slot].Corner.Y + SnapSize.Height / 2 - HoverLift * _lifts[slot].Value);
    }

    void OnSheet(Graphics g)
    {
        var center = ToScreen(SheetCenter);
        g.TranslateTransform(center.X, center.Y);
        g.RotateTransform(SheetAngle);
        g.ScaleTransform(Scale1, Scale1);
        g.TranslateTransform(-SheetFrame.Width / 2, -SheetFrame.Height / 2);
    }

    Piece MakeSnap(int slot)
    {
        var mode = TrainingMode.All[_slots[slot]];
        return Piece.Make(SnapSize, Places[slot].Angle, Scale1, Theme.Clip, g => DrawSnap(g, mode));
    }

    Piece MakeSheet(TrainingMode mode)
    {
        return Piece.Make(SheetFrame.Size, SheetAngle, Scale1, Theme.Card, g =>
        {
            using var ink = new SolidBrush(Theme.Text);
            using var muted = new SolidBrush(Theme.Muted);
            using var small = Fonts.MonoPixels(13);
            using var format = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.None };
            var number = Array.IndexOf(TrainingMode.All, mode) + 1;
            g.DrawString(L.T("Дело № ", "Case No. ") + number, small, muted, new PointF(PhotoFrame.X, 24), format);
            if (Advised(mode) != null) DrawBadge(g, L.T("советуем сегодня", "today's pick"));

            using var title = FitTitle(g, mode.Title, PhotoFrame.Width, format);
            var height = g.MeasureString(mode.Title, title, PointF.Empty, format).Height;
            g.DrawString(mode.Title, title, ink, new PointF(PhotoFrame.X, 68 - height / 2), format);

            Piece.Photo(g, PhotoFrame, Art.Get("training-" + mode.Key));

            DrawFacts(g, mode);
            DrawReason(g, mode);

            using var hint = Fonts.SerifPixels(14);
            g.DrawString(mode.Available ? L.T("Настройки тренировки — в меню, которое откроется в игре.", "Training options are in the menu that opens in the game.") : L.T("Откроется сайт hyperline.gg в браузере.", "The hyperline.gg website will open in the browser."), hint, muted, new RectangleF(PhotoFrame.X, ButtonFrame.Bottom + 14, PhotoFrame.Width, 44), format);
        });
    }

    static Font FitTitle(Graphics g, string title, float width, StringFormat format)
    {
        const float largest = 36f;
        var font = Fonts.MonoPixels(largest);
        var wide = g.MeasureString(title, font, PointF.Empty, format).Width;
        if (wide <= width) return font;
        font.Dispose();
        return Fonts.MonoPixels(largest * width / wide * 0.99f);
    }

    static void DrawBadge(Graphics g, string text)
    {
        using var font = Fonts.MonoPixels(13);
        using var fill = new SolidBrush(Theme.Accent);
        using var ink = new SolidBrush(Theme.OnAccent);
        var width = g.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic).Width + 24;
        var frame = new RectangleF(PhotoFrame.Right - width, 18, width, 27);
        g.FillRectangle(fill, frame);
        using var center = Centered();
        g.DrawString(text, font, ink, frame, center);
    }

    void DrawFacts(Graphics g, TrainingMode mode)
    {
        using var dark = new SolidBrush(Theme.Side);
        using var faint = new SolidBrush(Theme.SideMuted);
        using var light = new SolidBrush(Theme.DarkText);
        using var center = Centered();
        g.FillRectangle(dark, FactsFrame);
        if (!_info.Stats.TryGetValue(mode.Key, out var stat))
        {
            using var big = Fonts.MonoPixels(17);
            using var amber = new SolidBrush(Theme.DarkMid);
            g.DrawString(mode.Available ? L.T("ещё не играл", "not played yet") : L.T("приложение Hyperline", "the Hyperline app"), big, amber, FactsFrame, center);
            return;
        }

        using var number = Fonts.MonoPixels(25);
        using var small = Fonts.SerifPixels(12.5f);
        using var good = new SolidBrush(Theme.DarkGood);
        using var line = new Pen(Color.FromArgb(95, 86, 68), 1f);
        var facts = new[] { (stat.Best, L.T("рекорд", "record"), good), (stat.Recent, stat.RecentCount == 1 ? L.T("последняя", "latest") : L.T($"последние {stat.RecentCount}", $"last {stat.RecentCount}"), light), ($"{stat.Last:dd.MM}", stat.Player.Length > 0 ? stat.Player : L.T("последний раз", "last time"), light) };
        var cell = FactsFrame.Width / facts.Length;
        using var clip = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        for (var i = 0; i < facts.Length; i++)
        {
            var left = FactsFrame.X + cell * i;
            if (i > 0) g.DrawLine(line, left, FactsFrame.Y + 1, left, FactsFrame.Bottom - 1);
            g.DrawString(facts[i].Item1, number, facts[i].Item3, new PointF(left + 13, FactsFrame.Y + 9), StringFormat.GenericTypographic);
            g.DrawString(facts[i].Item2, small, faint, new RectangleF(left + 14, FactsFrame.Y + 43, cell - 16, 20), clip);
        }
    }

    void DrawReason(Graphics g, TrainingMode mode)
    {
        var advice = Advised(mode);
        using var clip = new SolidBrush(Theme.Clip);
        using var stripe = new SolidBrush(advice == null ? Theme.Muted : Theme.Accent);
        using var ink = new SolidBrush(Theme.Text);
        using var text = Fonts.SerifPixels(15);
        using var format = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisWord };
        g.FillRectangle(clip, ReasonFrame);
        g.FillRectangle(stripe, ReasonFrame.X, ReasonFrame.Y, 7, ReasonFrame.Height);
        var left = ReasonFrame.X + 19;
        var width = ReasonFrame.Right - left - 8;
        if (advice == null)
        {
            using var middle = new StringFormat(format) { LineAlignment = StringAlignment.Center };
            g.DrawString(mode.Description, text, ink, new RectangleF(left, ReasonFrame.Y, width, ReasonFrame.Height), middle);
            return;
        }

        using var strong = Fonts.SerifPixels(15, true);
        using var soft = new SolidBrush(Theme.BadSoft);
        using var bad = new SolidBrush(Theme.BadInk);
        g.DrawString(advice.Title, strong, ink, new PointF(left, ReasonFrame.Y + 11), format);
        var y = ReasonFrame.Y + 39;
        float Wide(string value, Font font) => g.MeasureString(value, font, PointF.Empty, StringFormat.GenericTypographic).Width;
        g.DrawString(advice.Before, text, ink, new PointF(left, y), format);
        left += Wide(advice.Before, text) + 6;
        var count = Wide(advice.Count, strong);
        g.FillRectangle(soft, left, y - 2, count + 14, 23);
        g.DrawString(advice.Count, strong, bad, new PointF(left + 7, y), format);
        g.DrawString(advice.After, text, ink, new PointF(left + count + 20, y), format);
    }

    void DrawSnap(Graphics g, TrainingMode mode)
    {
        const float edge = 7f;
        const float photo = 116f;
        Piece.Photo(g, new RectangleF(edge, edge, SnapSize.Width - edge * 2, photo), Art.Get("training-" + mode.Key));
        using var caption = Fonts.MonoPixels(14);
        using var small = Fonts.SerifPixels(12.5f);
        using var ink = new SolidBrush(Theme.Text);
        using var center = Centered();
        g.DrawString(mode.Short, caption, ink, new RectangleF(0, edge + photo + 3, SnapSize.Width, 22), center);

        var (text, tone) = !mode.Available ? ("Hyperline", Tone.Plain) : _info.Stats.TryGetValue(mode.Key, out var stat) ? (L.T("рекорд ", "record ") + stat.Best, Tone.Good) : (L.T("ещё не играл", "not played yet"), Tone.Mid);
        var width = g.MeasureString(text, small, PointF.Empty, StringFormat.GenericTypographic).Width + 16;
        var plate = new RectangleF((SnapSize.Width - width) / 2, edge + photo + 27, width, 20);
        using var back = new SolidBrush(Plates.Back(tone));
        using var fore = new SolidBrush(Plates.Ink(tone));
        g.FillRectangle(back, plate);
        g.DrawString(text, small, fore, plate, center);
    }

    static StringFormat Centered()
    {
        return new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
    }

    Piece MakeNote()
    {
        const float padding = 18f;
        var width = NoteSize.Width - padding * 2;
        _noteCenter = new PointF(NotePlace.X + NoteSize.Width / 2, NotePlace.Y + NoteSize.Height / 2);
        return Piece.Make(NoteSize, NoteAngle, Scale1, Theme.Side, g =>
        {
            using var caps = Fonts.MonoPixels(11.5f);
            using var font = Fonts.SerifPixels(14.5f);
            using var faint = new SolidBrush(Theme.SideMuted);
            using var light = new SolidBrush(Theme.DarkText);
            using var format = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisWord };
            void Head(string text) => g.DrawString(text, caps, faint, new PointF(padding, 15), format);
            var body = new RectangleF(padding, 40, width, NoteSize.Height - 50);
            if (_status.Length > 0)
            {
                using var bad = new SolidBrush(Theme.DarkBad);
                using var stripe = new SolidBrush(Failed ? Theme.Accent : Theme.DarkMid);
                g.FillRectangle(stripe, 0, 0, 7, NoteSize.Height);
                Head(Failed ? L.T("НЕ ПОЛУЧИЛОСЬ", "SOMETHING WENT WRONG") : L.T("ЧТО ПРОИСХОДИТ", "WHAT IS HAPPENING"));
                g.DrawString(_status, font, Failed ? bad : light, body, format);
                return;
            }

            if (_info.Form.Count == 0)
            {
                Head(L.T("ПОСЛЕДНИЕ МАТЧИ", "LATEST MATCHES"));
                g.DrawString(L.T("Здесь появятся твои последние матчи и тот, кто чаще всего тебя убивает. Загрузи их в разделе «Статистика».", "Your latest matches and the hero who kills you most will be here. Load them in Statistics."), font, light, body, format);
                return;
            }

            Head(L.T($"ПОСЛЕДНИЕ {_info.Form.Count} МАТЧЕЙ", $"LAST {_info.Form.Count} MATCHES"));
            using var letter = Fonts.MonoPixels(15);
            using var on = new SolidBrush(Theme.OnAccent);
            using var center = Centered();
            for (var i = 0; i < _info.Form.Count; i++)
            {
                using var fill = new SolidBrush(_info.Form[i] ? Theme.Good : Theme.Error);
                var cell = new RectangleF(padding + i * 34, 39, 28, 32);
                g.FillRectangle(fill, cell);
                g.DrawString(_info.Form[i] ? L.T("В", "W") : L.T("П", "L"), letter, on, cell, center);
            }

            using var dashes = new Pen(Theme.Muted, 1f) { DashPattern = [4f, 3f] };
            g.DrawLine(dashes, padding, 86, NoteSize.Width - padding, 86);
            using var number = Fonts.MonoPixels(23);
            using var strong = Fonts.SerifPixels(14.5f, true);
            var wins = _info.Form.Count(w => w);
            var score = $"{wins}:{_info.Form.Count - wins}";
            float Wide(string value, Font used) => g.MeasureString(value, used, PointF.Empty, new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.MeasureTrailingSpaces }).Width;
            g.DrawString(score, number, light, new PointF(padding, 97), format);
            g.DrawString(L.T("победы и поражения", "wins and losses"), font, faint, new PointF(padding + Wide(score, number) + 10, 103), format);
            if (_info.Killer.Length == 0) return;
            var lead = L.T("чаще убивает ", "killed most by ");
            g.DrawString(lead, font, faint, new PointF(padding, 131), format);
            g.DrawString(_info.Killer, strong, light, new PointF(padding + Wide(lead, font), 131), format);
            Piece.Photo(g, new RectangleF(NoteSize.Width - padding - 58, 97, 58, 58), _info.KillerImage, Theme.Back);
        });
    }

    void DrawButton(Graphics g)
    {
        var mode = Mode;
        var state = g.Save();
        OnSheet(g);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
        var ready = _canRun || !mode.Available;
        var fill = mode.Available ? Theme.Accent : Theme.Link;
        var hover = mode.Available ? Theme.AccentHover : Theme.LinkHover;
        if (ready)
        {
            using var brush = new SolidBrush(Motion.Mix(_button.Mix(fill, hover), Theme.AccentPress, mode.Available ? _press.Value : 0f));
            g.FillRectangle(brush, ButtonFrame);
        }
        else
        {
            using var dashed = new Pen(Theme.Border, 1f) { DashPattern = [4f, 3f] };
            g.DrawRectangle(dashed, ButtonFrame.X, ButtonFrame.Y, ButtonFrame.Width, ButtonFrame.Height);
        }

        using var font = Fonts.MonoPixels(22);
        using var ink = new SolidBrush(ready ? Theme.OnAccent : Theme.Muted);
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(mode.Available ? L.T("Запустить", "Start") : L.T("Открыть сайт", "Open website"), font, ink, ButtonFrame, format);
        if (Focused && ShowFocusCues)
        {
            using var pen = new Pen(Theme.Text, 1.5f);
            g.DrawRectangle(pen, ButtonFrame.X - 4, ButtonFrame.Y - 4, ButtonFrame.Width + 8, ButtonFrame.Height + 8);
        }
        g.Restore(state);
    }

    void DrawThreads(Graphics g)
    {
        PointF Pin(int slot)
        {
            var center = SnapCenter(slot);
            var radians = Places[slot].Angle * MathF.PI / 180;
            var up = SnapSize.Height / 2 - 8;
            return ToScreen(new PointF(center.X + up * MathF.Sin(radians), center.Y - up * MathF.Cos(radians)));
        }

        var start = ToScreen(SheetPin);
        var pins = new[] { Pin(0), Pin(1), Pin(2), Pin(3) };
        using var shade = new Pen(Color.FromArgb(60, 0, 0, 0), 2f * Scale1);
        using var thread = new Pen(Theme.Thread, 1.8f * Scale1);
        var drop = 3f * Scale1;
        PointF Down(PointF p) => new(p.X + drop * 0.4f, p.Y + drop);
        void Line(PointF a, PointF b)
        {
            g.DrawLine(shade, Down(a), Down(b));
            g.DrawLine(thread, a, b);
        }
        Line(start, pins[0]);
        Line(pins[0], pins[1]);
        Line(start, pins[2]);
        Line(pins[2], pins[3]);
        foreach (var pin in pins.Prepend(start)) DrawPin(g, pin);
    }

    void DrawPin(Graphics g, PointF at)
    {
        void Dot(Color color, float x, float y, float radius)
        {
            using var brush = new SolidBrush(color);
            g.FillEllipse(brush, at.X + (x - radius) * Scale1, at.Y + (y - radius) * Scale1, radius * 2 * Scale1, radius * 2 * Scale1);
        }
        Dot(Color.FromArgb(80, 0, 0, 0), 1.5f, 3f, 7f);
        Dot(Color.FromArgb(194, 53, 36), 0, 0, 7f);
        Dot(Color.FromArgb(240, 168, 156), -2, -2, 2f);
    }

    PointF[] PhotoCorners()
    {
        using var matrix = new Matrix();
        var center = ToScreen(SheetCenter);
        matrix.Translate(center.X, center.Y);
        matrix.Rotate(SheetAngle);
        matrix.Scale(Scale1, Scale1);
        matrix.Translate(-SheetFrame.Width / 2, -SheetFrame.Height / 2);
        var corners = new[] { new PointF(PhotoFrame.Left, PhotoFrame.Top), new PointF(PhotoFrame.Right, PhotoFrame.Top), new PointF(PhotoFrame.Right, PhotoFrame.Bottom), new PointF(PhotoFrame.Left, PhotoFrame.Bottom) };
        matrix.TransformPoints(corners);
        return corners;
    }

    Rectangle PhotoBounds()
    {
        var corners = PhotoCorners();
        return Rectangle.Ceiling(RectangleF.FromLTRB(corners.Min(c => c.X), corners.Min(c => c.Y), corners.Max(c => c.X), corners.Max(c => c.Y)));
    }

    void DriftFog()
    {
        if (!Visible || FindForm() is not { WindowState: not FormWindowState.Minimized }) return;
        if (Environment.TickCount64 >= _busyCheckAt)
        {
            _busyCheckAt = Environment.TickCount64 + BusyCheckMs;
            _wasBusy = Busy();
        }
        if (_wasBusy) return;
        _fogShift += FogSpeed * Scale1 * FogInterval / 1000f;
        Invalidate(PhotoBounds());
    }

    void DrawFog(Graphics g)
    {
        if (!Motion.Allowed || _settle.Enabled) return;
        var bounds = PhotoBounds();
        if (!g.IsVisible(bounds)) return;
        _fog ??= MakeFog(bounds.Width, bounds.Height);
        using var path = new GraphicsPath();
        path.AddPolygon(PhotoCorners());
        var state = g.Save();
        g.SetClip(path, CombineMode.Intersect);
        var shift = (int)_fogShift % _fog.Width;
        Backdrop.Blit(g, _fog, bounds.X - shift, bounds.Y);
        Backdrop.Blit(g, _fog, bounds.X - shift + _fog.Width, bounds.Y);
        g.Restore(state);
    }

    static Bitmap MakeFog(int width, int height)
    {
        const int puffs = 15;
        const float density = 120f;
        var wide = width * 2;
        var random = new Random(11);
        float Next(float from, float to) => from + (to - from) * (float)random.NextDouble();
        var clouds = Enumerable.Range(0, puffs).Select(_ => (X: Next(0, wide), Y: height * Next(0.5f, 1.05f), W: width * Next(0.08f, 0.2f), H: height * Next(0.06f, 0.14f), Power: Next(0.2f, 0.6f))).ToArray();
        var pixels = new int[wide * height];
        var across = new float[wide * puffs];
        for (var x = 0; x < wide; x++)
        {
            for (var i = 0; i < puffs; i++)
            {
                var dx = Math.Abs(x - clouds[i].X);
                dx = Math.Min(dx, wide - dx) / clouds[i].W;
                across[x * puffs + i] = MathF.Exp(-dx * dx / 2);
            }
        }
        var down = new float[puffs];
        for (var y = 0; y < height; y++)
        {
            for (var i = 0; i < puffs; i++)
            {
                var dy = (y - clouds[i].Y) / clouds[i].H;
                down[i] = clouds[i].Power * MathF.Exp(-dy * dy / 2);
            }
            for (var x = 0; x < wide; x++)
            {
                var sum = 0f;
                for (var i = 0; i < puffs; i++) sum += across[x * puffs + i] * down[i];
                var alpha = density * (1 - MathF.Exp(-sum));
                var share = alpha / 255f;
                pixels[y * wide + x] = (int)alpha << 24 | (int)(214 * share) << 16 | (int)(203 * share) << 8 | (int)(172 * share);
            }
        }
        var fog = new Bitmap(wide, height, PixelFormat.Format32bppPArgb);
        var data = fog.LockBits(new Rectangle(0, 0, wide, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        fog.UnlockBits(data);
        return fog;
    }

    void DropPieces()
    {
        _sheet?.Dispose();
        _oldSheet?.Dispose();
        _note?.Dispose();
        _fog?.Dispose();
        _sheet = _oldSheet = _note = null;
        _fog = null;
        for (var i = 0; i < Places.Length; i++)
        {
            _snaps[i]?.Dispose();
            _oldSnaps[i]?.Dispose();
            _snaps[i] = _oldSnaps[i] = null;
        }
    }
}
