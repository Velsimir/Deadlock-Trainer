using System.Drawing.Drawing2D;

namespace DeadlockTrainer.Launcher;

public static class Pictures
{
    public const string Items = "items";
    public const string Heroes = "heroes";
    const int Parallel = 4;

    static readonly Dictionary<string, Image?> Loaded = new();

    public static string PathOf(string dataDir, string folder, string key)
    {
        return Path.Combine(dataDir, folder, key + ".png");
    }

    public static Image? Item(string dataDir, string className)
    {
        return Get(dataDir, Items, className);
    }

    public static Image? Hero(string dataDir, int heroId)
    {
        return heroId == 0 ? null : Get(dataDir, Heroes, heroId.ToString());
    }

    static Image? Get(string dataDir, string folder, string key)
    {
        var path = PathOf(dataDir, folder, key);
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

    public static async Task DownloadAsync(DeadlockApi api, string dataDir, string folder, IEnumerable<(string Key, string Url)> pictures, CancellationToken cancel)
    {
        var missing = pictures.Where(p => p.Key.Length > 0 && p.Url.Length > 0).DistinctBy(p => p.Key).Where(p => !File.Exists(PathOf(dataDir, folder, p.Key))).ToList();
        if (missing.Count == 0) return;
        Directory.CreateDirectory(Path.Combine(dataDir, folder));
        using var gate = new SemaphoreSlim(Parallel);
        await Task.WhenAll(missing.Select(async picture =>
        {
            await gate.WaitAsync(cancel);
            try
            {
                var bytes = await api.BytesAsync(picture.Url, cancel);
                await File.WriteAllBytesAsync(PathOf(dataDir, folder, picture.Key), bytes, cancel);
            }
            catch (Exception e) when (e is HttpRequestException or IOException || e is TaskCanceledException && !cancel.IsCancellationRequested)
            {
            }
            finally
            {
                gate.Release();
            }
        }));
    }
}

public static class ItemPainter
{
    static int Icon => Theme.S(52);
    static int Gap => Theme.S(12);

    public static int Measure(DefenseItem item, int width)
    {
        var textWidth = width - Icon - Gap;
        var height = Theme.S(22) + Line(item.Note, Ui.Small, textWidth) + Line(item.Ally, Ui.Small, textWidth) + Line(item.Owned, Ui.Small, textWidth) + Line(item.Stats, Ui.Text, textWidth) + Line(item.Description, Ui.Small, textWidth);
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
        var cost = item.Cost > 0 ? L.T($"{item.Cost} душ", $"{item.Cost} souls") : "";
        if (compact)
        {
            TextRenderer.DrawText(g, item.Name, Ui.Strong, new Rectangle(x, y + Theme.S(2), width, Theme.S(20)), Theme.Text, Ui.Plain);
            var costSize = cost.Length == 0 ? 0 : TextRenderer.MeasureText(g, cost, Ui.Small, Size.Empty, Ui.Raw).Width + Theme.S(8);
            if (cost.Length > 0) TextRenderer.DrawText(g, cost, Ui.Small, new Point(x, y + Theme.S(23)), Theme.Gold, Ui.Raw);
            TextRenderer.DrawText(g, item.Short.Length > 0 ? item.Short : item.Stats.Length > 0 ? item.Stats : item.Description, Ui.Small, new Rectangle(x + costSize, y + Theme.S(23), width - costSize, Theme.S(18)), Theme.Muted, Ui.Plain);
            return;
        }

        var costWidth = cost.Length == 0 ? 0 : TextRenderer.MeasureText(g, cost, Ui.Small, Size.Empty, Ui.Raw).Width;
        TextRenderer.DrawText(g, item.Name, Ui.Strong, new Rectangle(x, y, width - costWidth - Theme.S(8), Theme.S(20)), Theme.Text, Ui.Plain);
        if (cost.Length > 0) TextRenderer.DrawText(g, cost, Ui.Small, new Rectangle(bounds.Right - costWidth, y + Theme.S(1), costWidth, Theme.S(20)), Theme.Gold, Ui.Raw);
        y += Theme.S(22);

        y += Part(g, item.Note, Ui.Small, Theme.Gold, x, y, width);
        y += Part(g, item.Ally, Ui.Small, Theme.Text, x, y, width);
        y += Part(g, item.Owned, Ui.Small, item.Have ? Theme.AccentHover : Theme.Error, x, y, width);
        y += Part(g, item.Stats, Ui.Text, Theme.AccentHover, x, y, width);
        Part(g, item.Description, Ui.Small, Theme.Muted, x, y, width);
    }

    static int Part(Graphics g, string text, Font font, Color color, int x, int y, int width)
    {
        var height = Line(text, font, width);
        if (height > 0) TextRenderer.DrawText(g, text, font, new Rectangle(x, y, width, height), color, Ui.Wrap);
        return height;
    }

    static int Line(string text, Font font, int width)
    {
        return text.Length == 0 ? 0 : TextRenderer.MeasureText(text, font, new Size(width, int.MaxValue), Ui.Wrap).Height + Theme.S(2);
    }
}
