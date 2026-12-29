using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Dota2Overlay;

/// <summary>What is read from the files of the installed game, which are never written.</summary>
/// <param name="Icons">The pictures of the items, by how the game calls them.</param>
/// <param name="Names">How the game shows each item, by how it calls it, as in item_blink.</param>
internal sealed record GameData(IReadOnlyDictionary<string, BitmapSource> Icons, IReadOnlyDictionary<string, string> Names)
{
    public static GameData None { get; } = new(new Dictionary<string, BitmapSource>(), new Dictionary<string, string>());
}

internal static partial class GameFiles
{
    private const string IconKind = "vtex_c";
    private const string IconFolder = "panorama/images/items";
    private const string Ending = "_png";
    private const string TextKind = "txt";
    private const string TextFolder = "resource/localization";

    /// <summary>The names of the items of the game.</summary>
    private static readonly string[] _texts = ["abilities_english", "dota_english", "dark_carnival_game_mode_english"];

    /// <summary>The names that only the event has, or that it changes, from the folder of the list of the game's files.</summary>
    private static readonly string[] _eventTexts = ["..", "dota_addons", "dark_carnival", "resource", "addon_english.txt"];

    /// <summary>The number of the archive that means the list itself.</summary>
    private const int InList = 0x7FFF;

    private const byte Dxt5 = 2;
    private const byte Bgra = 28;

    /// <param name="icons">
    /// The items whose pictures are needed, as the game calls them, which is not how it shows them. One of the event has its
    /// folder before the name, as in "dark_carnival_game_mode/vermillion_robe".
    /// </param>
    /// <returns>What could be read. Without a picture, a mark still has its text.</returns>
    public static GameData Load(IReadOnlySet<string> icons)
    {
        var pictures = new Dictionary<string, BitmapSource>();
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (FindList() is not { } list)
            {
                return GameData.None;
            }

            // First, since the name that the event gives an item is the one on the screen.
            var eventTexts = Path.Combine([Path.GetDirectoryName(list)!, .. _eventTexts]);
            if (File.Exists(eventTexts))
            {
                AddNames(File.ReadAllBytes(eventTexts), names);
            }

            var files = Find(list, (kind, folder, file) => kind == IconKind
                ? IconName(folder, file) is { } icon && icons.Contains(icon)
                : kind == TextKind && folder == TextFolder && _texts.Contains(file));
            foreach (var (kind, folder, name, file) in files)
            {
                if (kind == TextKind)
                {
                    AddNames(file, names);
                }
                else if (IconName(folder, name) is { } icon && Decode(file) is { } picture)
                {
                    pictures[icon] = picture;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or IndexOutOfRangeException or OverflowException)
        {
            // The game is being updated, or its files are not as they were.
        }

        return new GameData(pictures, names);
    }

    /// <returns>The name of a picture of an item, with its folder when it is not with the others. None for another file.</returns>
    internal static string? IconName(string folder, string file)
    {
        if (!file.EndsWith(Ending, StringComparison.Ordinal))
        {
            return null;
        }

        var name = file[..^Ending.Length];
        return folder == IconFolder ? name
            : folder.StartsWith(IconFolder + "/", StringComparison.Ordinal) ? $"{folder[(IconFolder.Length + 1)..]}/{name}"
            : null;
    }

    private static void AddNames(ReadOnlySpan<byte> file, Dictionary<string, string> names)
    {
        var text = file.StartsWith<byte>([0xFF, 0xFE]) ? Encoding.Unicode.GetString(file) : Encoding.UTF8.GetString(file);
        foreach (Match match in ItemName().Matches(text))
        {
            names.TryAdd(match.Groups[1].Value, match.Groups[2].Value);
        }
    }

    /// <summary>Some names have, after a colon, a mark for the words that change with the number.</summary>
    [GeneratedRegex("\"DOTA_Tooltip_ability_(item_\\w+)(?::\\w+)?\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase)]
    private static partial Regex ItemName();

    /// <summary>The list of the game's files, in the first Steam library that has the game.</summary>
    private static string? FindList()
    {
        if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) is not string steam)
        {
            return null;
        }

        var libraries = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        var others = File.Exists(libraries)
            ? LibraryPath().Matches(File.ReadAllText(libraries)).Select(match => match.Groups[1].Value.Replace(@"\\", @"\", StringComparison.Ordinal))
            : [];
        return others.Prepend(steam)
            .Select(library => Path.Combine(library, "steamapps", "common", "dota 2 beta", "game", "dota", "pak01_dir.vpk"))
            .FirstOrDefault(File.Exists);
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")]
    private static partial Regex LibraryPath();

    /// <summary>The list has the kinds of files, for each its folders, and for each folder its files, all ended by an empty name.</summary>
    private static List<(string Kind, string Folder, string Name, byte[] File)> Find(string list, Func<string, string, string, bool> isWanted)
    {
        var bytes = ReadPart(list, 0, null);
        var found = new List<(string Kind, string Folder, string Name, byte[] File)>();
        var headerSize = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)) == 2 ? 28 : 12;
        var afterList = headerSize + BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(8));
        var at = headerSize;
        while (Next() is { Length: > 0 } kind)
        {
            while (Next() is { Length: > 0 } folder)
            {
                while (Next() is { Length: > 0 } file)
                {
                    var entry = bytes.AsSpan(at, 18);
                    var startSize = BinaryPrimitives.ReadUInt16LittleEndian(entry[4..]);
                    var archive = BinaryPrimitives.ReadUInt16LittleEndian(entry[6..]);
                    var offset = BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);
                    var size = BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);
                    at += 18;
                    if (isWanted(kind, folder, file))
                    {
                        var rest = archive == InList
                            ? ReadPart(list, afterList + offset, checked((int)size))
                            : ReadPart(list.Replace("_dir.vpk", $"_{archive:000}.vpk", StringComparison.Ordinal), offset, checked((int)size));
                        found.Add((kind, folder, file, [.. bytes.AsSpan(at, startSize), .. rest]));
                    }

                    at += startSize;
                }
            }
        }

