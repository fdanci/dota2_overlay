namespace Dota2Overlay;

/// <summary>That something cheaper goes into an item of the hero's table.</summary>
/// <param name="Name">The part, as the game writes it.</param>
/// <param name="Steps">What it goes into, one after the other. The last one is in the table.</param>
/// <param name="Target">How the last one is made, with its short name and its picture.</param>
internal sealed record Use(string Name, IReadOnlyList<string> Steps, Recipe Target);

/// <summary>Finds which items of a hero's table a part goes into, straight or through other items.</summary>
internal static class PartFinder
{
    /// <summary>In the order of the table, so that the first use of a part is the most wanted one.</summary>
    /// <param name="isOwned">Says of a part whether the hero has it. Then neither it, nor what it is made of, is needed.</param>
    public static IReadOnlyList<Use> Uses(IEnumerable<string> items, IReadOnlyList<Recipe> recipes, Func<string, bool>? isOwned = null)
    {
        var uses = new List<Use>();
        foreach (var item in items)
        {
            if (recipes.FirstOrDefault(recipe => recipe.Item == item) is { } recipe)
            {
                Add(recipe, [item], recipe);
            }
        }

        return uses;

        void Add(Recipe recipe, IReadOnlyList<string> steps, Recipe target)
        {
            foreach (var part in recipe.Parts.Where(part => isOwned?.Invoke(part) != true))
            {
                uses.Add(new Use(part, steps, target));

                // A recipe that is written wrong, and needs itself, must not go on forever.
                if (!steps.Contains(part) && recipes.FirstOrDefault(other => other.Item == part) is { } smaller)
                {
                    Add(smaller, [part, .. steps], target);
                }
            }
        }
    }
}
