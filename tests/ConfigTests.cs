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

    [Fact]
    public void An_antique_is_made_of_its_parts_and_a_recipe()
    {
        var making = _config.MakingOf("Spell Prism")!;

        Assert.Equal([new Piece("Quickening Charm", 1), new Piece("Ultimate Orb", 1)], Assert.Single(making.Ways));
        Assert.Equal(600, making.Scroll);
    }

    [Fact]
    public void A_part_that_only_the_event_has_is_said_with_its_own_parts()
    {
        var part = Assert.Single(_config.EventParts(_config.MakingOf("Spell Prism")!));

        Assert.Equal("Quickening Charm", part);
        Assert.Equal([new Piece("Perseverance", 1)], Assert.Single(_config.MakingOf(part)!.Ways));
        Assert.Empty(_config.EventParts(_config.MakingOf("Watcher's Gaze")!));
    }

    [Fact]
    public void An_antique_that_can_be_made_in_more_ways_says_the_one_from_whole_parts()
    {
        Assert.Equal([new Piece("Kaya", 1), new Piece("Sange", 1), new Piece("Yasha", 1)], Assert.Single(_config.MakingOf("Trident")!.Ways));
    }

    [Fact]
    public void A_part_that_is_needed_twice_is_said_once_with_its_number_in_each_way()
    {
        var ways = _config.MakingOf("Vambrace")!.Ways;

        Assert.Equal([new Piece("Bracer", 2), new Piece("Null Talisman", 2), new Piece("Wraith Band", 2)], ways.Select(Assert.Single));
    }

    [Fact]
    public void An_antique_that_needs_no_recipe_has_none()
    {
        Assert.Equal(0, _config.MakingOf("Force Boots")!.Scroll);
    }

    [Theory]
    [InlineData("Ultimate Orb")]
    [InlineData("Aghanim's Shard")]
    [InlineData("Niciun item")]
    public void An_item_that_is_bought_whole_or_is_not_known_is_made_of_nothing(string item) => Assert.Null(_config.MakingOf(item));

    [Fact]
    public void Every_antique_of_a_table_says_what_it_is_made_of_and_every_part_has_its_picture()
    {
        var antiques = _config.Heroes
            .SelectMany(hero => hero.Sections.Where(section => section.Title == "Antichități"))
            .SelectMany(section => section.Rows.Select(row => row[0]).Concat(OverlayWindow.OnlyInOrder(section)))
            .ToHashSet();

        Assert.DoesNotContain(antiques, antique => _config.MakingOf(antique) is null || _config.Known(antique)!.Scroll is null);
        var parts = antiques
            .Select(antique => _config.MakingOf(antique)!)
            .SelectMany(making => _config.EventParts(making).Select(part => _config.MakingOf(part)!).Prepend(making))
            .SelectMany(making => making.Ways.SelectMany(way => way.Select(piece => piece.Name)))
            .ToHashSet();
        Assert.DoesNotContain(parts, part => _config.Known(part)?.Icon is null);
        Assert.Contains(Config.ScrollIcon, _config.Icons);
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
