using System.IO;
using System.Windows.Input;

namespace Dota2Overlay.Tests;

/// <summary>That the config.json of the repository is one that the overlay can use.</summary>
public class ConfigTests
{
    private static readonly Config _config = Config.Load(Path.Combine(AppContext.BaseDirectory, "config.json"));

    [Fact]
    public void Every_key_can_be_read_and_none_is_given_twice()
    {
        string[] keys =
        [
            .. _config.Heroes.Select(hero => hero.Hotkey),
            _config.Hotkeys.Toggle, _config.Hotkeys.Side, _config.Hotkeys.Size, _config.Hotkeys.Read, _config.Hotkeys.Exit,
        ];

        Assert.Equal(keys.Length, keys.Distinct().Count());
        Assert.All(keys, key => Assert.IsType<KeyGesture>(new KeyGestureConverter().ConvertFromInvariantString(key)));
    }

    [Fact]
    public void Every_hero_has_the_idea_of_the_build_in_a_few_lines() =>
        Assert.All(_config.Heroes, hero => Assert.InRange(hero.Idea?.Length ?? 0, 60, 260));

    [Fact]
    public void Every_hero_has_the_four_tables_with_a_name_and_a_tag_on_each_row()
    {
        Assert.All(_config.Heroes, hero =>
        {
            Assert.Equal(["Suveniruri", "Augmente", "Iteme", "Antichități"], hero.Sections.Select(section => section.Title));
            Assert.All(hero.Sections.SelectMany(section => section.Rows), row => Assert.True(row.Length >= 3 && row[0].Length > 0));
        });
    }

    [Fact]
    public void Every_item_that_is_made_of_parts_and_is_in_a_table_has_its_picture()
    {
        var items = _config.Heroes
            .SelectMany(hero => hero.Sections.Where(section => section.Title is "Iteme" or "Antichități"))
            .SelectMany(section => section.Rows.Select(row => row[0]).Concat(section.Order?.Split('→', StringSplitOptions.TrimEntries) ?? []))
            .ToHashSet();

        Assert.Empty(_config.Recipes.Where(recipe => items.Contains(recipe.Item) && recipe.Icon is null).Select(recipe => recipe.Item));
    }

    [Fact]
    public void No_recipe_needs_itself()
    {
        Assert.All(_config.Recipes, recipe => Assert.DoesNotContain(PartFinder.Uses([recipe.Item], _config.Recipes), use => use.Name == recipe.Item));
    }
}
