using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DeadlockTrainer.Launcher;

interface IMotion
{
    bool Step(float milliseconds);
}

static class Motion
{
    const uint ClientAnimation = 0x1042;
    const int Interval = 15;
    const float LongestStep = 50f;

    static readonly List<IMotion> Active = new();
    static readonly System.Windows.Forms.Timer Timer = new() { Interval = Interval };
    static readonly Stopwatch Watch = new();

    static Motion()
    {
        Timer.Tick += (_, _) => Tick();
    }

    public static bool Allowed { get; } = ReadAllowed();

    static bool ReadAllowed()
    {
        var on = 1;
        return !SystemParametersInfo(ClientAnimation, 0, ref on, 0) || on != 0;
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    static extern bool SystemParametersInfo(uint action, uint parameter, ref int value, uint flags);

    public static void Start(IMotion motion)
    {
        if (!Active.Contains(motion)) Active.Add(motion);
        if (Timer.Enabled) return;
        Watch.Restart();
        Timer.Start();
    }

    public static Color Mix(Color from, Color to, float share)
    {
        share = Math.Clamp(share, 0f, 1f);
        int Channel(int a, int b) => (int)MathF.Round(a + (b - a) * share);
        return Color.FromArgb(Channel(from.A, to.A), Channel(from.R, to.R), Channel(from.G, to.G), Channel(from.B, to.B));
    }

    public static float Smooth(float value)
    {
        return value * value * (3f - 2f * value);
    }

    static void Tick()
    {
        var passed = Math.Min(LongestStep, (float)Watch.Elapsed.TotalMilliseconds);
        Watch.Restart();
        for (var i = Active.Count - 1; i >= 0; i--)
            if (!Active[i].Step(passed)) Active.RemoveAt(i);
        if (Active.Count == 0) Timer.Stop();
    }
}

sealed class Fade : IMotion
{
    readonly Control _owner;
    readonly float _duration;
    float _value;
    float _target;

    public Fade(Control owner, float duration = 150f)
    {
        _owner = owner;
        _duration = duration;
    }

    public bool On => _target > 0f;

    public float Value => Motion.Smooth(_value);

    public static Fade Hover(Control owner)
    {
        var fade = new Fade(owner);
        owner.MouseEnter += (_, _) => fade.To(true);
        owner.MouseLeave += (_, _) => fade.To(false);
        owner.VisibleChanged += (_, _) =>
        {
            if (!owner.Visible) fade.Set(false);
        };
        return fade;
    }

    public void To(bool on)
    {
        _target = on ? 1f : 0f;
        if (_value == _target) return;
        if (Motion.Allowed) Motion.Start(this);
        else Set(on);
    }

    public void Set(bool on)
    {
        _target = _value = on ? 1f : 0f;
        _owner.Invalidate();
    }

    public Color Mix(Color from, Color to)
    {
        return Motion.Mix(from, to, Value);
    }

    public bool Step(float milliseconds)
    {
        if (_owner.IsDisposed) return false;
        var step = milliseconds / _duration;
        _value = _value < _target ? Math.Min(_target, _value + step) : Math.Max(_target, _value - step);
        _owner.Invalidate();
        return _value != _target;
    }
}

sealed class RowFade : IMotion
{
    const float Duration = 150f;

    readonly Control _owner;
    readonly Func<int, Rectangle> _bounds;
    readonly Dictionary<int, float> _values = new();
    int _current = -1;

    public RowFade(Control owner, Func<int, Rectangle> bounds)
    {
        _owner = owner;
        _bounds = bounds;
        owner.MouseLeave += (_, _) => Hover(-1);
    }

    public int Current => _current;

    public float this[int index] => _values.TryGetValue(index, out var value) ? Motion.Smooth(value) : 0f;

    public void Hover(int index)
    {
        if (index == _current) return;
        _current = index;
        if (index >= 0) _values.TryAdd(index, 0f);
        Motion.Start(this);
    }

    public void Clear()
    {
        _current = -1;
        _values.Clear();
    }

    public bool Step(float milliseconds)
    {
        if (_owner.IsDisposed) return false;
        var step = milliseconds / Duration;
        var moving = false;
        foreach (var index in _values.Keys.ToList())
        {
            var target = index == _current ? 1f : 0f;
            var value = _values[index];
            if (value == target)
            {
                if (target == 0f) _values.Remove(index);
                continue;
            }
            value = value < target ? Math.Min(target, value + step) : Math.Max(target, value - step);
            _values[index] = value;
            _owner.Invalidate(_bounds(index));
            moving |= value != target;
        }
        return moving;
    }
}
