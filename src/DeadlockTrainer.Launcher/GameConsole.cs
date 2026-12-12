using System.Diagnostics;
using System.Runtime.InteropServices;

namespace DeadlockTrainer.Launcher;

public static class GameConsole
{
    const int ShowRestore = 9;
    const uint InputKeyboard = 1;
    const uint KeyUp = 0x0002;
    const ushort VkMenu = 0x12;
    const ushort VkControl = 0x11;
    const ushort VkReturn = 0x0D;
    const ushort VkV = 0x56;
    const int KeyHoldMs = 45;

    public static async Task<bool> FocusAsync(Process game, CancellationToken cancel)
    {
        var window = game.MainWindowHandle;
        if (window == IntPtr.Zero) return false;

        if (IsIconic(window)) ShowWindow(window, ShowRestore);
        for (var attempt = 0; attempt < 10; attempt++)
        {
            SetForegroundWindow(window);
            await Task.Delay(300, cancel);
            if (GetForegroundWindow() == window) return true;

            Press(VkMenu, down: true);
            Press(VkMenu, down: false);
        }

        return GetForegroundWindow() == window;
    }

    public static async Task<bool> RunCommandAsync(Process game, string command, Keys consoleKey, CancellationToken cancel)
    {
        if (!await FocusAsync(game, cancel)) return false;
        await Task.Delay(1500, cancel);
        if (GetForegroundWindow() != game.MainWindowHandle) return false;

        string? previous = null;
        try
        {
            if (Clipboard.ContainsText()) previous = Clipboard.GetText();
            Clipboard.SetText(command);
        }
        catch (ExternalException)
        {
            return false;
        }

        var key = (ushort)consoleKey;
        await TapAsync(key, cancel);
        await Task.Delay(700, cancel);

        Press(VkControl, down: true);
        await Task.Delay(KeyHoldMs, cancel);
        await TapAsync(VkV, cancel);
        Press(VkControl, down: false);
        await Task.Delay(300, cancel);

        await TapAsync(VkReturn, cancel);
        await Task.Delay(500, cancel);
        await TapAsync(key, cancel);

        await Task.Delay(500, cancel);
        try
        {
            if (previous != null) Clipboard.SetText(previous);
            else Clipboard.Clear();
        }
        catch (ExternalException)
        {
        }

        return true;
    }

    static async Task TapAsync(ushort key, CancellationToken cancel)
    {
        Press(key, down: true);
        await Task.Delay(KeyHoldMs, cancel);
        Press(key, down: false);
        await Task.Delay(KeyHoldMs, cancel);
    }

    static void Press(ushort key, bool down)
    {
        var input = new Input
        {
            Type = InputKeyboard,
            Data = new InputUnion
            {
                Keyboard = new KeyboardInput
                {
                    VirtualKey = key,
                    ScanCode = (ushort)MapVirtualKey(key, 0),
                    Flags = down ? 0 : KeyUp,
                },
            },
        };
        SendInput(1, new[] { input }, Marshal.SizeOf<Input>());
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Input
    {
        public uint Type;
        public InputUnion Data;
    }

    [StructLayout(LayoutKind.Explicit)]
    struct InputUnion
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MouseInput
    {
        public int X;
        public int Y;
        public uint Data;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct KeyboardInput
    {
        public ushort VirtualKey;
        public ushort ScanCode;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    static extern bool ShowWindow(IntPtr window, int command);

    [DllImport("user32.dll")]
    static extern bool IsIconic(IntPtr window);

    [DllImport("user32.dll")]
    static extern uint MapVirtualKey(uint code, uint mapType);

    [DllImport("user32.dll", SetLastError = true)]
    static extern uint SendInput(uint count, Input[] inputs, int size);
}
