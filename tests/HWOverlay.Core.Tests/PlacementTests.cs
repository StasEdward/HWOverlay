using HWOverlay.Core.Settings;

namespace HWOverlay.Core.Tests;

public class PlacementTests
{
    private static readonly MonitorArea Primary = new(@"\\.\DISPLAY2", true, new RectD(0, 0, 1920, 1040));
    private static readonly MonitorArea Second = new(@"\\.\DISPLAY1", false, new RectD(1920, 1, 1920, 1080));
    private static readonly SizeD Small = new(400, 120);
    private static readonly SizeD Cards = new(600, 964);
    private static readonly ViewSettings Auto = new(true, null, null, null, 1, 0.82);

    [Fact]
    public void Default_minimal_is_top_right_of_primary()
        => Assert.Equal(new PointD(1920 - 400 - 16, 16), Placement.Resolve(Auto, Small, [Second, Primary], OverlayView.Minimal));

    [Fact]
    public void Default_cards_go_to_second_monitor()
        => Assert.Equal(new PointD(3840 - 600 - 40, 1 + 32), Placement.Resolve(Auto, Cards, [Second, Primary], OverlayView.Cards));

    [Fact]
    public void Cards_without_an_obstacle_stand_at_the_right_edge()
    {
        (PointD at, double scale) = Placement.DefaultCards(Cards, 1, Second.Work, null);
        Assert.Equal((new PointD(3840 - 600 - 40, 33), 1.0), (at, scale));
    }

    [Theory]
    [InlineData(1500, 16, 404, 134)]     // at its default place
    [InlineData(1400, 16, 504, 170)]     // resized with the mouse
    [InlineData(1300, 90, 500, 134)]     // moved a little
    public void Cards_make_room_for_the_minimal_panel_wherever_it_is(double x, double y, double width, double height)
    {
        var minimal = new RectD(x, y, width, height);
        (PointD at, double scale) = Placement.DefaultCards(Cards, 1, Primary.Work, minimal);
        Assert.Equal(minimal.Bottom + 16, at.Y, 0.001);
        Assert.True(at.Y + Cards.Height * scale <= Primary.Work.Bottom);
        Assert.Equal(1920 - 40, at.X + Cards.Width * scale, 0.001);
    }

    [Fact]
    public void Cards_go_left_of_a_minimal_panel_that_leaves_no_room_below()
    {
        var minimal = new RectD(1500, 500, 400, 134);
        (PointD at, double scale) = Placement.DefaultCards(Cards, 1, Primary.Work, minimal);
        Assert.Equal(1500 - 16, at.X + Cards.Width * scale, 0.001);
    }

    [Fact]
    public void Minimal_panel_elsewhere_does_not_matter()
        => Assert.Equal(Placement.DefaultCards(Cards, 1, Primary.Work, null), Placement.DefaultCards(Cards, 1, Primary.Work, new RectD(100, 16, 400, 134)));

    [Theory]
    [InlineData(300, 1045, "\\\\.\\DISPLAY2")]    // dropped on the taskbar
    [InlineData(5000, 500, "\\\\.\\DISPLAY1")]
    [InlineData(500, 500, "\\\\.\\DISPLAY2")]
    public void Nearest_monitor_is_found_for_any_point(double x, double y, string expected)
        => Assert.Equal(expected, Placement.Nearest(new RectD(x - 10, y - 10, 20, 20), [Second, Primary])!.Name);

    [Fact]
    public void Default_full_is_top_left_of_primary()
        => Assert.Equal(new PointD(16, 16), Placement.Resolve(Auto, Small, [Second, Primary], OverlayView.Full));

    [Fact]
    public void Saved_position_is_relative_to_its_monitor()
        => Assert.Equal(new PointD(1920 + 50, 1 + 60), Placement.Resolve(Auto with { Monitor = Second.Name, X = 50, Y = 60 }, Small, [Primary, Second], OverlayView.Minimal));

    [Theory]
    [InlineData(5000, 5000, 1520, 920)]
    [InlineData(-300, -300, 0, 0)]
    public void Saved_position_outside_monitor_is_pulled_inside(double x, double y, double left, double top)
        => Assert.Equal(new PointD(left, top), Placement.Resolve(Auto with { Monitor = Primary.Name, X = x, Y = y }, Small, [Primary], OverlayView.Minimal));

    [Fact]
    public void Too_large_view_sticks_to_the_top_left()
        => Assert.Equal(new PointD(0, 0), Placement.Resolve(Auto, new SizeD(3000, 3000), [Primary], OverlayView.Cards));

    [Fact]
    public void Missing_named_monitor_returns_null()
        => Assert.Null(Placement.Resolve(Auto with { Monitor = @"\\.\DISPLAY9" }, Small, [Primary, Second], OverlayView.Cards));

    [Fact]
    public void No_monitors_returns_null() => Assert.Null(Placement.Resolve(Auto, Small, [], OverlayView.Minimal));

    [Fact]
    public void Turning_on_a_view_whose_monitor_is_gone_returns_it_to_the_default_place()
    {
        ViewSettings lost = Auto with { Enabled = false, Monitor = @"\\.\DISPLAY9", X = 5, Y = 6, Scale = 2 };
        Assert.Equal(Auto with { Scale = 2 }, Placement.TurnOn(lost, [Primary, Second]));
    }

    [Fact]
    public void Turning_on_a_view_keeps_a_valid_place()
    {
        ViewSettings saved = Auto with { Enabled = false, Monitor = Second.Name, X = 5, Y = 6 };
        Assert.Equal(saved with { Enabled = true }, Placement.TurnOn(saved, [Primary, Second]));
    }

    [Fact]
    public void Overlay_is_raised_once_per_foreground_window_and_never_over_a_menu()
    {
        var policy = new RaisePolicy();
        Assert.True(policy.ShouldRaise(1, menuOpen: false));
        Assert.False(policy.ShouldRaise(1, menuOpen: false));
        Assert.False(policy.ShouldRaise(2, menuOpen: true));
        Assert.True(policy.ShouldRaise(2, menuOpen: false));
        Assert.False(policy.ShouldRaise(2, menuOpen: false));
    }
}
