namespace DeadlockTrainer.Launcher;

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

    public static int Radius => S(7);
    public static int ControlHeight => S(28);
    public static int BarHeight => S(32);

    public static readonly Color Back = Color.FromArgb(16, 20, 24);
    public static readonly Color Card = Color.FromArgb(31, 39, 47);
    public static readonly Color CardHover = Color.FromArgb(46, 58, 69);
    public static readonly Color CardDisabled = Color.FromArgb(22, 27, 32);
    public static readonly Color Border = Color.FromArgb(58, 70, 82);
    public static readonly Color Accent = Color.FromArgb(47, 125, 79);
    public static readonly Color AccentHover = Color.FromArgb(60, 156, 100);
    public static readonly Color Link = Color.FromArgb(52, 98, 140);
    public static readonly Color LinkHover = Color.FromArgb(68, 124, 176);
    public static readonly Color Danger = Color.FromArgb(150, 62, 54);
    public static readonly Color DangerHover = Color.FromArgb(188, 78, 68);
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
