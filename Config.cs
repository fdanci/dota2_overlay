using System.IO;
using System.Text.Json;

namespace Dota2Overlay;

/// <summary>What config.json holds: the keys, what items are made of, and the table of each hero.</summary>
/// <param name="Top">How many of the first items of a hero's table, of those not owned yet, are marked in the shop with their parts.</param>
/// <param name="GamePort">Where the game sends what it knows of the player, on this computer.</param>
/// <param name="WinRatesFrom">The day of the figures.</param>
/// <param name="Consumed">The items that are used up when they are bought, so that they take no place among those the hero ends with.</param>
internal sealed record Config(HotkeyNames Hotkeys, string Game, string Note, IReadOnlyList<Recipe> Recipes, IReadOnlyList<Hero> Heroes, int Top = 3,
    int GamePort = 53570, string? WinRatesFrom = null, IReadOnlyList<string>? Consumed = null)
{
    private static readonly JsonSerializerOptions _json = new()
    {
        PropertyNameCaseInsensitive = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    /// <summary>The pictures that can be needed, as the game calls the items.</summary>
    public IReadOnlySet<string> Icons => Recipes.Select(recipe => recipe.Icon).OfType<string>().ToHashSet();

    /// <summary>What a hero ends with, and which augments come first.</summary>
    public Build BuildOf(Hero hero) => Build.Of(hero, Recipes, Consumed ?? []);

    /// <summary>What is known of an item besides its name, if anything: its short name and how the game calls its picture.</summary>
    public Recipe? Known(string item) => Recipes.FirstOrDefault(recipe => recipe.Item == item);

    /// <summary>
    /// What an item is made of, in a line, or nothing for one that is bought whole or is not known. A part that is of the event
    /// has its own parts next to it, since the shop of the game does not say them either.
    /// </summary>
    public string? MadeOf(string item) => Known(item) is { } recipe
        ? Made(recipe, part => Known(part) is { Scroll: not null } own && Made(own, name => name) is { } inside ? $"{part} ({inside})" : part)
        : null;

    private static string? Made(Recipe recipe, Func<string, string> say)
    {
        if (recipe.Made is null && recipe.Parts.Count == 0)
        {
            return null;
        }

        var parts = recipe.Made ?? string.Join(" + ", recipe.Parts.Select(say));
        return recipe.Scroll is > 0 and var gold ? $"{parts} + rețetă {gold}" : parts;
    }

    public static Config Load(string path)
    {
        var config = JsonSerializer.Deserialize<Config>(File.ReadAllText(path), _json)
            ?? throw new InvalidDataException("config.json e gol.");
        if (config.Heroes.Count == 0)
        {
            throw new InvalidDataException("config.json nu are niciun erou.");
        }

        return config;
    }
}

/// <param name="Next">To the hero after the one that is shown, for the heroes that have no key of their own.</param>
internal sealed record HotkeyNames(string Toggle, string Side, string Size, string Read, string Exit, string? Next = null, string? Previous = null);

/// <summary>An item that has no parts, since it is bought whole, is here for its short name and its picture.</summary>
/// <param name="Short">The name of the item in the little space next to one of its parts.</param>
/// <param name="Icon">How the game calls the item in its files, to find its picture.</param>
/// <param name="Scroll">
/// The gold of the recipe of an item that only the event has, and 0 when it needs none. The items of the game itself have no figure here.
/// </param>
/// <param name="Made">What the item is made of, in words, when its parts are one way of several, or are of a level.</param>
internal sealed record Recipe(string Item, string Short, IReadOnlyList<string> Parts, string? Icon = null, int? Scroll = null, string? Made = null);

/// <param name="Hotkey">None for a hero that is only reached by the keys for the next and the previous one, or chosen by itself.</param>
/// <param name="InGame">How the game writes the name, when it is not the same.</param>
/// <param name="Idea">In a sentence or two, which ability to cast again and again, and what the build is after.</param>
/// <param name="Average">In how many of a hundred runs of 30 minutes or more the hero wins.</param>
/// <param name="WinRates">The same, for the runs that ended with an item.</param>
/// <param name="Hurts">What the hero needs, as the game writes it under a reward that takes it, as in "Strength".</param>
/// <param name="Boots">The boots that the hero ends with whatever their place in the table, when they are chosen and not counted.</param>
internal sealed record Hero(string Name, string Skills, IReadOnlyList<Section> Sections, string? Hotkey = null, string? InGame = null,
    int? Average = null, IReadOnlyDictionary<string, int>? WinRates = null, IReadOnlyList<string>? Hurts = null, string? Idea = null,
    string? Boots = null)
{
    /// <param name="item">As it is read from the screen, maybe with a wrong letter.</param>
    public int? WinRateOf(string item)
    {
        if (WinRates is null)
        {
            return null;
        }

        return WinRates.TryGetValue(item, out var exact)
            ? exact
            : WinRates.Where(rate => ShopMatcher.IsSame(item, rate.Key)).Select(rate => (int?)rate.Value).FirstOrDefault();
    }
}

/// <summary>Each row is a name, a tag and a detail. A tag that starts with + is drawn green, and one with - red.
/// The fourth cell, if there is one, is how the game writes the name, with | between more names.
/// The fifth, for an augment, is what its effect has to be about, as the game writes it, with | between more words.</summary>
internal sealed record Section(string Title, IReadOnlyList<string[]> Rows, string? Order = null);

/// <summary>What the overlay remembers from one run to the next.</summary>
internal sealed record State(string Hero = "", bool OnRight = false, int Size = 1, bool Reads = true)
{
    public static State Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<State>(File.ReadAllText(path)) ?? new State();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new State();
        }
    }

    public void Save(string path)
    {
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(this));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Only the last choice is lost.
        }
    }
}
