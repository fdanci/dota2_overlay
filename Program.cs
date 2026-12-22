using System.IO;
using System.Text.Json;
using System.Windows;

namespace Dota2Overlay;

internal static class Program
{
    [STAThread]
    private static int Main(string[] arguments)
    {
        if (arguments is ["--check", var picture, var hero])
        {
            return CheckAsync(picture, hero).GetAwaiter().GetResult();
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

    /// <summary>Writes what is read from a screenshot of the game, and what of it the hero needs, to see why a name is missed.</summary>
    private static async Task<int> CheckAsync(string picture, string name)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var config = Config.Load(Path.Combine(AppContext.BaseDirectory, "config.json"));
        var hero = config.Heroes.First(hero => hero.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        var texts = await new ScreenReader(config.Game).ReadFileAsync(picture).ConfigureAwait(false);
        foreach (var text in texts)
        {
            Console.WriteLine($"{text.Place.X,5:0} {text.Place.Y,5:0}  {text.Text}");
        }

        var view = ShopMatcher.Look(texts, hero);
        Console.WriteLine($"--- {(view.IsOpen ? "deschis" : "închis")}");
        foreach (var offer in view.Offers)
        {
            Console.WriteLine($"{offer.IsGood?.ToString() ?? "-",-5} {offer.Section}: {offer.Name} [{offer.Tag}] {offer.Detail}");
        }

        return 0;
    }
}
