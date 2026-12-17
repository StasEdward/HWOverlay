using HWOverlay.App.Rendering;
using HWOverlay.Core.Views;

namespace HWOverlay.App.Tests;

public class MinimalRendererTests
{
    private static double Width(params MinimalRow[] rows) => new MinimalRenderer().Measure(rows).Width;

    [Fact]
    public void Long_label_widens_the_label_column()
    {
        Cell[] cells = [new("0%")];
        double shortLabel = Width(new MinimalRow("CPU", cells)), longLabel = Width(new MinimalRow("Radeon iGPU", cells));
        Assert.True(longLabel > shortLabel, $"{longLabel} should be wider than {shortLabel}");
    }

    [Fact]
    public void Card_rows_keep_the_processor_columns()
    {
        Cell[] narrow = [new("5°C"), new("1%"), new("6 MHz"), new("1 W")];
        Assert.Equal(Width(new MinimalRow("CPU", narrow, IsProcessor: true)), Width(new MinimalRow("CPU", [new("55°C"), new("10%"), new("600 MHz"), new("10 W")], IsProcessor: true)));
    }
}
