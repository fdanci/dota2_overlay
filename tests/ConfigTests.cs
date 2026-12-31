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
            .. _config.Heroes.Select(hero => hero.Hotkey).OfType<string>(),
            _config.Hotkeys.Toggle, _config.Hotkeys.Side, _config.Hotkeys.Size, _config.Hotkeys.Read, _config.Hotkeys.Exit,
            .. new[] { _config.Hotkeys.Next, _config.Hotkeys.Previous }.OfType<string>(),
        ];

        Assert.Equal(keys.Length, keys.Distinct().Count());
        Assert.All(keys, key => Assert.IsType<KeyGesture>(new KeyGestureConverter().ConvertFromInvariantString(key)));
    }

    [Fact]
    public void A_hero_without_a_key_of_its_own_is_still_read_and_no_name_is_given_twice()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            { "hotkeys": { "toggle": "Ctrl+F6", "side": "Ctrl+F7", "size": "Ctrl+F8", "read": "Ctrl+F9", "exit": "Ctrl+F11" },
              "game": "dota2", "note": "", "recipes": [],
              "heroes": [{ "name": "Someone", "skills": "", "sections": [] }] }
            """);
        try
        {
            var config = Config.Load(path);

            Assert.Null(config.Heroes[0].Hotkey);
            Assert.Null(config.Hotkeys.Next);
        }
        finally
        {
            File.Delete(path);
        }

        Assert.Equal(_config.Heroes.Count, _config.Heroes.Select(hero => hero.Name).Distinct().Count());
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

    [Theory]
    [InlineData("Spell Prism", "Quickening Charm (Perseverance + rețetă 600) + Ultimate Orb + rețetă 600")]
    [InlineData("Timeless Relic", "Fairy's Trinket (Fluffy Hat + Mantle of Intelligence + rețetă 460) + Mystic Staff + rețetă 1000")]
    [InlineData("Treads of Ermacor", "Power Treads + Vambrace (2 × Bracer sau 2 × Null Talisman sau 2 × Wraith Band + rețetă 990) + rețetă 2000")]
    [InlineData("Trident", "Kaya + Sange + Yasha + rețetă 1000")]
    [InlineData("Force Boots", "Boots of Speed + Force Staff + Aether Lens")]
    [InlineData("Devil's Will", "Dagon de nivel 5 + rețetă 1100")]
    public void An_antique_says_what_it_is_made_of_with_the_parts_of_the_event_opened(string antique, string made) =>
        Assert.Equal(made, _config.MadeOf(antique));

    [Theory]
    [InlineData("Ultimate Orb")]
    [InlineData("Aghanim's Shard")]
    [InlineData("Niciun item")]
    public void An_item_that_is_bought_whole_or_is_not_known_is_made_of_nothing(string item) => Assert.Null(_config.MadeOf(item));

    [Fact]
    public void Every_antique_of_a_table_says_what_it_is_made_of()
    {
        var antiques = _config.Heroes
            .SelectMany(hero => hero.Sections.Where(section => section.Title == "Antichități"))
            .SelectMany(section => section.Rows.Select(row => row[0]).Concat(OverlayWindow.OnlyInOrder(section)))
            .ToHashSet();

        Assert.DoesNotContain(antiques, antique => _config.MadeOf(antique) is null || _config.Known(antique)!.Scroll is null);
    }

    [Fact]
    public void An_antique_that_is_only_in_the_order_is_said_once_and_not_those_with_a_row()
    {
        var section = new Section("Antichități", [["Spell Prism", "25%", ""]], "Spell Prism → Paladin Sword → Giant's Ring");

        Assert.Equal(["Paladin Sword", "Giant's Ring"], OverlayWindow.OnlyInOrder(section));
    }

    [Fact]
    public void No_recipe_needs_itself()
    {
        Assert.All(_config.Recipes, recipe => Assert.DoesNotContain(PartFinder.Uses([recipe.Item], _config.Recipes), use => use.Name == recipe.Item));
    }
}
