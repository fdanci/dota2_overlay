using System.IO;
using System.Text.Json;
using System.Windows;

namespace Dota2Overlay.Tests;

/// <summary>
/// On what was read from real shops and choices of rewards, kept as text: each line is a text, its place and its brightness.
/// The win rates of config.json change, so that no test counts on which item is better than another.
/// </summary>
public class ShopTests
{
    private static readonly Config _config = Config.Load(Path.Combine(AppContext.BaseDirectory, "config.json"));

    public static TheoryData<string, string> ShopsAndHeroes()
    {
        var all = new TheoryData<string, string>();
        foreach (var shop in new[] { "shop-a", "shop-b", "shop-c" })
        {
            foreach (var hero in _config.Heroes)
            {
                all.Add(shop, hero.Name);
            }
        }

        return all;
    }

    /// <summary>The marks of the items, which come first, as many as the panel lists under its top.</summary>
    private static List<Mark> Top(ShopView view) =>
        [.. view.Marks.Take(view.Offers.Count(offer => offer.Section.StartsWith("Top", StringComparison.Ordinal)))];

    [Theory]
    [MemberData(nameof(ShopsAndHeroes))]
    public void A_shop_marks_only_the_augments_and_what_is_for_the_first_items_of_the_hero(string shop, string hero)
    {
        var view = Look(shop, hero);

        Assert.True(view.IsOpen);
        var items = Top(view);
        Assert.All(items, mark => Assert.Equal(Verdict.Take, mark.Verdict));
        Assert.All(items, mark => Assert.InRange(mark.Rank!.Value, 1, _config.Top));

        // The rest are the verdicts of the augments, which have no place and no win rate.
        Assert.All(view.Marks.Skip(items.Count), mark => Assert.True(mark is { Rank: null, Into: null, WinRate: null }));
    }

    /// <summary>The shop that was made bigger in the event: it starts and ends closer to the edges than the middle of the game.</summary>
    [Fact]
    public void A_shop_of_four_columns_is_matched_from_the_first_column_to_the_last()
    {
        var view = Look("shop-d", "Snapfire");

        Assert.Equal(1012, view.Gold);
        Assert.Contains(view.Offers, offer => offer is { Name: "1. Blades of Attack", Tag: "→ Daedalus", IsGood: true });
        Assert.Contains(view.Offers, offer => offer is { Name: "2. Blade of Alacrity", Tag: "→ Hydra's Breath", IsGood: true });

        // On the Void Stone of the first column, and the only one of the four with the effect of the table.
        var good = Assert.Single(view.Offers, offer => offer is { Section: "Augmente", IsGood: true });
        Assert.StartsWith("Base damage per shot: +20", good.Detail, StringComparison.Ordinal);
        Assert.Equal(3, view.Offers.Count(offer => offer is { Section: "Augmente", IsGood: null }));

        // That augment, and the one that is sold alone in the last column.
        Assert.Equal([Verdict.Take, Verdict.Maybe], view.Marks.Skip(Top(view).Count).Select(mark => mark.Verdict).Order());
    }

    /// <summary>Each column more moves the edge by half of a column, since the shop stays in the middle of the game.</summary>
    [Theory]
    [InlineData("shop-c", 3077)]
    [InlineData("shop-d", 3370)]
    public void The_shop_ends_at_the_right_of_its_last_column(string shop, double right) =>
        Assert.Equal(right, Look(shop, "Kunkka").Right!.Value, tolerance: 2.0);

    [Fact]
    public void A_choice_of_rewards_has_no_edge_of_a_shop() => Assert.Null(Look("rewards-a", "Kunkka").Right);

    [Theory]
    [InlineData("shop-b", 1713)]
    [InlineData("shop-c", 4583)]
    [InlineData("shop-a", null)]
    public void The_gold_is_the_one_next_to_the_reroll_button(string shop, int? gold) => Assert.Equal(gold, Look(shop, "Kunkka").Gold);

