using System.IO;
using System.Net;
using System.Text.Json;

namespace Dota2Overlay;

/// <summary>What is known of the player, from the game itself or from the screen.</summary>
/// <param name="Gold">Null when it is not known.</param>
/// <param name="Owned">The items that the hero has, as the game shows their names.</param>
internal sealed record Player(int? Gold, IReadOnlySet<string> Owned);

/// <summary>
/// Takes what the game tells about the player, when it is set to send it here: its gold and its items. The game does that by
/// itself, with what it calls game state integration, and nothing is asked from it. See the README for how it is turned on.
/// </summary>
internal sealed class GameState : IDisposable
{
    /// <summary>The game sends at least every ten seconds while a match is played.</summary>
    private static readonly TimeSpan _fresh = TimeSpan.FromSeconds(30);

    /// <summary>What the game sends is of a few kilobytes.</summary>
    private const long MaxSize = 1 << 20;

    private readonly HttpListener _listener = new();
    private volatile Told? _last;

    /// <summary>Only from this computer. False when another program has the port, and then nothing is known from the game.</summary>
    public bool Start(int port)
    {
        try
        {
            _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            _listener.Start();
        }
        catch (HttpListenerException)
        {
            return false;
        }

        _ = ListenAsync();
        return true;
    }

    /// <param name="names">How the game shows each item, by how it calls it.</param>
    /// <returns>Null when the game has told nothing of late.</returns>
    public Player? Now(IReadOnlyDictionary<string, string> names)
    {
        if (_last is not { } last || DateTime.UtcNow - last.At > _fresh)
        {
            return null;
        }

        return new Player(last.Gold, last.Items.Select(names.GetValueOrDefault).OfType<string>().ToHashSet());
    }

    public void Dispose() => _listener.Close();

    /// <summary>The game sends again all that it knows, until it is answered that it was received.</summary>
    private async Task ListenAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }

            try
            {
                if (context.Request is { HttpMethod: "POST", ContentLength64: > 0 and < MaxSize })
                {
                    using var document = await JsonDocument.ParseAsync(context.Request.InputStream).ConfigureAwait(false);
                    _last = Read(document.RootElement) ?? _last;
                }

                context.Response.StatusCode = (int)HttpStatusCode.OK;
            }
            catch (Exception exception) when (exception is JsonException or IOException or HttpListenerException)
            {
                context.Response.StatusCode = (int)HttpStatusCode.BadRequest;
            }

            try
            {
                context.Response.Close();
            }
            catch (Exception exception) when (exception is HttpListenerException or InvalidOperationException)
            {
                // The game did not wait for the answer.
            }
        }
    }

    /// <summary>Null outside a match, when the game tells nothing of the player.</summary>
    private static Told? Read(JsonElement all)
    {
        if (all.ValueKind != JsonValueKind.Object || !Has(all, "items", out var items))
        {
            return null;
        }

        var names = items.EnumerateObject()
            .Select(slot => slot.Value.ValueKind == JsonValueKind.Object && slot.Value.TryGetProperty("name", out var name) ? name.GetString() : null)
            .OfType<string>()
            .Where(name => name != "empty")
            .ToList();

        // What is used up when it is bought is not among the items, but the hero is said to have it.
        if (Has(all, "hero", out var hero))
        {
            names.AddRange(new[] { "aghanims_scepter", "aghanims_shard" }
                .Where(used => hero.TryGetProperty(used, out var has) && has.ValueKind == JsonValueKind.True)
                .Select(used => used == "aghanims_scepter" ? "item_ultimate_scepter" : "item_aghanims_shard"));
        }

        int? gold = Has(all, "player", out var player) && player.TryGetProperty("gold", out var amount) && amount.TryGetInt32(out var value)
            ? value
            : null;
        return new Told(DateTime.UtcNow, gold, names);
    }

    private static bool Has(JsonElement all, string name, out JsonElement part) =>
        all.TryGetProperty(name, out part) && part.ValueKind == JsonValueKind.Object;

    /// <param name="Items">As the game calls them, as in item_blink.</param>
    private sealed record Told(DateTime At, int? Gold, IReadOnlyList<string> Items);
}
