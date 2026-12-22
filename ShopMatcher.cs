using System.Windows;

namespace Dota2Overlay;

/// <summary>A piece of text on the screen of the game, and where it is.</summary>
internal sealed record ScreenText(string Text, Rect Place);

/// <summary>A row of the hero's table that the game offers now, with what the game writes under it.</summary>
internal sealed record Offer(string Section, string Name, string Tag, string Detail);

/// <param name="IsOpen">Whether the shop, or a choice between rewards, is on the screen.</param>
internal sealed record ShopView(bool IsOpen, IReadOnlyList<Offer> Offers)
{
    public static ShopView Closed { get; } = new(false, []);
}

/// <summary>Finds the names of a hero's table among the texts read from the screen.</summary>
internal static class ShopMatcher
{
    /// <summary>What is only written while the shop is open, or while a reward is chosen.</summary>
    private static readonly string[] _openSigns = ["REROLLSHOP", "LIMITEDTIMEOFFER", "CHOOSEYOUR", "TAKETHEGOLD"];

    /// <summary>
    /// The names of abilities and items are also written in the tooltips of a fight, but those of souvenirs and "... Augment"
    /// are only where they can be taken.
    /// </summary>
    private const string Souvenirs = "Suveniruri";
    private const string Augment = "AUGMENT";

    private static readonly string[] _rarities = ["COMMON", "UNCOMMON", "RARE", "MYTHICAL", "LEGENDARY", "ANCIENT", "IMMORTAL"];

    public static ShopView Look(IReadOnlyList<ScreenText> texts, Hero hero)
    {
        var names = Names(hero).ToList();
        var offers = texts
            .OrderBy(text => text.Place.X)
            .Select(text => (Text: text, Match: Best(text.Text, names)))
            .Where(found => found.Match is not null)
            .Select(found => ToOffer(found.Match!.Value, Stat(found.Text, texts)))
            .Distinct()
            .ToList();
        var isOpen = offers.Any(offer => offer.Section == Souvenirs)
            || texts.Select(text => Letters(text.Text)).Any(text => IsAugment(text) || _openSigns.Any(text.Contains));
        return isOpen ? new ShopView(true, offers) : ShopView.Closed;
    }

    private static Offer ToOffer((string Section, string[] Row, string Name) match, string? stat) => new(
        match.Section,
        match.Name,
        match.Row.ElementAtOrDefault(1) ?? "",
        stat ?? match.Row.ElementAtOrDefault(2) ?? "");

    /// <summary>The names that are looked for: those of the rows, and those that are only in the order of buying.</summary>
    private static IEnumerable<(string Section, string[] Row, string Name)> Names(Hero hero)
    {
        foreach (var section in hero.Sections)
        {
            foreach (var row in section.Rows)
            {
                foreach (var name in (row.ElementAtOrDefault(3) ?? row[0]).Split('|'))
                {
                    yield return (section.Title, row, name);
                }
            }

            var order = section.Order?.Split('→', StringSplitOptions.TrimEntries) ?? [];
            for (var place = 0; place < order.Length; place++)
            {
                if (section.Rows.All(row => row[0] != order[place]))
                {
                    yield return (section.Title, [order[place], $"+Ordine {place + 1}", ""], order[place]);
                }
            }
        }
    }

    private static (string Section, string[] Row, string Name)? Best(string text, List<(string Section, string[] Row, string Name)> names)
    {
        var read = Letters(text);
        if (IsAugment(read))
        {
            read = read[..^Augment.Length];
        }

        (string, string[], string)? best = null;
        var least = int.MaxValue;
        foreach (var name in names)
        {
            var wanted = Letters(name.Name);
            var mistakes = Mistakes(read, wanted);

            // One wrong letter in five is still the same name. Short names have to be read right.
            if (mistakes <= wanted.Length / 5 && mistakes < least)
            {
                (best, least) = (name, mistakes);
            }
        }

        return best;
    }

    /// <summary>An augment has its effect right under its name, as in "DAMAGE: +250", and its rarity under that.</summary>
    private static string? Stat(ScreenText name, IReadOnlyList<ScreenText> texts)
    {
        var height = name.Place.Height;
        var under = texts
            .Where(text => text.Place.Top > name.Place.Top + (height / 2) && text.Place.Top < name.Place.Bottom + (6 * height))
            .OrderBy(text => text.Place.Top)
            .ToList();
        var effect = under.FirstOrDefault(text =>
            (text.Text.Contains(':') || text.Text.Contains('+'))
            && text.Text.Any(char.IsDigit)
            && Math.Abs(text.Place.Left - name.Place.Left) < 2 * height
            && text.Place.Top < name.Place.Bottom + (2.5 * height));
        if (effect is null)
        {
            return null;
        }

        var rarity = under.FirstOrDefault(text =>
            _rarities.Contains(Letters(text.Text))
            && text.Place.Left > name.Place.Left - height
            && text.Place.Left < name.Place.Left + (16 * height));
        return Sentence(effect.Text) + (rarity is null ? "" : $" · {Sentence(rarity.Text)}");
    }

    /// <summary>As in "PLUNGE AUGMENT", on the card of a reward.</summary>
    private static bool IsAugment(string letters) => letters.Length > Augment.Length && letters.EndsWith(Augment, StringComparison.Ordinal);

    private static string Sentence(string text) => text[..1].ToUpperInvariant() + text[1..].ToLowerInvariant();

    private static string Letters(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToUpperInvariant();

    /// <summary>How many letters have to be changed, added or taken out to go from one word to the other.</summary>
    private static int Mistakes(string from, string to)
    {
        var row = Enumerable.Range(0, to.Length + 1).ToArray();
        for (var i = 1; i <= from.Length; i++)
        {
            var corner = row[0];
            row[0] = i;
            for (var j = 1; j <= to.Length; j++)
            {
                var change = corner + (from[i - 1] == to[j - 1] ? 0 : 1);
                corner = row[j];
                row[j] = Math.Min(change, Math.Min(row[j], row[j - 1]) + 1);
            }
        }

        return row[^1];
    }
}