    [Fact]
    public void A_tooltip_over_an_ability_is_not_a_shop() => Assert.All(_config.Heroes, hero => Assert.False(Look("tooltip", hero.Name).IsOpen));

    [Fact]
    public void The_number_of_a_part_is_the_place_of_its_item_among_all_of_the_hero()
    {
        var view = Look("shop-c", "Kunkka");

        Assert.All(view.Marks.Where(mark => mark.Rank is not null).GroupBy(mark => mark.Into), same => Assert.Single(same.Select(mark => mark.Rank).Distinct()));
        Assert.Equal(Top(view).Select(mark => mark.Rank).Order(), Top(view).Select(mark => mark.Rank));
    }

    [Fact]
    public void The_place_of_an_item_follows_the_table_and_not_the_win_rate()
    {
        var places = ShopMatcher.Places(Hero("Lina"));

        // The items and the antiques together, by how often the winning builds have them. Timeless Relic wins most, and has no figure.
        Assert.Equal(1, places["Octarine Core"]);
        Assert.Equal(2, places["Aghanim's Shard"]);
        Assert.Equal(3, places["Aghanim's Scepter"]);
        Assert.Equal(5, places["Spell Prism"]);
        Assert.True(places["Timeless Relic"] > places["Force Boots"]);
        Assert.Equal(Enumerable.Range(1, places.Count), places.Values.Order());
    }

    [Fact]
    public void An_item_without_a_figure_comes_after_those_that_have_one()
    {
        var places = ShopMatcher.Places(Hero("Legion"));

        Assert.True(places["Octarine Core"] > places["Watcher's Gaze"]);
        Assert.True(places["Aghanim's Scepter"] < places["Satanic"]);
    }

    [Fact]
    public void A_part_of_more_items_is_marked_for_the_one_with_the_best_place()
    {
        var hero = new Hero(
            "Someone",
            "",
            [new Section("Suveniruri", []), new Section("Augmente", []), new Section("Iteme", [["Aghanim's Scepter", "10%", ""]]), new Section("Antichități", [["Giant's Ring", "+50%", ""]])],
            WinRates: new Dictionary<string, int> { ["Aghanim's Scepter"] = 70, ["Giant's Ring"] = 50 });

        var view = ShopMatcher.Look(Read("shop-c"), hero, _config.Recipes, _config.Top);

        // The Ogre Axe goes into both, and the Blade of Alacrity only into the Scepter.
        Assert.Contains(view.Marks, mark => mark is { Rank: 1, Into: "G. Ring", WinRate: 50 });
        Assert.Contains(view.Marks, mark => mark is { Rank: 2, Into: "Scepter", WinRate: 70 });
        Assert.Contains(view.Offers, offer => offer.Name == "1. Ogre Axe" && offer.Detail.Contains("și în Aghanim's Scepter"));
    }

    [Fact]
    public void What_is_not_for_the_first_items_has_no_mark()
    {
        // Black King Bar is in no table of Kunkka. The Armlet is for the Sabatons, which are the fifth.
        var view = Look("shop-c", "Kunkka");

        Assert.DoesNotContain(view.Marks, mark => mark.Verdict == Verdict.NotInTable && mark.WinRate is not null);
        Assert.DoesNotContain(view.Offers, offer => offer.Name.Contains("Armlet") || offer.Name.Contains("Gloves of Haste"));
        Assert.Contains(view.Offers, offer => offer.Name == "1. Ogre Axe");
    }