        return found;

        string Next()
        {
            var length = bytes.AsSpan(at).IndexOf((byte)0);
            var text = Encoding.UTF8.GetString(bytes, at, length);
            at += length + 1;
            return text;
        }
    }

    /// <summary>Steam can still write or replace the file meanwhile.</summary>
    private static byte[] ReadPart(string path, long offset, int? size)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        file.Position = offset;
        var bytes = new byte[size ?? checked((int)file.Length)];
        file.ReadExactly(bytes);
        return bytes;
    }

    /// <summary>Null for the kinds that no item has now.</summary>
    private static BitmapSource? Decode(ReadOnlySpan<byte> file)
    {
        // The blocks are listed after the header, and the pixels come after all of them.
        var pixels = file[(int)BinaryPrimitives.ReadUInt32LittleEndian(file)..];
        var block = 8 + (int)BinaryPrimitives.ReadUInt32LittleEndian(file[8..]);
        while (!file.Slice(block, 4).SequenceEqual("DATA"u8))
        {
            block += 12;
        }

        var texture = file[(block + 4 + (int)BinaryPrimitives.ReadUInt32LittleEndian(file[(block + 4)..]))..];
        var width = BinaryPrimitives.ReadUInt16LittleEndian(texture[20..]);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(texture[22..]);
        var (format, levels) = (texture[26], texture[27]);
        if (levels != 1 || format is not (Dxt5 or Bgra))
        {
            return null;
        }

        var stride = (width + 3) / 4 * 16;
        var icon = format == Bgra
            ? BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels[..(width * height * 4)].ToArray(), width * 4)
            : BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, FromBlocks(pixels, stride, height), stride);
        icon.Freeze();
        return icon;
    }

    /// <summary>
    /// Each 16 bytes are 4 x 4 pixels: first one value and then one color of each, both as two ends and where each pixel is
    /// between them. The value is how light the pixel is. The color only says how far it is from gray, to orange and to green.
    /// </summary>
    private static byte[] FromBlocks(ReadOnlySpan<byte> blocks, int stride, int height)
    {
        var result = new byte[stride * ((height + 3) / 4 * 4)];
        Span<int> lights = stackalloc int[8];
        Span<int> colors = stackalloc int[12];
        for (var top = 0; top < height; top += 4)
        {
            for (var left = 0; left < stride; left += 16)
            {
                var block = blocks[..16];
                blocks = blocks[16..];
                SetLights(block, lights);
                SetColors(block, colors);
                var lightPlaces = BinaryPrimitives.ReadUInt64LittleEndian(block) >> 16;
                var colorPlaces = BinaryPrimitives.ReadUInt32LittleEndian(block[12..]);
                for (var pixel = 0; pixel < 16; pixel++)
                {
                    var light = lights[(int)((lightPlaces >> (pixel * 3)) & 7)];
                    var color = colors.Slice((int)((colorPlaces >> (pixel * 2)) & 3) * 3, 3);

                    // Blue says by how much the others were made larger, to be kept more exactly.
                    var scale = (color[2] / 8.0) + 1;
                    var (orange, green) = ((color[0] - 128) / scale, (color[1] - 128) / scale);
                    var at = ((top + (pixel / 4)) * stride) + left + (pixel % 4 * 4);
                    result[at] = ToByte(light - orange - green);
                    result[at + 1] = ToByte(light + green);
                    result[at + 2] = ToByte(light + orange - green);
                }
            }
        }

        return result;

        static byte ToByte(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);
    }

    private static void SetLights(ReadOnlySpan<byte> block, Span<int> lights)
    {
        var (first, second) = (block[0], block[1]);
        (lights[0], lights[1]) = (first, second);
        var steps = first > second ? 7 : 5;
        for (var step = 1; step < steps; step++)
        {
            lights[step + 1] = (((steps - step) * first) + (step * second)) / steps;
        }

        if (steps == 5)
        {
            (lights[6], lights[7]) = (0, 255);
        }
    }

    private static void SetColors(ReadOnlySpan<byte> block, Span<int> colors)
    {
        for (var end = 0; end < 2; end++)
        {
            var color = BinaryPrimitives.ReadUInt16LittleEndian(block[(8 + (end * 2))..]);
            colors[end * 3] = (color >> 11) * 255 / 31;
            colors[(end * 3) + 1] = ((color >> 5) & 63) * 255 / 63;
            colors[(end * 3) + 2] = (color & 31) * 255 / 31;
        }

        for (var part = 0; part < 3; part++)
        {
            colors[6 + part] = ((2 * colors[part]) + colors[3 + part]) / 3;
            colors[9 + part] = (colors[part] + (2 * colors[3 + part])) / 3;
        }
    }
}
