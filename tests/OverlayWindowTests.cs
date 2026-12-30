namespace Dota2Overlay.Tests;

/// <summary>How much room the panel of the shop has, on a screen of 3840 by 2160 at 150%.</summary>
public class OverlayWindowTests
{
    private const double Width = 2560;
    private const double Height = 1440;

    [Fact]
    public void Without_the_edge_of_the_shop_the_panel_is_as_wide_as_it_can_be() =>
        Assert.Equal(422.4, OverlayWindow.PanelWidth(Width, Height, null), 1);

    [Fact]
    public void Next_to_a_shop_of_three_columns_the_panel_is_as_wide_as_it_can_be() =>
        Assert.Equal(422.4, OverlayWindow.PanelWidth(Width, Height, 3082), 1);

    [Fact]
    public void Next_to_a_shop_of_four_columns_the_panel_ends_where_the_shop_does()
    {
        var width = OverlayWindow.PanelWidth(Width, Height, 3370);

        // The shop ends at 2246.7, and the panel is 12 from the edge of the screen.
        Assert.Equal(301.3, width, 1);
        Assert.True(Width - 12 - width >= 3370 * Height / 2160);
    }

    [Fact]
    public void Next_to_a_wider_shop_the_panel_stays_wide_enough_to_be_read() =>
        Assert.Equal(256, OverlayWindow.PanelWidth(Width, Height, 3660), 1);
}