    [Fact]
    public void With_the_first_items_bought_the_next_ones_take_their_turn()
    {
        var has = new Player(null, new HashSet<string> { "Aghanim's Scepter", "Octarine Core", "Ristul's Devotion" });

        var view = Look("shop-c", "Kunkka", has);

        // Now the fourth, the fifth and the sixth count, each with its own number.
        Assert.NotEmpty(Top(view));
        Assert.All(Top(view), mark => Assert.InRange(mark.Rank!.Value, 4, 6));
        Assert.Contains(view.Offers, offer => offer.Name.Contains("Armlet"));
        Assert.DoesNotContain(view.Offers, offer => offer.Name.Contains("Ogre Axe") && offer.Tag.Contains("Scepter"));
    }

    [Fact]
    public void What_the_hero_has_is_left_out_with_its_parts()
    {
        var view = Look("shop-c", "Kunkka", new Player(null, new HashSet<string> { "Ogre Axe", "Armlet of Mordiggian" }));

        Assert.True(view.KnowsItems);
        Assert.DoesNotContain(view.Offers, offer => offer.Name.Contains("Ogre Axe") || offer.Name.Contains("Armlet") || offer.Name.Contains("Helm of Iron Will"));
    }

    [Fact]
    public void What_the_gold_is_not_enough_for_comes_last_and_pale()
    {
        var texts = Read("shop-c").Select(text => text.Text.Contains("4,583") ? text with { Text = "900" } : text).ToList();

        var view = ShopMatcher.Look(texts, Hero("Kunkka"), _config.Recipes, _config.Top);

        Assert.Equal(900, view.Gold);
        var canBuy = Top(view).Select(mark => mark.CanBuy).ToList();
        Assert.Equal(canBuy.OrderDescending(), canBuy);
        Assert.Contains(true, canBuy);
        Assert.Contains(false, canBuy);
        Assert.Contains(view.Offers, offer => offer.Detail.StartsWith("îți lipsesc ", StringComparison.Ordinal));
    }

    [Fact]
    public void An_augment_with_another_effect_than_the_good_one_is_not_a_yes()
    {
        var augments = Augments(Read("shop-b"));

        Assert.DoesNotContain(augments, offer => offer.Name == "Ghostship" && offer.IsGood == true);
        Assert.Equal(2, augments.Count(offer => offer is { Name: "Ghostship", Tag: "alt efect decât în tabelă", IsGood: null }));
        Assert.All(augments.Where(offer => offer.Name == "Ghostship"), offer => Assert.EndsWith("bun e: Width sau Stun duration", offer.Detail));
    }

    [Fact]
    public void An_augment_with_the_good_effect_is_a_yes()
    {
        var augments = Augments(Changed("shop-b", ("COOLDOWN", "WIDTH: +75"), ("DAMAGE", "STUN DURATION: +1.5")));

        Assert.Equal(2, augments.Count(offer => offer is { Name: "Ghostship", Tag: "Mijloc", IsGood: true }));
    }

    [Fact]
    public void The_effect_is_told_by_its_whole_name()
    {
        var augments = Augments(Changed("shop-b", ("GHOSTSHIP", "TIDEBRINGER"), ("COOLDOWN", "CLEAVE RANGE: +125"), ("DAMAGE", "CLEAVE DAMAGE: +30%")));

        Assert.Single(augments, offer => offer is { Name: "Tidebringer", IsGood: true });
        Assert.Single(augments, offer => offer is { Name: "Tidebringer", Tag: "alt efect decât în tabelă" });
    }

    [Fact]
    public void A_letter_that_is_read_wrong_does_not_change_the_effect() =>
        Assert.Contains(Augments(Changed("shop-b", ("COOLDOWN", "WlDTH: +75"))), offer => offer is { Name: "Ghostship", IsGood: true });

    [Fact]
    public void A_souvenir_has_its_place_in_the_table_and_what_is_not_there_has_none()
    {
        var view = Look("rewards-a", "Kunkka");

        Assert.Equal("1. Captain's Wheel", view.Offers[0].Name);
        Assert.Contains("pierzi 6 strength, de care eroul are nevoie", view.Offers[0].Detail);
        Assert.Equal(1, view.Marks[0].Rank);
        Assert.Equal("−6 strength", view.Marks[0].Cost);

        // The same rewards, for a hero whose table has neither souvenir.
        var other = Look("rewards-a", "Lina");
        Assert.DoesNotContain(other.Marks, mark => mark.Verdict == Verdict.Take);
        Assert.All(other.Marks, mark => Assert.Null(mark.Rank));
    }

