using System.Windows;

namespace Dota2Overlay.Tests;

/// <summary>Which part of the game is read.</summary>
public class ScreenReaderTests
{
    private static readonly Int32Rect _game = new(100, 50, 3840, 2160);

    [Fact]
    public void A_fight_is_read_in_the_middle_of_the_game() =>
        Assert.Equal(new Int32Rect(100 + 653, 50 + 172, 2534, 1706), ScreenReader.Middle(_game, wide: false));

    [Fact]
    public void An_open_shop_is_read_over_the_whole_width_of_the_game() =>
        Assert.Equal(new Int32Rect(100, 50 + 172, 3840, 1706), ScreenReader.Middle(_game, wide: true));

    [Fact]
    public void A_game_that_is_narrower_than_the_middle_is_read_over_its_whole_width() =>
        Assert.Equal(ScreenReader.Middle(new Int32Rect(0, 0, 1024, 1024), wide: true), ScreenReader.Middle(new Int32Rect(0, 0, 1024, 1024), wide: false));
}
