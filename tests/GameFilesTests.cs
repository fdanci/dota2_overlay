namespace Dota2Overlay.Tests;

/// <summary>Where the game keeps the picture of an item, and how the config names it.</summary>
public class GameFilesTests
{
    [Theory]
    [InlineData("panorama/images/items", "daedalus_png", "daedalus")]
    [InlineData("panorama/images/items/dark_carnival_game_mode", "vermillion_robe_png", "dark_carnival_game_mode/vermillion_robe")]
    public void A_picture_of_the_event_has_its_folder_before_the_name(string folder, string file, string name) =>
        Assert.Equal(name, GameFiles.IconName(folder, file));

    [Theory]
    [InlineData("panorama/images/items", "daedalus_psd")]
    [InlineData("panorama/images/itemsets", "daedalus_png")]
    [InlineData("panorama/images/spellicons", "daedalus_png")]
    public void Another_file_is_not_a_picture_of_an_item(string folder, string file) =>
        Assert.Null(GameFiles.IconName(folder, file));
}
