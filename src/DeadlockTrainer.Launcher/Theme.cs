namespace DeadlockTrainer.Launcher;

public static class Theme
{
    static readonly float Scale = ReadScale();

    public static int S(int value)
    {
        return (int)MathF.Round(value * Scale);
    }

    public static float Factor => Scale;

    static float ReadScale()
    {
        using var graphics = Graphics.FromHwnd(IntPtr.Zero);
        return graphics.DpiX / 96f;
    }

    public static int ControlHeight => S(28);
    public static int BarHeight => S(32);

    public static readonly Color Back = Color.FromArgb(111, 84, 55);
    public static readonly Color Side = Color.FromArgb(44, 34, 24);
    public static readonly Color Light = Color.FromArgb(243, 230, 198);
    public static readonly Color LightMuted = Color.FromArgb(226, 207, 164);
    public static readonly Color SideMuted = Color.FromArgb(185, 166, 127);
    public static readonly Color SideFaint = Color.FromArgb(154, 138, 104);

    public static readonly Color Card = Color.FromArgb(239, 228, 200);
    public static readonly Color CardHover = Color.FromArgb(222, 205, 160);
    public static readonly Color CardPress = Color.FromArgb(206, 187, 138);
    public static readonly Color Clip = Color.FromArgb(248, 241, 222);
    public static readonly Color Frame = Color.FromArgb(44, 34, 24);
    public static readonly Color Track = Color.FromArgb(211, 195, 156);
    public static readonly Color Border = Color.FromArgb(156, 138, 100);

    public static readonly Color Text = Color.FromArgb(43, 35, 24);
    public static readonly Color Muted = Color.FromArgb(107, 90, 62);
    public static readonly Color Note = Color.FromArgb(122, 83, 14);
    public static readonly Color Good = Color.FromArgb(55, 111, 67);
    public static readonly Color Mid = Color.FromArgb(143, 91, 0);
    public static readonly Color Error = Color.FromArgb(165, 48, 31);

    public static readonly Color GoodSoft = Color.FromArgb(201, 221, 184);
    public static readonly Color GoodInk = Color.FromArgb(35, 80, 44);
    public static readonly Color MidSoft = Color.FromArgb(235, 213, 155);
    public static readonly Color MidInk = Color.FromArgb(106, 66, 0);
    public static readonly Color BadSoft = Color.FromArgb(239, 196, 176);
    public static readonly Color BadInk = Color.FromArgb(134, 32, 15);
    public static readonly Color Plate = Color.FromArgb(227, 213, 174);
    public static readonly Color WinRow = Color.FromArgb(214, 226, 194);
    public static readonly Color LossRow = Color.FromArgb(241, 211, 192);
    public static readonly Color DarkText = Color.FromArgb(236, 220, 182);
    public static readonly Color DarkGood = Color.FromArgb(127, 209, 138);
    public static readonly Color DarkMid = Color.FromArgb(217, 180, 74);
    public static readonly Color DarkBad = Color.FromArgb(240, 160, 143);

    public static readonly Color Accent = Color.FromArgb(165, 48, 31);
    public static readonly Color AccentHover = Color.FromArgb(138, 38, 24);
    public static readonly Color AccentPress = Color.FromArgb(111, 29, 18);
    public static readonly Color OnAccent = Color.FromArgb(251, 240, 216);
    public static readonly Color Link = Color.FromArgb(47, 84, 107);
    public static readonly Color LinkHover = Color.FromArgb(36, 66, 85);
    public static readonly Color Danger = Color.FromArgb(112, 28, 18);
    public static readonly Color DangerHover = Color.FromArgb(82, 18, 11);
    public static readonly Color Thread = Color.FromArgb(179, 40, 26);

    public static readonly Color LaneYellow = Color.FromArgb(217, 180, 74);
    public static readonly Color LaneBlue = Color.FromArgb(79, 143, 208);
    public static readonly Color LaneGreen = Color.FromArgb(60, 156, 100);
}
