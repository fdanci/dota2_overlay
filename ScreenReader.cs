using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;

namespace Dota2Overlay;

/// <summary>
/// Reads the text of the game's window from its picture on the screen, with the reader that Windows has: in the middle, where
/// the shop starts and where the rewards are, or over the whole width, since a shop with more columns goes close to the edges.
/// </summary>
internal sealed class ScreenReader(string game)
{
    /// <summary>
    /// Where the rewards and a shop of three columns are, as parts of the height of the game, from its middle and from its top.
    /// </summary>
    private const double HalfWidth = 0.33 * 16 / 9;
    private const double Top = 0.08;
    private const double Bottom = 0.87;

    /// <summary>The height, in pixels, that the game is made to before it is read: the names in the shop are too small as they are.</summary>
    public const double Height = 2160;

    private readonly OcrEngine? _engine = OcrEngine.TryCreateFromLanguage(new Language("en-US")) ?? OcrEngine.TryCreateFromUserProfileLanguages();

    /// <summary>Around a small place that is read alone, since the reader wants more than a line of text.</summary>
    private const int Margin = 40;

    /// <summary>The same for each reading, since it is of many megabytes.</summary>
    private byte[] _pixels = [];

    /// <summary>What <see cref="_pixels"/> holds now: how wide the picture is, and where in the game its corner is.</summary>
    private int _width;
    private Vector _corner;

    public bool CanRead => _engine is not null;

    /// <summary>The window of the game, when it is the one that is played in now.</summary>
    public Int32Rect? GameOnTop()
    {
        var window = Native.GetForegroundWindow();
        _ = Native.GetWindowThreadProcessId(window, out var id);
        try
        {
            using var process = Process.GetProcessById(id);
            return process.ProcessName.Equals(game, StringComparison.OrdinalIgnoreCase) ? Native.InsideOf(window) : null;
        }
        catch (ArgumentException)
        {
            // It was closed meanwhile.
            return null;
        }
    }

    /// <param name="covered">What the overlay covers, in pixels of the screen, so that it does not read itself.</param>
    /// <param name="wide">Whether to read the whole width, and not only the middle.</param>
    public async Task<IReadOnlyList<ScreenText>> ReadAsync(Int32Rect window, IReadOnlyList<Rect> covered, bool wide = false)
    {
        var part = Middle(window, wide);
        var scale = Height / window.Height;
        var (width, height) = ((int)(part.Width * scale), (int)(part.Height * scale));
        if (_pixels.Length != width * height * 4)
        {
            _pixels = new byte[width * height * 4];
        }

        Native.Capture(part, width, height, _pixels);
        foreach (var place in covered)
        {
            Blacken(_pixels, width, height, new Rect(
                (place.X - part.X) * scale,
                (place.Y - part.Y) * scale,
                place.Width * scale,
                place.Height * scale));
        }

        (_width, _corner) = (width, new Vector((part.X - window.X) * scale, (part.Y - window.Y) * scale));
        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(_pixels.AsBuffer(), BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Ignore);
        return await RecognizeAsync(bitmap, _pixels, _corner);
    }

