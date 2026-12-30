using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Dota2Overlay;

internal static class Program
{
    [STAThread]
    private static int Main(string[] arguments)
    {
        if (arguments is ["--check", var picture, var hero, .. var rest])
        {
            // After the picture to save, the items that the hero has, with | between them.
            var owned = rest.ElementAtOrDefault(1)?.Split('|').ToHashSet();
            var view = CheckAsync(picture, hero, owned is null ? null : new Player(null, owned)).GetAwaiter().GetResult();
            if (rest is [{ Length: > 0 } marked, ..])
            {
                SaveMarked(picture, view, marked);
            }

            return 0;
        }

        if (arguments is ["--update", .. var paths])
        {
            return Update(paths.FirstOrDefault() ?? Path.Combine(AppContext.BaseDirectory, "config.json"));
        }

        if (arguments is ["--table", var name, var path])
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            // The picture is twice as large as the table, so that its small letters can be read.
            var window = new OverlayWindow(Config.Load(Path.Combine(AppContext.BaseDirectory, "config.json")), Path.Combine(AppContext.BaseDirectory, "state.json"));
            var (table, scale) = window.TableOf(name);
            table.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Save(table, table.DesiredSize, 2, path);
            window.Close();
            Console.WriteLine($"--- mărime pe acest ecran: {scale:0.00}");
            return 0;
        }

        using var single = new Mutex(initiallyOwned: true, "Dota2Overlay", out var first);
        if (!first)
        {
            MessageBox.Show("Overlay-ul rulează deja.", "Dota2Overlay");
            return 1;
        }

        Config config;
        try
        {
            config = Config.Load(Path.Combine(AppContext.BaseDirectory, "config.json"));
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            MessageBox.Show($"config.json nu se poate citi:\n{exception.Message}", "Dota2Overlay");
            return 1;
        }

        return new Application().Run(new OverlayWindow(config, Path.Combine(AppContext.BaseDirectory, "state.json")));
    }

    /// <summary>Brings the win rates of a config.json up to date. The overlay that runs has to be started again to show them.</summary>
    private static int Update(string path)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        try
        {
            Console.WriteLine(WinRates.UpdateAsync(path).GetAwaiter().GetResult());
            return 0;
        }
        catch (Exception exception) when (exception is System.Net.Http.HttpRequestException or TaskCanceledException or IOException
            or UnauthorizedAccessException or InvalidDataException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            Console.WriteLine($"Cifrele nu s-au putut actualiza: {exception.Message}");
            return 1;
        }
    }

    /// <summary>Writes what is read from a screenshot of the game, and what of it the hero needs, to see why a name is missed.</summary>
    private static async Task<ShopView> CheckAsync(string picture, string name, Player? player)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var config = Config.Load(Path.Combine(AppContext.BaseDirectory, "config.json"));
        var hero = config.Heroes.First(hero => hero.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        var reader = new ScreenReader(config.Game);
        // As the overlay does: the middle first, and with the shop open, the whole width.
        var texts = await reader.ReadFileAsync(picture).ConfigureAwait(false);
        var view = await ShopMatcher.LookTwiceAsync(reader, texts, hero, config.Recipes, config.Top, player).ConfigureAwait(false);
        if (view.IsOpen)
        {
            texts = await reader.ReadFileAsync(picture, wide: true).ConfigureAwait(false);
            view = await ShopMatcher.LookTwiceAsync(reader, texts, hero, config.Recipes, config.Top, player).ConfigureAwait(false);
        }

        foreach (var text in texts)
        {
            Console.WriteLine($"{text.Place.X,5:0} {text.Place.Y,5:0} {text.Place.Width,4:0} {text.Place.Height,3:0} {text.Brightness,4}  {text.Text}");
        }

        Console.WriteLine($"--- erou: {PlayedHero.Find(texts, config.Heroes)?.Name ?? "necunoscut"}");
        Console.WriteLine($"--- {(view.IsOpen ? "deschis" : "închis")}, aur: {view.Gold?.ToString() ?? "necunoscut"}");
        foreach (var offer in view.Offers)
        {
            Console.WriteLine($"{offer.IsGood?.ToString() ?? "-",-5} {offer.Section}: {offer.Name} [{offer.Tag}] {offer.Detail}");
        }

        return view;
    }

    /// <summary>The screenshot with the marks on it, as they are seen in the game.</summary>
    private static void SaveMarked(string picture, ShopView view, string path)
    {
        var icons = GameFiles.Load(Config.Load(Path.Combine(AppContext.BaseDirectory, "config.json")).Icons).Icons;
        var frame = BitmapFrame.Create(new Uri(Path.GetFullPath(picture)));
        var (width, height) = (frame.PixelWidth * ScreenReader.Height / frame.PixelHeight, ScreenReader.Height);
        var all = new Grid { Width = width, Height = height, Children = { new Image { Source = frame, Stretch = Stretch.Fill }, MarksWindow.Draw(view.Marks, icons) } };
        Save(all, new Size(width, height), 1, path);
    }

    private static void Save(FrameworkElement drawn, Size size, int times, string path)
    {
        drawn.Measure(size);
        drawn.Arrange(new Rect(size));
        var result = new RenderTargetBitmap((int)size.Width * times, (int)size.Height * times, 96 * times, 96 * times, PixelFormats.Pbgra32);
        result.Render(drawn);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(result) } };
        using var file = File.Create(path);
        encoder.Save(file);
    }
}
