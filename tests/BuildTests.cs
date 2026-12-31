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

    private static IEnumerable<string> ItemsOf(Hero hero) =>
        hero.Sections.Where(section => section.Title == "Iteme").SelectMany(section => section.Rows).Select(row => row[0]);

    private static bool IsBoots(string item) =>
        PartFinder.Uses([item], _config.Recipes).Any(use => use.Name == "Boots of Speed");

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
    public void The_boots_that_are_chosen_for_the_hero_are_among_the_items_even_from_a_far_place()
    {
        var far = With([], [.. Items(Build.Slots)], [["Boots", "1%", ""]]) with { Boots = "Boots" };
        var near = With([], [["Boots", "+99%", ""], .. Items(Build.Slots)], []) with { Boots = "Boots" };

        var build = Build.Of(far, [], []);

        Assert.Equal(Build.Slots, build.Final.Count);
        Assert.Equal("Boots", build.Final[^1]);
        Assert.Equal("Boots", Assert.Single(Build.Of(near, [], []).Final, item => item == "Boots"));
        Assert.Equal("Boots", Build.Of(near, [], []).Final[0]);
    }

    [Fact]
    public void The_items_that_are_chosen_by_hand_are_the_build_in_their_order_whatever_the_table_says()
    {
        var hero = With([], [["Often", "+90%", ""], ["Seldom", "5%", ""], ["Never", "Târziu", ""]], [["Boots", "50%", ""]])
            with { Boots = "Boots", Final = ["Never", "Seldom", "Elsewhere"] };

        var places = ShopMatcher.Places(hero);

        Assert.Equal(["Never", "Seldom", "Elsewhere", "Often", "Boots"], places.OrderBy(place => place.Value).Select(place => place.Key));
        Assert.Equal([1, 2, 3, 4, 5], places.Values.Order());
        Assert.Equal(["Never", "Seldom", "Elsewhere", "Often", "Boots"], Build.Of(hero, [], []).Final);
    }

    [Fact]
    public void The_boots_do_not_take_a_place_among_six_items_that_are_chosen_by_hand()
    {
        string[] chosen = [.. Items(Build.Slots).Select(row => row[0])];
        var hero = With([], [.. Items(Build.Slots)], [["Boots", "+99%", ""]]) with { Boots = "Boots", Final = chosen };

        Assert.Equal(chosen, Build.Of(hero, [], []).Final);
    }

    [Fact]
    public void The_items_of_Gyrocopter_are_those_chosen_for_it_and_each_has_a_row_of_the_table()
    {
        var hero = _config.Heroes.Single(hero => hero.Name == "Gyrocopter");
        string[] chosen = ["Daedalus", "Black King Bar", "Octarine Core", "Dragon Lance", "Butterfly", "Spell Prism"];

        Assert.Equal(chosen, _config.BuildOf(hero).Final);
        Assert.Equal(chosen, ShopMatcher.Places(hero).OrderBy(place => place.Value).Take(Build.Slots).Select(place => place.Key));
        Assert.All(_config.Heroes.Where(other => other.Final is not null), other =>
            Assert.Subset(other.Sections.SelectMany(section => section.Rows).Select(row => row[0]).ToHashSet(), other.Final!.ToHashSet()));
    }

    [Fact]
    public void A_hero_whose_first_items_have_the_Daedalus_attacks_and_wears_the_Treads_of_Ermacor_and_no_other_boots()
    {
        const string treads = "Treads of Ermacor";
        var attackers = _config.Heroes.Where(hero => ItemsOf(hero).Take(3).Contains("Daedalus")).ToList();

        Assert.Equal(15, attackers.Count);
        Assert.All(attackers, hero =>
        {
            Assert.Equal(treads, hero.Boots);
            if (hero.Final is null)
            {
                Assert.Contains(treads, _config.BuildOf(hero).Final);
            }

            Assert.Equal([treads], hero.Sections.SelectMany(section => section.Rows).Select(row => row[0]).Where(IsBoots));
        });
        Assert.All(_config.Heroes.Except(attackers), hero => Assert.Null(hero.Boots));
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