    /// <summary>The same reading, from a screenshot of the whole game.</summary>
    public async Task<IReadOnlyList<ScreenText>> ReadFileAsync(string path, bool wide = false)
    {
        var file = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(path));
        using var stream = await file.OpenReadAsync();
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var scale = Height / decoder.PixelHeight;
        var (width, height) = ((int)(decoder.PixelWidth * scale), (int)(decoder.PixelHeight * scale));
        var part = Middle(new Int32Rect(0, 0, width, height), wide);
        var crop = new BitmapTransform
        {
            ScaledWidth = (uint)width,
            ScaledHeight = (uint)height,
            InterpolationMode = BitmapInterpolationMode.Fant,
            Bounds = new BitmapBounds { X = (uint)part.X, Y = (uint)part.Y, Width = (uint)part.Width, Height = (uint)part.Height },
        };
        using var bitmap = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, crop, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        _pixels = new byte[part.Width * part.Height * 4];
        bitmap.CopyToBuffer(_pixels.AsBuffer());
        (_width, _corner) = (part.Width, new Vector(part.X, part.Y));
        return await RecognizeAsync(bitmap, _pixels, _corner);
    }

    /// <summary>
    /// Reads small places of the last picture once more, each alone. A short number, as a price is, is sometimes missed among
    /// all the rest, and found when there is nothing else around it.
    /// </summary>
    /// <param name="places">Measured as for <see cref="ScreenText"/>.</param>
    public async Task<IReadOnlyList<ScreenText>> ReadAgainAsync(IReadOnlyList<Rect> places)
    {
        var texts = new List<ScreenText>();
        var height = _width == 0 ? 0 : _pixels.Length / 4 / _width;
        foreach (var place in places)
        {
            var inside = Rect.Offset(place, -_corner);
            inside.Intersect(new Rect(0, 0, _width, height));
            if (inside.IsEmpty || (int)inside.Width == 0 || (int)inside.Height == 0)
            {
                continue;
            }

            var (left, top, wide, high) = ((int)inside.Left, (int)inside.Top, (int)inside.Width, (int)inside.Height);
            var pixels = new byte[(wide + (2 * Margin)) * (high + (2 * Margin)) * 4];
            for (var row = 0; row < high; row++)
            {
                Array.Copy(_pixels, (((top + row) * _width) + left) * 4, pixels, (((row + Margin) * (wide + (2 * Margin))) + Margin) * 4, wide * 4);
            }

            using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(
                pixels.AsBuffer(), BitmapPixelFormat.Bgra8, wide + (2 * Margin), high + (2 * Margin), BitmapAlphaMode.Ignore);
            texts.AddRange(await RecognizeAsync(bitmap, pixels, _corner + new Vector(left - Margin, top - Margin)));
        }

        return texts;
    }

    /// <summary>The part of the game that is read. The top and the bottom of it have nothing of the shop.</summary>
    internal static Int32Rect Middle(Int32Rect window, bool wide)
    {
        var half = wide ? window.Width / 2 : (int)Math.Min(window.Width / 2, window.Height * HalfWidth);
        return new Int32Rect(
            window.X + (window.Width / 2) - half,
            window.Y + (int)(window.Height * Top),
            2 * half,
            (int)(window.Height * (Bottom - Top)));
    }

    private static void Blacken(byte[] pixels, int width, int height, Rect place)
    {
        place.Intersect(new Rect(0, 0, width, height));
        if (place.IsEmpty)
        {
            return;
        }

        for (var y = (int)place.Top; y < (int)place.Bottom; y++)
        {
            Array.Clear(pixels, ((y * width) + (int)place.Left) * 4, (int)place.Width * 4);
        }
    }

    private async Task<IReadOnlyList<ScreenText>> RecognizeAsync(SoftwareBitmap bitmap, byte[] pixels, Vector corner)
    {
        if (_engine is null)
        {
            return [];
        }

        var result = await _engine.RecognizeAsync(bitmap);
        return [.. result.Lines.SelectMany(Split).Select(text => text with
        {
            Place = Rect.Offset(text.Place, corner),
            Brightness = Brightness(pixels, bitmap.PixelWidth, bitmap.PixelHeight, text.Place),
        })];
    }

    /// <summary>Of the letters, which are the brightest there: by the green of the pixels, of which one in twenty is brighter.</summary>
    private static int Brightness(byte[] pixels, int width, int height, Rect place)
    {
        place.Intersect(new Rect(0, 0, width, height));
        if (place.IsEmpty)
        {
            return 0;
        }

        var counts = new int[256];
        var all = 0;
        for (var y = (int)place.Top; y < (int)place.Bottom; y++)
        {
            for (var x = (int)place.Left; x < (int)place.Right; x++, all++)
            {
                counts[pixels[(((y * width) + x) * 4) + 1]]++;
            }
        }

        var brightness = 255;
        for (var brighter = counts[255]; brightness > 0 && brighter <= all / 20; brighter += counts[brightness])
        {
            brightness--;
        }

        return brightness;
    }

    /// <summary>The names in two columns of the shop can be read as one line, so a line is cut where the gap is wide.</summary>
    private static IEnumerable<ScreenText> Split(OcrLine line)
    {
        var words = new List<OcrWord>();
        foreach (var word in line.Words)
        {
            if (words.Count > 0 && word.BoundingRect.Left - words[^1].BoundingRect.Right > 1.5 * word.BoundingRect.Height)
            {
                yield return Join(words);
                words.Clear();
            }

            words.Add(word);
        }

        if (words.Count > 0)
        {
            yield return Join(words);
        }
    }

    private static ScreenText Join(List<OcrWord> words)
    {
        var place = Rect.Empty;
        foreach (var word in words)
        {
            var box = word.BoundingRect;
            place.Union(new Rect(box.X, box.Y, box.Width, box.Height));
        }

        return new ScreenText(string.Join(' ', words.Select(word => word.Text)), place);
    }
}
