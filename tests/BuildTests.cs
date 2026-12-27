using System.IO;

namespace Dota2Overlay.Tests;

/// <summary>What a hero ends with and which augments come first, as the table and the panel show them in short.</summary>
public class BuildTests
{
    private static readonly Config _config = Config.Load(Path.Combine(AppContext.BaseDirectory, "config.json"));

    private static readonly Recipe[] _recipes =
    [
        new("Trident", "Trident", ["Sange and Yasha", "Kaya"]),
        new("Sange and Yasha", "S and Y", ["Sange", "Yasha"]),
    ];

    private static Hero With(string[][] augments, string[][] items, string[][] antiques, string? order = null) => new(
        "Someone",
        "",
        [new Section("Suveniruri", []), new Section("Augmente", augments), new Section("Iteme", items), new Section("Antichități", antiques, order)]);

    [Fact]
    public void The_items_are_those_with_the_first_places_of_the_table_antiques_among_them()
    {
        var hero = _config.Heroes.Single(hero => hero.Name == "Lina");

        var build = _config.BuildOf(hero);

        Assert.Equal(["Octarine Core", "Aghanim's Scepter", "Yasha and Kaya", "Spell Prism", "Treads of Ermacor", "Daedalus"], build.Final);
        Assert.Equal(["Aghanim's Shard"], build.Consumed);
    }

    [Fact]
    public void What_is_used_up_takes_no_place_and_is_named_only_when_it_comes_before_the_last_item()
    {
        var hero = With([], [["One", "+90%", ""], ["Shard", "80%", ""], ["Two", "70%", ""], ["Moon", "5%", ""]], [["Three", "60%", ""]]);

        var build = Build.Of(hero, [], ["Shard", "Moon"]);

        Assert.Equal(["One", "Two", "Three"], build.Final);
        Assert.Equal(["Shard", "Moon"], build.Consumed);
        Assert.Equal(["Shard"], Build.Of(With([], [["Shard", "88%", ""], .. Items(Build.Slots)], [["Moon", "1%", ""]]), [], ["Shard", "Moon"]).Consumed);
    }

    [Fact]
    public void Of_two_items_that_are_made_one_of_the_other_only_the_one_with_the_better_place_counts()
    {
        var smallerFirst = With([], [["Sange and Yasha", "+50%", ""], ["Daedalus", "30%", ""]], [["Trident", "40%", ""]]);
        var largerFirst = With([], [["Sange and Yasha", "20%", ""], ["Daedalus", "30%", ""]], [["Trident", "40%", ""]]);

        Assert.Equal(["Sange and Yasha", "Daedalus"], Build.Of(smallerFirst, _recipes, []).Final);
        Assert.Equal(["Trident", "Daedalus"], Build.Of(largerFirst, _recipes, []).Final);
    }

    [Fact]
    public void The_augments_are_in_the_order_of_the_table_without_those_to_avoid_and_with_the_effect_to_look_for()
    {
        var hero = With(
            [
                ["Bad one", "-Evită", ""],
                ["Torrent damage", "+Oricând", "Cât mai mult", "Torrent", "Damage"],
                ["Tidebringer", "Devreme", "", "", "Damage bonus|Cleave damage"],
                ["Grow", "Târziu", "+25% HP maxim"],
            ],
            [],
            []);

        var augments = Build.Of(hero, [], []).Augments;

        Assert.Equal(["Torrent damage", "Tidebringer", "Grow"], augments.Select(augment => augment.Name));
        Assert.Equal(["Oricând", "Devreme", "Târziu"], augments.Select(augment => augment.When));
        Assert.Equal(["Damage bonus", "Cleave damage"], augments[1].Effects);
        Assert.Empty(augments[2].Effects);
    }

    [Fact]
    public void Every_hero_ends_with_a_full_inventory_of_items_that_have_a_picture_and_has_augments_to_start_with()
    {
        Assert.All(_config.Heroes, hero =>
        {
            var build = _config.BuildOf(hero);

            Assert.Equal(Build.Slots, build.Final.Count);
            Assert.All(build.Final.Concat(build.Consumed), item => Assert.NotNull(_config.Known(item)?.Icon));
            Assert.InRange(build.Augments.Count, 3, 4);
        });
    }

    private static string[][] Items(int count) => [.. Enumerable.Range(1, count).Select(place => new[] { $"Item {place}", $"{90 - place}%", "" })];
}
