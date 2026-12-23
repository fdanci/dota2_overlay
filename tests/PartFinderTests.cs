namespace Dota2Overlay.Tests;

public class PartFinderTests
{
    private static readonly Recipe[] _recipes =
    [
        new("Sabatons", "Sabatons", ["Phase Boots", "Armlet"]),
        new("Armlet", "Armlet", ["Helm of Iron Will", "Gloves of Haste"]),
        new("Phase Boots", "Phase", ["Boots of Speed", "Chainmail"]),
    ];

    [Fact]
    public void A_part_of_a_part_leads_to_the_wanted_item_through_the_one_between()
    {
        var use = Assert.Single(PartFinder.Uses(["Sabatons"], _recipes), use => use.Name == "Gloves of Haste");

        Assert.Equal("Sabatons", use.Target.Item);
        Assert.Contains("Armlet", use.Steps);
    }

    [Fact]
    public void What_is_owned_is_not_asked_for_again_and_neither_are_its_parts()
    {
        var uses = PartFinder.Uses(["Sabatons"], _recipes, part => part == "Armlet");

        Assert.DoesNotContain(uses, use => use.Name is "Armlet" or "Helm of Iron Will" or "Gloves of Haste");
        Assert.Contains(uses, use => use.Name == "Chainmail");
    }

    [Fact]
    public void What_is_not_wanted_has_no_use() => Assert.Empty(PartFinder.Uses(["Satanic"], _recipes));
}
