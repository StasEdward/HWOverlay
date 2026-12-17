using HWOverlay.App.Rendering;
using HWOverlay.Core.Views;
using Vortice.Mathematics;

namespace HWOverlay.App.Tests;

public class ThemeTests
{
    [Fact]
    public void Chosen_colour_goes_to_values_and_labels()
    {
        CardColors c = Theme.Cards("#FFD000");
        Color4 yellow = new(1, 208 / 255f, 0, 1);
        Assert.Equal((yellow, yellow), (c.Of(Severity.Normal), c.Label));
        Assert.Equal(new Color4(1, 208 / 255f, 0, 0.6f), c.Of(Severity.Muted));
    }

    [Fact]
    public void Warnings_keep_their_colours() => Assert.Equal(Theme.Of(Severity.Critical), Theme.Cards("#FFD000").Of(Severity.Critical));

    [Theory]
    [InlineData(null)]
    [InlineData("yellow")]
    public void Without_a_colour_the_cards_look_as_before(string? setting)
    {
        CardColors c = Theme.Cards(setting);
        Assert.Equal((Theme.Text, Theme.Secondary, Theme.Secondary), (c.Of(Severity.Normal), c.Label, c.Of(Severity.Muted)));
    }
}
