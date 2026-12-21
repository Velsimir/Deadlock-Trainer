using System.Drawing.Drawing2D;

namespace DeadlockTrainer.Launcher;

public static class ItemImages
{
    const string Folder = "items";

    static readonly Dictionary<string, Image?> Loaded = new();

    public static string PathOf(string dataDir, string className)
    {
        return Path.Combine(dataDir, Folder, className + ".png");
    }

    public static Image? Get(string dataDir, DefenseItem item)
    {
        var path = PathOf(dataDir, item.Class);
        if (Loaded.TryGetValue(path, out var known) && known != null) return known;
        Image? image = null;
        try
        {
            if (File.Exists(path)) image = Image.FromStream(new MemoryStream(File.ReadAllBytes(path)));
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        {
        }
        Loaded[path] = image;
        return image;
    }

    public static async Task DownloadAsync(DeadlockApi api, string dataDir, IEnumerable<DefenseItem> items, CancellationToken cancel)
    {
        foreach (var item in items.Where(i => i.Image.Length > 0 && i.Class.Length > 0).DistinctBy(i => i.Class))
        {
            var path = PathOf(dataDir, item.Class);
            if (File.Exists(path)) continue;
            try
            {
                var bytes = await api.BytesAsync(item.Image, cancel);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllBytesAsync(path, bytes, cancel);
            }
            catch (Exception e) when (e is HttpRequestException or IOException || e is TaskCanceledException && !cancel.IsCancellationRequested)
            {
            }
        }
    }
}

public static class ItemPainter
{
    static int Icon => Theme.S(52);
    static int Gap => Theme.S(12);

    public static int Measure(DefenseItem item, int width)
    {
        var textWidth = width - Icon - Gap;
        var height = Theme.S(22) + Line(item.Stats, Ui.Text, textWidth) + Line(item.Description, Ui.Small, textWidth);
        return Math.Max(Icon, height);
    }

    public static void Draw(Graphics g, Rectangle bounds, DefenseItem item, Image? image, bool compact)
    {
        var icon = compact ? Math.Min(Icon, bounds.Height) : Icon;
        var frame = new Rectangle(bounds.X, bounds.Y, icon, icon);
        Ui.Card(g, frame, Theme.Track);
        if (image != null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            var inset = Theme.S(4);
            g.DrawImage(image, new Rectangle(frame.X + inset, frame.Y + inset, frame.Width - inset * 2, frame.Height - inset * 2));
        }
        else
        {
            TextRenderer.DrawText(g, item.Name.Length > 0 ? item.Name[..1] : "?", Ui.Heading, frame, Theme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        var x = bounds.X + icon + Gap;
        var width = bounds.Right - x;
        var y = bounds.Y;
        var cost = item.Cost > 0 ? $"{item.Cost} душ" : "";
        if (compact)
        {
            TextRenderer.DrawText(g, item.Name, Ui.Strong, new Rectangle(x, y + Theme.S(2), width, Theme.S(20)), Theme.Text, Ui.Plain);
            var costSize = cost.Length == 0 ? 0 : TextRenderer.MeasureText(g, cost, Ui.Small, Size.Empty, TextFormatFlags.NoPadding).Width + Theme.S(8);
            if (cost.Length > 0) TextRenderer.DrawText(g, cost, Ui.Small, new Point(x, y + Theme.S(23)), Theme.Gold, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, item.Stats.Length > 0 ? item.Stats : item.Description, Ui.Small, new Rectangle(x + costSize, y + Theme.S(23), width - costSize, Theme.S(18)), Theme.Muted, Ui.Plain);
            return;
        }

        var costWidth = cost.Length == 0 ? 0 : TextRenderer.MeasureText(g, cost, Ui.Small, Size.Empty, TextFormatFlags.NoPadding).Width;
        TextRenderer.DrawText(g, item.Name, Ui.Strong, new Rectangle(x, y, width - costWidth - Theme.S(8), Theme.S(20)), Theme.Text, Ui.Plain);
        if (cost.Length > 0) TextRenderer.DrawText(g, cost, Ui.Small, new Rectangle(bounds.Right - costWidth, y + Theme.S(1), costWidth, Theme.S(20)), Theme.Gold, TextFormatFlags.NoPadding);
        y += Theme.S(22);

        var statsHeight = Line(item.Stats, Ui.Text, width);
        TextRenderer.DrawText(g, item.Stats, Ui.Text, new Rectangle(x, y, width, statsHeight), Theme.AccentHover, Ui.Wrap);
        y += statsHeight;
        TextRenderer.DrawText(g, item.Description, Ui.Small, new Rectangle(x, y, width, bounds.Bottom - y), Theme.Muted, Ui.Wrap);
    }

    static int Line(string text, Font font, int width)
    {
        return text.Length == 0 ? 0 : TextRenderer.MeasureText(text, font, new Size(width, int.MaxValue), Ui.Wrap).Height + Theme.S(2);
    }
}
