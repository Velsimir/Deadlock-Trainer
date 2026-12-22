using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;

namespace DeadlockTrainer.Launcher;

interface ISheets
{
    IEnumerable<Rectangle> Sheets { get; }
}

static class Art
{
    static readonly Dictionary<string, Image?> Loaded = new();

    public static Image? Get(string name)
    {
        if (Loaded.TryGetValue(name, out var known)) return known;
        var assembly = Assembly.GetExecutingAssembly();
        var resource = assembly.GetManifestResourceNames().FirstOrDefault(n => n.Contains($".Art.{name}.", StringComparison.OrdinalIgnoreCase));
        Image? image = null;
        if (resource != null)
        {
            using var stream = assembly.GetManifestResourceStream(resource)!;
            using var source = Image.FromStream(stream);
            var bitmap = new Bitmap(source.Width, source.Height, PixelFormat.Format32bppPArgb);
            using var g = Graphics.FromImage(bitmap);
            g.DrawImage(source, new Rectangle(Point.Empty, bitmap.Size));
            image = bitmap;
        }
        Loaded[name] = image;
        return image;
    }

    public static void Cover(Graphics g, Image image, RectangleF frame)
    {
        var scale = Math.Max(frame.Width / image.Width, frame.Height / image.Height);
        var width = frame.Width / scale;
        var height = frame.Height / scale;
        var source = new RectangleF((image.Width - width) / 2, (image.Height - height) / 2, width, height);
        var state = g.Save();
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(image, frame, source, GraphicsUnit.Pixel);
        g.Restore(state);
    }
}

static class Backdrop
{
    const string ArtName = "board";
    const int TileSize = 512;
    const float Grain = 9f;
    const float Vignette = 0.34f;

    static Bitmap? _picture;
    static Rectangle _page;
    static float[]? _noise;

    public static void Fit(Rectangle page)
    {
        if (page == _page || page.Width <= 0 || page.Height <= 0) return;
        var old = _picture;
        _picture = Art.Get(ArtName) is { } art ? FromArt(art, page.Size) : Drawn(page.Size);
        _page = page;
        old?.Dispose();
    }

    public static void Paint(Graphics g, Control control, Color back)
    {
        if (back != Theme.Back || _picture == null)
        {
            g.Clear(back);
            return;
        }

        var x = -_page.X;
        var y = -_page.Y;
        for (var c = control; c is { } and not Form; c = c.Parent)
        {
            x += c.Left;
            y += c.Top;
        }
        Blit(g, _picture, -x, -y);
    }

    public static void Blit(Graphics g, Bitmap picture, int left, int top)
    {
        var seen = Rectangle.Intersect(Rectangle.Ceiling(g.VisibleClipBounds), new Rectangle(left, top, picture.Width, picture.Height));
        if (seen.IsEmpty) return;
        var state = g.Save();
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(picture, seen, seen.X - left, seen.Y - top, seen.Width, seen.Height, GraphicsUnit.Pixel);
        g.Restore(state);
    }

    static Bitmap FromArt(Image art, Size size)
    {
        var picture = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(picture);
        Art.Cover(g, art, new RectangleF(PointF.Empty, size));
        return picture;
    }

    static Bitmap Drawn(Size size)
    {
        var tile = _noise ??= Noise();
        var pixels = new int[size.Width * size.Height];
        var across = new float[size.Width];
        for (var x = 0; x < size.Width; x++)
        {
            var u = (x + 0.5f) / size.Width * 2 - 1;
            across[x] = u * u;
        }
        float red = Theme.Back.R, green = Theme.Back.G, blue = Theme.Back.B;
        for (var y = 0; y < size.Height; y++)
        {
            var v = (y + 0.5f) / size.Height * 2 - 1;
            var row = y * size.Width;
            var noise = y % TileSize * TileSize;
            for (var x = 0; x < across.Length; x++)
            {
                var far = (across[x] + v * v) / 2;
                var light = 1.06f - Vignette * far * far;
                var grain = tile[noise + x % TileSize];
                pixels[row + x] = 255 << 24 | Channel(red * light + grain) << 16 | Channel(green * light + grain) << 8 | Channel(blue * light + grain);
            }
        }
        var picture = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
        var data = picture.LockBits(new Rectangle(Point.Empty, size), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        picture.UnlockBits(data);
        return picture;
    }

    static int Channel(float value)
    {
        return (int)Math.Clamp(value, 0f, 255f);
    }

    static float[] Noise()
    {
        var random = new Random(7);
        var raw = new float[TileSize * TileSize];
        for (var i = 0; i < raw.Length; i++) raw[i] = (float)random.NextDouble() * 2 - 1;
        var smooth = new float[raw.Length];
        for (var y = 0; y < TileSize; y++)
            for (var x = 0; x < TileSize; x++)
            {
                var sum = 0f;
                for (var i = -1; i <= 1; i++) sum += raw[y * TileSize + (x + i + TileSize) % TileSize];
                smooth[y * TileSize + x] = (sum / 3 + raw[(y + 1) % TileSize * TileSize + x] * 0.35f) * Grain;
            }
        return smooth;
    }
}

static class Sheet
{
    const int Strength = 74;

    static int Blur => Theme.S(9);
    static int Drop => Theme.S(3);

