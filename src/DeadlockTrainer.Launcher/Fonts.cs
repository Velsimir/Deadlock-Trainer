using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;

namespace DeadlockTrainer.Launcher;

static class Fonts
{
    static readonly List<PrivateFontCollection> Collections = new();
    static readonly FontFamily MonoFamily;
    static readonly FontFamily SerifFamily;
    static readonly FontFamily BoldFamily;

    static Fonts()
    {
        MonoFamily = Family("PTMono-Regular", FontFamily.GenericMonospace);
        SerifFamily = Family("PTSerif-Regular", FontFamily.GenericSerif);
        BoldFamily = Family("PTSerif-Bold", FontFamily.GenericSerif);
        Large = Serif(12f);
        Name = Mono(15f);
    }

    public static Font Large { get; }

    public static Font Name { get; }

    public static Font Mono(float size)
    {
        return new Font(MonoFamily, size);
    }

    public static Font Serif(float size, bool bold = false)
    {
        return new Font(bold ? BoldFamily : SerifFamily, size, bold ? FontStyle.Bold : FontStyle.Regular);
    }

    public static Font MonoPixels(float size)
    {
        return new Font(MonoFamily, size, FontStyle.Regular, GraphicsUnit.Pixel);
    }

    public static Font SerifPixels(float size, bool bold = false)
    {
        return new Font(bold ? BoldFamily : SerifFamily, size, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
    }

    static FontFamily Family(string name, FontFamily fallback)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream($"DeadlockTrainer.Launcher.Fonts.{name}.ttf");
        if (stream == null) return fallback;
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        var memory = Marshal.AllocCoTaskMem(bytes.Length);
        Marshal.Copy(bytes, 0, memory, bytes.Length);
        var collection = new PrivateFontCollection();
        collection.AddMemoryFont(memory, bytes.Length);
        Collections.Add(collection);
        AddFontMemResourceEx(memory, (uint)bytes.Length, IntPtr.Zero, out _);
        return collection.Families.FirstOrDefault() ?? fallback;
    }

    [DllImport("gdi32.dll")]
    static extern IntPtr AddFontMemResourceEx(IntPtr font, uint size, IntPtr reserved, out uint count);
}
