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
    static int Stripe => Theme.S(7);
    static int Icon => Theme.S(62);
    static int IconLeft => Theme.S(17);
    static int TextLeft => Theme.S(92);

    public static string Tip(DefenseItem item)
    {
        return string.Join("\n\n", new[] { item.Description, item.Note }.Where(t => t.Length > 0));
    }

    public static int Draw(Graphics? g, DefenseItem item, Image? image, int x, int y, int width, bool lacking)
    {
        var (number, caption, detail) = Figure(item);
        var side = number.Length == 0 ? 0 : new[] { Wide(number, Ui.Number), Wide(caption, Ui.Small), Wide(detail, Ui.Small) }.Max();
        var room = width - TextLeft - Theme.S(12) - (side == 0 ? 0 : side + Theme.S(12));
        var stats = item.Stats.Split(" · ", StringSplitOptions.RemoveEmptyEntries).Select(s => new Chip(s, s[0] is '-' or '−' ? Tone.Bad : Tone.Good)).ToList();
        var verdicts = Verdicts(item, lacking).ToList();
        var top = y + Theme.S(38);
        var statsHeight = Plates.Flow(null, stats, x + TextLeft, top, room);
        var bottom = top + statsHeight + Plates.Flow(null, verdicts, x + TextLeft, top + statsHeight, room);
        var height = Math.Max(Theme.S(104), bottom - y + Theme.S(6));
        if (g == null || !Blocks.Seen(g, y, height)) return height;

        Ui.Fill(g, new Rectangle(x, y, width, height), Theme.Clip);
        Ui.Outline(g, new Rectangle(x, y, width - 1, height - 1), Theme.Track);
        Ui.Fill(g, new Rectangle(x, y, Stripe, height), Edge(verdicts));
        Square(g, new Rectangle(x + IconLeft, y + Theme.S(13), Icon, Icon), item, image, Theme.Frame);
        if (item.Cost > 0) TextRenderer.DrawText(g, item.Cost.ToString(), Ui.SmallButton, new Rectangle(x + IconLeft, y + Theme.S(79), Icon, Theme.S(18)), Theme.Muted, Ui.Raw | TextFormatFlags.HorizontalCenter);
        TextRenderer.DrawText(g, item.Name, Ui.ItemName, new Rectangle(x + TextLeft - 1, y + Theme.S(10), room + Theme.S(8), Theme.S(24)), Theme.Text, Ui.Plain);
        Plates.Flow(g, stats, x + TextLeft, top, room);
        Plates.Flow(g, verdicts, x + TextLeft, top + statsHeight, room);
        if (side == 0) return height;

        var edge = x + width - Theme.S(12) - side;
        TextRenderer.DrawText(g, number, Ui.Number, new Rectangle(edge, y + Theme.S(7), side, Theme.S(30)), Theme.Text, Ui.Raw | TextFormatFlags.Right);
        TextRenderer.DrawText(g, caption, Ui.Small, new Rectangle(edge, y + Theme.S(38), side, Theme.S(18)), Theme.Muted, Ui.Raw | TextFormatFlags.Right);
        TextRenderer.DrawText(g, detail, Ui.Small, new Rectangle(edge, y + Theme.S(55), side, Theme.S(18)), Theme.Muted, Ui.Raw | TextFormatFlags.Right);
        return height;
    }

    public static void Square(Graphics g, Rectangle frame, DefenseItem item, Image? image, Color back)
    {
        Ui.Fill(g, frame, back);
        if (image == null)
        {
            TextRenderer.DrawText(g, item.Name.Length > 0 ? item.Name[..1] : "?", Ui.Heading, frame, Theme.SideMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(image, Rectangle.Inflate(frame, -Theme.S(4), -Theme.S(4)));
    }

    static (string Number, string Caption, string Detail) Figure(DefenseItem item)
    {
        if (item is { Share: > 0, Usual: > 0 }) return ("×" + Short(item.Share / item.Usual), L.T("чаще обычного", "the usual rate"), L.T($"{Short(item.Share)}% против {Short(item.Usual)}%", $"{Short(item.Share)}% vs {Short(item.Usual)}%"));
        if (item is { Missing: true, Total: > 0 }) return ($"{100.0 * item.Count / item.Total:0}%", L.T("матчей без него", "matches without it"), "");
        return ("", "", "");
    }

    static IEnumerable<Chip> Verdicts(DefenseItem item, bool lacking)
    {
        if (item.Total > 0)
        {
            var of = L.T($"{item.Count} из {item.Total}", $"{item.Count} of {item.Total}");
            if (item.Missing) yield return new Chip(L.T("Не хватало в ", "Missing in ") + of, Tone.BadSolid);
            else if (item.Count == 0) yield return new Chip(L.T("Не куплен ни разу · ", "Never bought · ") + of, Tone.BadSolid);
            else yield return new Chip(L.T("Куплен в ", "Bought in ") + of, item.Have ? Tone.GoodSolid : item.Count * 4 >= item.Total ? Tone.Mid : Tone.BadSolid);
        }
        else if (item.Owned.Length > 0)
        {
            yield return new Chip(item.Owned.TrimEnd('.'), item.Have ? Tone.GoodSolid : Tone.BadSolid);
        }
        else if (item.Ally.Length > 0)
        {
            yield return new Chip(item.Ally.TrimEnd('.'), Tone.Mid);
        }
        else if (lacking)
        {
            yield return new Chip(L.T("Не куплен", "Not bought"), Tone.BadSolid);
        }
    }

    static Color Edge(List<Chip> verdicts)
    {
        if (verdicts.Count == 0) return Theme.Border;
        return verdicts[0].Tone switch
        {
            Tone.GoodSolid => Theme.Good,
            Tone.Mid => Theme.Mid,
            _ => Theme.Error,
        };
    }

    static string Short(double value)
    {
        return value.ToString("0.#", L.Culture);
    }

    static int Wide(string text, Font font)
    {
        return text.Length == 0 ? 0 : TextRenderer.MeasureText(text, font, Size.Empty, Ui.Raw).Width;
    }
}
