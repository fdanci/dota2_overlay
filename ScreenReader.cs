using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;

namespace Dota2Overlay;

/// <summary>Reads the text in the middle of the game's window from its picture on the screen, with the reader that Windows has.</summary>
internal sealed class ScreenReader(string game)
{
    /// <summary>Where the shop and the rewards are, as parts of the height of the game, from its middle and from its top.</summary>
    private const double HalfWidth = 0.33 * 16 / 9;
    private const double Top = 0.08;
    private const double Bottom = 0.87;

    /// <summary>The height, in pixels, that the game is made to before it is read: the names in the shop are too small as they are.</summary>
    public const double Height = 2160;

    private readonly OcrEngine? _engine = OcrEngine.TryCreateFromLanguage(new Language("en-US")) ?? OcrEngine.TryCreateFromUserProfileLanguages();

    /// <summary>The same for each reading, since it is of many megabytes.</summary>
    private byte[] _pixels = [];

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
    public async Task<IReadOnlyList<ScreenText>> ReadAsync(Int32Rect window, IReadOnlyList<Rect> covered)
    {
        var part = Middle(window);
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

        using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(_pixels.AsBuffer(), BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Ignore);
        return await RecognizeAsync(bitmap, _pixels, new Vector((part.X - window.X) * scale, (part.Y - window.Y) * scale));
    }

    /// <summary>The same reading, from a screenshot of the whole game.</summary>
    public async Task<IReadOnlyList<ScreenText>> ReadFileAsync(string path)
    {
        var file = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(path));
        using var stream = await file.OpenReadAsync();
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var scale = Height / decoder.PixelHeight;
        var (width, height) = ((int)(decoder.PixelWidth * scale), (int)(decoder.PixelHeight * scale));
        var part = Middle(new Int32Rect(0, 0, width, height));
        var crop = new BitmapTransform
        {
            ScaledWidth = (uint)width,
            ScaledHeight = (uint)height,
            InterpolationMode = BitmapInterpolationMode.Fant,
            Bounds = new BitmapBounds { X = (uint)part.X, Y = (uint)part.Y, Width = (uint)part.Width, Height = (uint)part.Height },
        };
        using var bitmap = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, crop, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
        var pixels = new byte[part.Width * part.Height * 4];
        bitmap.CopyToBuffer(pixels.AsBuffer());
        return await RecognizeAsync(bitmap, pixels, new Vector(part.X, part.Y));
    }

    private static Int32Rect Middle(Int32Rect window)
    {
        var half = (int)Math.Min(window.Width / 2, window.Height * HalfWidth);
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
