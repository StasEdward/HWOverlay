namespace HWOverlay.Core.Tests;

public class ResizeTests
{
    private static readonly SizeD Base = new(600, 300);
    private static readonly RectD Start = new(100, 100, 600, 300);

    [Theory]
    [InlineData(5, 5, ResizeEdge.Left | ResizeEdge.Top)]
    [InlineData(595, 295, ResizeEdge.Right | ResizeEdge.Bottom)]
    [InlineData(595, 150, ResizeEdge.Right)]
    [InlineData(300, 4, ResizeEdge.Top)]
    [InlineData(300, 150, ResizeEdge.None)]
    public void Edge_is_found_under_the_mouse(double x, double y, ResizeEdge expected)
        => Assert.Equal(expected, Resizing.EdgeAt(x, y, new SizeD(600, 300)));

    [Fact]
    public void Tiny_panel_can_still_be_moved_by_its_middle()
        => Assert.Equal(ResizeEdge.None, Resizing.EdgeAt(30, 10, new SizeD(60, 20)));

    [Fact]
    public void Right_edge_keeps_proportions_and_the_left_top_corner()
        => Assert.Equal(new RectD(100, 100, 900, 450), Resizing.Fit(new RectD(100, 100, 900, 300), ResizeEdge.Right, Base, 0.5, 3));

    [Fact]
    public void Bottom_edge_drives_the_width()
        => Assert.Equal(new RectD(100, 100, 900, 450), Resizing.Fit(new RectD(100, 100, 600, 450), ResizeEdge.Bottom, Base, 0.5, 3));

    [Fact]
    public void Left_top_corner_keeps_the_right_bottom_corner()
    {
        RectD r = Resizing.Fit(new RectD(-200, 50, 900, 350), ResizeEdge.Left | ResizeEdge.Top, Base, 0.5, 3);
        Assert.Equal((900, 450), (r.Width, r.Height));
        Assert.Equal((Start.Right, Start.Bottom), (r.Right, r.Bottom + 0));
    }

    [Theory]
    [InlineData(10, 0.5)]
    [InlineData(99999, 3)]
    public void Scale_stays_within_limits(double width, double scale)
        => Assert.Equal(Base.Width * scale, Resizing.Fit(new RectD(100, 100, width, 300), ResizeEdge.Right, Base, 0.5, 3).Width);
}