    public static void Shadow(Graphics g, Rectangle paper)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.None;
        g.PixelOffsetMode = PixelOffsetMode.Default;
        for (var i = -Drop; i < Blur; i++)
        {
            var fade = 1f - Math.Max(0, i) / (float)Blur;
            using var pen = new Pen(Color.FromArgb((int)(Strength * fade * fade), 0, 0, 0));
            g.DrawRectangle(pen, paper.X - i, paper.Y - i + Drop, paper.Width - 1 + i * 2, paper.Height - 1 + i * 2);
        }
        g.Restore(state);
    }

    public static void Draw(Graphics g, Rectangle paper, Color? color = null)
    {
        Shadow(g, paper);
        Ui.Fill(g, paper, color ?? Theme.Card);
    }
}

sealed class Piece : IDisposable
{
    const int Margin = 22;

    Piece(Bitmap picture, PointF corner, float scale)
    {
        Picture = picture;
        Scale = scale;
        Corner = corner;
    }

    public Bitmap Picture { get; }

    float Scale { get; }

    PointF Corner { get; }

    public static Piece Make(SizeF size, float angle, float scale, Color paper, Action<Graphics> draw)
    {
        var radians = angle * MathF.PI / 180;
        var cos = Math.Abs(MathF.Cos(radians));
        var sin = Math.Abs(MathF.Sin(radians));
        var width = (int)MathF.Ceiling((size.Width * cos + size.Height * sin + Margin * 2) * scale);
        var height = (int)MathF.Ceiling((size.Width * sin + size.Height * cos + Margin * 2) * scale);
        var picture = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(picture);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
        g.TranslateTransform(width / 2f, height / 2f);
        g.RotateTransform(angle);
        g.ScaleTransform(scale, scale);
        g.TranslateTransform(-size.Width / 2, -size.Height / 2);
        for (var i = 14; i >= 0; i--)
        {
            using var shade = new SolidBrush(Color.FromArgb(4 + (14 - i) / 3, 0, 0, 0));
            using var path = Rounded(new RectangleF(-i, 5 - i, size.Width + i * 2, size.Height + i * 2), Math.Max(1f, i));
            g.FillPath(shade, path);
        }
        using (var brush = new SolidBrush(paper)) g.FillRectangle(brush, 0, 0, size.Width, size.Height);
        draw(g);
        return new Piece(picture, new PointF(width / 2f, height / 2f), scale);
    }

    public void Draw(Graphics g, PointF center, float scale, float opacity = 1f)
    {
        var stretch = scale / Scale;
        if (Math.Abs(stretch - 1f) > 0.001f)
        {
            if (opacity < 0.995f) return;
            var state = g.Save();
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.DrawImage(Picture, center.X - Corner.X * stretch, center.Y - Corner.Y * stretch, Picture.Width * stretch, Picture.Height * stretch);
            g.Restore(state);
            return;
        }
        var left = (int)MathF.Round(center.X - Corner.X);
        var top = (int)MathF.Round(center.Y - Corner.Y);
        if (opacity >= 0.995f)
        {
            Backdrop.Blit(g, Picture, left, top);
            return;
        }
        if (opacity <= 0.005f) return;
        using var attributes = new ImageAttributes();
        attributes.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
        g.DrawImage(Picture, new Rectangle(left, top, Picture.Width, Picture.Height), 0, 0, Picture.Width, Picture.Height, GraphicsUnit.Pixel, attributes);
    }

    public static void Polaroid(Graphics g, SizeF size, Image? image, string caption)
    {
        const float edge = 7f;
        var frame = new RectangleF(edge, edge, size.Width - edge * 2, caption.Length > 0 ? size.Width - edge * 2 : size.Height - edge * 3.4f);
        Photo(g, frame, image);
        if (caption.Length == 0) return;
        using var font = Fonts.MonoPixels(14);
        using var ink = new SolidBrush(Theme.Text);
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(caption, font, ink, new RectangleF(0, frame.Bottom, size.Width, size.Height - frame.Bottom), format);
    }

    public static void Stamp(Graphics g, string text, PointF center, float angle, float size)
    {
        using var font = Fonts.MonoPixels(size);
        var room = g.MeasureString(text, font, PointF.Empty, StringFormat.GenericTypographic);
        var side = size * 0.75f;
        var state = g.Save();
        g.TranslateTransform(center.X, center.Y);
        g.RotateTransform(angle);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
        using var pen = new Pen(Color.FromArgb(230, Theme.Accent), size * 0.17f);
        using var ink = new SolidBrush(Color.FromArgb(230, Theme.Accent));
        g.DrawRectangle(pen, -room.Width / 2 - side, -room.Height / 2 - side / 2, room.Width + side * 2, room.Height + side);
        g.DrawString(text, font, ink, new PointF(-room.Width / 2, -room.Height / 2), StringFormat.GenericTypographic);
        g.Restore(state);
    }

    public static void Photo(Graphics g, RectangleF frame, Image? image, Color? back = null)
    {
        using var dark = new SolidBrush(back ?? Theme.Frame);
        g.FillRectangle(dark, frame);
        if (image != null) Art.Cover(g, image, frame);
    }

    static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public void Dispose()
    {
        Picture.Dispose();
    }
}