    [Fact]
    public void The_rewards_are_in_the_order_of_the_table()
    {
        var view = Look("rewards-b", "Crystal Maiden");

        Assert.Equal(["2. Keen Beacon", "6. Stormcrafter's Armor", "Rare Souvenir Augment"], view.Offers.Select(offer => offer.Name));
        Assert.Null(view.Marks[0].Cost);
        Assert.Equal("−30 mana", view.Marks[2].Cost);
    }

    [Fact]
    public void Of_two_rewards_of_a_kind_the_one_that_takes_what_the_hero_needs_comes_second()
    {
        var hurt = Rewards(Changed("rewards-b", ("STORMCRAFTER", "GORGON'S GEM")));
        var spared = Rewards(Changed("rewards-b", ("STORMCRAFTER", "GORGON'S GEM"), ("LOSE 6 STRENGTH", "LOSE 6 AGILITY.")));

        Assert.Equal(["3. Keen Beacon", "2. Gorgon's Gem"], hurt.Take(2));
        Assert.Equal(["2. Gorgon's Gem", "3. Keen Beacon"], spared.Take(2));
    }

    [Fact]
    public void What_a_reward_takes_is_put_together_when_it_is_read_in_two()
    {
        var texts = Read("rewards-b");
        var whole = texts.Single(text => text.Text.StartsWith("LOSE 6%", StringComparison.Ordinal));
        texts.Remove(whole);
        texts.Add(whole with { Text = "LOSE", Place = whole.Place with { Width = 90 } });
        texts.Add(whole with { Text = "6% BASE ATTACK DAMAGE.", Place = new Rect(whole.Place.X + 110, whole.Place.Y + 2, whole.Place.Width - 110, whole.Place.Height) });

        var view = ShopMatcher.Look(texts, Hero("Legion"), _config.Recipes, _config.Top);

        Assert.Contains(view.Marks, mark => mark.Cost == "−6% base attack damage");
    }

    private static Hero Hero(string name) => _config.Heroes.First(hero => hero.Name == name);

    private static ShopView Look(string shop, string hero, Player? player = null) =>
        ShopMatcher.Look(Read(shop), Hero(hero), _config.Recipes, _config.Top, player);

    private static List<Offer> Augments(IReadOnlyList<ScreenText> texts) =>
        [.. ShopMatcher.Look(texts, Hero("Kunkka"), _config.Recipes, _config.Top).Offers.Where(offer => offer.Section == "Augmente")];

    private static List<string> Rewards(IReadOnlyList<ScreenText> texts) =>
        [.. ShopMatcher.Look(texts, Hero("Timbersaw"), _config.Recipes, _config.Top).Offers.Select(offer => offer.Name)];

    /// <summary>The same shop, with other words in the texts that have or start with the given ones.</summary>
    private static List<ScreenText> Changed(string shop, params (string Has, string Becomes)[] changes) =>
    [
        .. Read(shop).Select(text => changes.FirstOrDefault(change => text.Text.Contains(change.Has, StringComparison.Ordinal)) is { Becomes: { } becomes }
            ? text with { Text = becomes }
            : text),
    ];

    private static List<ScreenText> Read(string shop) =>
    [
        .. JsonSerializer.Deserialize<JsonElement[][]>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Shops", $"{shop}.json")))!
            .Select(text => new ScreenText(
                text[0].GetString()!,
                new Rect(text[1].GetInt32(), text[2].GetInt32(), text[3].GetInt32(), text[4].GetInt32()),
                text[5].GetInt32())),
    ];
}
