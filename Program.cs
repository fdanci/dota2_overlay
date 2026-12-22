using System.IO;
using System.Text.Json;
using System.Windows;

namespace Dota2Overlay;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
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
}
