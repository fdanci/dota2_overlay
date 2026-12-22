namespace Dota2Overlay;

/// <summary>That something cheaper goes into an item of the hero's table.</summary>
/// <param name="Name">The part, as the game writes it.</param>
/// <param name="Steps">What it goes into, one after the other. The last one is in the table.</param>
/// <param name="Short">The short name of the last one.</param>
internal sealed record Use(string Name, IReadOnlyList<string> Steps, string Short);

/// <summary>Finds which items of a hero's table a part goes into, straight or through other items.</summary>
internal static class PartFinder
{
    /// <summary>In the order of the table, so that the first use of a part is the most wanted one.</summary>
    public static IReadOnlyList<Use> Uses(IEnumerable<string> items, IReadOnlyList<Recipe> recipes)
    {
        var uses = new List<Use>();
        foreach (var item in items)
        {
            if (recipes.FirstOrDefault(recipe => recipe.Item == item) is { } recipe)
            {
                Add(recipe, [item], recipe.Short);
            }
        }

        return uses;

        void Add(Recipe recipe, IReadOnlyList<string> steps, string shortName)
        {
            foreach (var part in recipe.Parts)
            {
                uses.Add(new Use(part, steps, shortName));

                // A recipe that is written wrong, and needs itself, must not go on forever.
                if (!steps.Contains(part) && recipes.FirstOrDefault(other => other.Item == part) is { } smaller)
                {
                    Add(smaller, [part, .. steps], shortName);
                }
            }
        }
    }
}
