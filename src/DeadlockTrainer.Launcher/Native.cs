using System.Runtime.InteropServices;

namespace DeadlockTrainer.Launcher;

static class Native
{
    const uint ClientWithContent = 3;

    public const int WmNcCalcSize = 0x0083;
    public const int WmNcHitTest = 0x0084;
    public const int HitTransparent = -1;
    public const int HitClient = 1;
    public const int HitCaption = 2;
    public const int HitTop = 12;

    const int SizeFrame = 33;
    const int PaddedBorder = 92;
    const int DwmCorners = 33;
    const int DwmBorderColor = 34;
    const int CornersRoundSmall = 3;
    const uint FrameChanged = 0x0020 | 0x0001 | 0x0002 | 0x0004 | 0x0010;

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    [DllImport("user32.dll")]
    static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    static extern bool IsZoomed(IntPtr window);

    [DllImport("user32.dll")]
    static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    static extern bool AllowSetForegroundWindow(int process);

    public static void AllowForeground()
    {
        AllowSetForegroundWindow(-1);
    }

    public static int Frame => GetSystemMetrics(SizeFrame) + GetSystemMetrics(PaddedBorder);

    public static bool Zoomed(IntPtr window)
    {
        return IsZoomed(window);
    }

    public static bool KeyDown(Keys key)
    {
        return (GetAsyncKeyState((int)key) & 0x8000) != 0;
    }

    public static int ForegroundProcess()
    {
        var window = GetForegroundWindow();
        if (window == IntPtr.Zero) return 0;
        GetWindowThreadProcessId(window, out var id);
        return id;
    }

    public static void PlainFrame(IntPtr window)
    {
        Set(window, DwmBorderColor, ColorTranslator.ToWin32(Theme.Side));
        SetWindowPos(window, IntPtr.Zero, 0, 0, 0, 0, FrameChanged);
    }

    public static void RoundPopup(IntPtr window)
    {
        Set(window, DwmCorners, CornersRoundSmall);
        Set(window, DwmBorderColor, ColorTranslator.ToWin32(Theme.Border));
    }

    public static bool PassToWindow(ref Message message, Control control, int height)
    {
        if (message.Msg != WmNcHitTest) return false;
        var y = control.PointToClient(ScreenPoint(message.LParam)).Y;
        if (y >= height) return false;
        message.Result = HitTransparent;
        return true;
    }

    public static Point ScreenPoint(IntPtr lParam)
    {
        var value = unchecked((int)lParam.ToInt64());
        return new Point((short)(value & 0xFFFF), (short)(value >> 16 & 0xFFFF));
    }

    static void Set(IntPtr window, int attribute, int value)
    {
        DwmSetWindowAttribute(window, attribute, ref value, sizeof(int));
    }

    public static Bitmap Picture(Control form)
    {
        var bitmap = new Bitmap(form.ClientSize.Width, form.ClientSize.Height);
        using var g = Graphics.FromImage(bitmap);
        var dc = g.GetHdc();
        for (var i = 0; i < 2; i++) PrintWindow(form.Handle, dc, ClientWithContent);
        g.ReleaseHdc(dc);
        return bitmap;
    }

    [DllImport("user32.dll")]
    static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
}
