namespace DeadlockTrainer.Launcher;

sealed class HoverTips
{
    const int DelayMs = 350;
    const int ShownMs = 30000;

    readonly Control _owner;
    readonly ToolTip _tips = Ui.Tips();
    readonly System.Windows.Forms.Timer _wait = new() { Interval = DelayMs };
    readonly List<(Rectangle Area, string Text)> _spots = new();
    int _current = -1;
    Point _at;

    public HoverTips(Control owner)
    {
        _owner = owner;
        _wait.Tick += (_, _) => Show();
        owner.MouseMove += (_, e) => Move(e.Location);
        owner.MouseLeave += (_, _) => Leave();
        owner.MouseWheel += (_, _) => Leave();
        owner.MouseDown += (_, _) => Leave();
        owner.Disposed += (_, _) =>
        {
            _wait.Dispose();
            _tips.Dispose();
        };
    }

    public void Clear()
    {
        _spots.Clear();
        Leave();
    }

    public void Add(Rectangle area, string text)
    {
        if (text.Length > 0) _spots.Add((area, text));
    }

    void Move(Point at)
    {
        _at = at;
        var spot = _spots.FindIndex(s => s.Area.Contains(at));
        if (spot == _current) return;
        Leave();
        _current = spot;
        if (spot >= 0) _wait.Start();
    }

    void Leave()
    {
        _wait.Stop();
        if (_current < 0) return;
        _current = -1;
        _tips.Hide(_owner);
    }

    void Show()
    {
        _wait.Stop();
        if (_current >= 0 && _current < _spots.Count) _tips.Show(_spots[_current].Text, _owner, _at.X + Theme.S(12), _at.Y + Theme.S(20), ShownMs);
    }
}
