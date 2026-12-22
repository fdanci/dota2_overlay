using System.Windows;

namespace Dota2Overlay;

/// <summary>A piece of text on the screen of the game, and where it is.</summary>
internal sealed record ScreenText(string Text, Rect Place);

/// <summary>Something of the hero's table that the game offers now.</summary>
/// <param name="IsGood">Whether to take it, or null when that depends on what the player has or wants.</param>
internal sealed record Offer(string Section, string Name, string Tag, string Detail, bool? IsGood);

/// <param name="IsOpen">Whether the shop, or a choice between rewards, is on the screen.</param>
internal sealed record ShopView(bool IsOpen, IReadOnlyList<Offer> Offers)
{
    public static ShopView Closed { get; } = new(false, []);
}

/// <summary>Finds the names of a hero's table among the texts read from the screen.</summary>
internal static class ShopMatcher
{
    /// <summary>What is only written while the shop is open, or while a reward is chosen.</summary>
    private static readonly string[] _shopSigns = ["REROLLSHOP", "LIMITEDTIMEOFFER"];
    private static readonly string[] _rewardSigns = ["CHOOSEYOUR", "TAKETHEGOLD"];

    /// <summary>
    /// The names of abilities and items are also written in the tooltips of a fight, but those of souvenirs and "... Augment"
    /// are only where they can be taken.
    /// </summary>
    private const string Souvenirs = "Suveniruri";
    private const string Augments = "Augmente";
    private const string Augment = "AUGMENT";

    private static readonly string[] _rarities = ["COMMON", "UNCOMMON", "RARE", "MYTHICAL", "LEGENDARY", "ANCIENT", "IMMORTAL", "ELDRITCH"];

    public static ShopView Look(IReadOnlyList<ScreenText> texts, Hero hero)
    {
        var letters = texts.Select(text => Letters(text.Text)).ToList();
        var isShop = letters.Any(text => _shopSigns.Any(text.Contains));
        var isReward = letters.Any(text => IsAugment(text) || _rewardSigns.Any(text.Contains));

        var names = Names(hero).ToList();
        var found = texts
            .OrderBy(text => text.Place.X)
            .Select(text => (Text: text, Match: Best(text.Text, names)))
            .Where(found => found.Match is not null)
            .Select(found => (found.Text, Match: found.Match!.Value))
            .ToList();
        if (!isShop && !isReward && found.All(name => name.Match.Section != Souvenirs))
        {
            return ShopView.Closed;
        }

        return new ShopView(true, [.. found.Select(name => ToOffer(name.Match, name.Text, texts, isShop)).Distinct()]);
    }

    private static Offer ToOffer((string Section, string[] Row, string Name) match, ScreenText text, IReadOnlyList<ScreenText> texts, bool isShop)
    {
        var tag = match.Row.ElementAtOrDefault(1) ?? "";
        var (effects, rarity) = Under(text, texts);
        var effect = string.Join(", ", effects) + (rarity is null || effects.Count == 0 ? "" : $" · {rarity}");

        // The shop sells no souvenirs: there, the name of one is on an augment that makes it stronger.
        if (match.Section == Souvenirs && (isShop || effects.Count > 0 || rarity is not null || IsAugment(Letters(text.Text))))
        {
            return new Offer("Augmente pentru suveniruri", match.Name, "doar dacă ai suvenirul", effect, null);
        }

        if (match.Section != Augments)
        {
            return new Offer(match.Section, match.Name, tag, match.Row.ElementAtOrDefault(2) ?? "", !tag.StartsWith('-'));
        }

        // The same ability has augments with other effects than the one in the table.
        var wanted = (match.Row.ElementAtOrDefault(4) ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries);
        if (wanted.Length == 0)
        {
            return new Offer(match.Section, match.Name, tag, effect, !tag.StartsWith('-'));
        }

        return effects.Count == 0
            ? new Offer(match.Section, match.Name, "vezi efectul în joc", "", null)
            : effects.Any(line => wanted.Any(word => line.Contains(word, StringComparison.OrdinalIgnoreCase)))
                ? new Offer(match.Section, match.Name, tag, effect, true)
                : new Offer(match.Section, match.Name, "alt efect decât în tabelă", effect, null);
    }

    /// <summary>The names that are looked for: those of the rows, and those that are only in the order of buying.</summary>
    private static IEnumerable<(string Section, string[] Row, string Name)> Names(Hero hero)
    {
        foreach (var section in hero.Sections)
        {
            foreach (var row in section.Rows)
            {
                foreach (var name in (row.ElementAtOrDefault(3) is { Length: > 0 } written ? written : row[0]).Split('|'))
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

    /// <summary>
    /// An augment has its effects right under its name, each on a line, as in "DAMAGE: +250", and its rarity under them.
    /// What is under the rarity is of something else.
    /// </summary>
    private static (IReadOnlyList<string> Effects, string? Rarity) Under(ScreenText name, IReadOnlyList<ScreenText> texts)
    {
        var height = name.Place.Height;
        var under = texts
            .Where(text => text.Place.Top > name.Place.Top + (height / 2)
                && text.Place.Top < name.Place.Bottom + (8 * height)
                && text.Place.Left > name.Place.Left - height
                && text.Place.Left < name.Place.Left + (16 * height))
            .OrderBy(text => text.Place.Top)
            .ToList();
        var rarity = under.FirstOrDefault(text => _rarities.Contains(Letters(text.Text)));
        var bottom = rarity?.Place.Top ?? name.Place.Bottom + (4 * height);

        var effects = new List<string>();
        foreach (var line in under.Where(text => text.Place.Top < bottom && Math.Abs(text.Place.Left - name.Place.Left) < 2 * height))
        {
            var isValue = line.Text.Any(char.IsDigit);
            if (isValue && !line.Text.Contains(':') && effects.Count > 0 && effects[^1].EndsWith(':'))
            {
                // A long name leaves its value on the next line.
                effects[^1] += $" {line.Text}";
            }
            else if (line.Text.Contains(':') || (isValue && line.Text.Contains('+')))
            {
                effects.Add(Sentence(line.Text));
            }
        }

        // The value is sometimes missed by the reader, and then only the name of the effect is known.
        return ([.. effects.Select(effect => effect.TrimEnd(':'))], rarity is null ? null : Sentence(rarity.Text));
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
