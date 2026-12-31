namespace Dota2Overlay;

/// <summary>An augment of the hero's table, with what the table says of it.</summary>
/// <param name="When">As the table says it, as in "Devreme".</param>
/// <param name="Effects">What the augment has to be about, as the game writes it, when the table says it.</param>
internal sealed record AugmentChoice(string Name, string When, IReadOnlyList<string> Effects);

/// <summary>A hero's build in short, to see where it goes: what the hero ends with, and which augments come first.</summary>
/// <param name="Final">The items of the full inventory, the most wanted first.</param>
/// <param name="Consumed">What is bought on the way to them and takes no place, since it is used up.</param>
/// <param name="Augments">In the order in which they are worth taking.</param>
internal sealed record Build(IReadOnlyList<string> Final, IReadOnlyList<string> Consumed, IReadOnlyList<AugmentChoice> Augments)
{
    /// <summary>How many items a hero can hold.</summary>
    public const int Slots = 6;

    private const int AugmentsShown = 4;

    /// <summary>
    /// The items are those with the first places in the hero's table. Of two that are made one of the other, only the first
    /// counts, since they are never held together. The boots that are chosen for the hero are always among them: when their
    /// place is too far, they take the last one. Not when the items themselves are chosen by hand: then they are those, as they are.
    /// </summary>
    /// <param name="consumed">The items that are used up when they are bought.</param>
    public static Build Of(Hero hero, IReadOnlyList<Recipe> recipes, IReadOnlyCollection<string> consumed)
    {
        var final = new List<string>();
        var used = new List<string>();
        foreach (var item in ShopMatcher.Places(hero).OrderBy(place => place.Value).Select(place => place.Key))
        {
            if (final.Count == Slots)
            {
                break;
            }

            if (consumed.Contains(item))
            {
                used.Add(item);
            }
            else if (!final.Any(other => GoesInto(item, other, recipes) || GoesInto(other, item, recipes)))
            {
                final.Add(item);
            }
        }

        if (hero.Final is null && hero.Boots is { } boots && !final.Contains(boots))
        {
            final = [.. final.Take(Slots - 1), boots];
        }

        var augments = hero.Sections
            .Where(section => section.Title == ShopMatcher.Augments)
            .SelectMany(section => section.Rows)
            .Where(row => row.ElementAtOrDefault(1)?.StartsWith('-') != true)
            .Take(AugmentsShown)
            .Select(row => new AugmentChoice(
                row[0],
                (row.ElementAtOrDefault(1) ?? "").TrimStart('+'),
                row.ElementAtOrDefault(4)?.Split('|', StringSplitOptions.RemoveEmptyEntries) ?? []))
            .ToList();
        return new Build(final, used, augments);
    }

    private static bool GoesInto(string part, string item, IReadOnlyList<Recipe> recipes) =>
        PartFinder.Uses([item], recipes).Any(use => use.Name == part);
}
