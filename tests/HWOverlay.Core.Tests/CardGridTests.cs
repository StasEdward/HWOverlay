namespace HWOverlay.Core.Tests;

public class CardGridTests
{
    private const double Gap = 20;
    private static readonly SizeD[] Cards = [new(600, 308), new(600, 308), new(600, 400)];

    [Theory]
    [InlineData(1, 600, 1056)]
    [InlineData(2, 1220, 728)]
    [InlineData(3, 1840, 400)]
    [InlineData(9, 1840, 400)]
    public void Size_follows_the_columns(int columns, double width, double height)
        => Assert.Equal(new SizeD(width, height), CardGrid.Place(Cards, columns, Gap).Size);

    [Fact]
    public void Cards_go_left_to_right_then_down_aligned_to_the_top_of_their_line()
        => Assert.Equal([new PointD(0, 0), new PointD(620, 0), new PointD(0, 328)], CardGrid.Place(Cards, 2, Gap).At);

    [Fact]
    public void Lines_are_as_tall_as_their_tallest_card()
        => Assert.Equal(new PointD(0, 420), CardGrid.Place([new(600, 100), new(600, 400), new(600, 50)], 2, Gap).At[2]);

    [Fact]
    public void Nothing_to_place_is_empty() => Assert.Equal(new SizeD(0, 0), CardGrid.Place([], 2, Gap).Size);

    [Theory]
    [InlineData(600, 1)]
    [InlineData(300, 1)]
    [InlineData(1240, 2)]
    [InlineData(1900, 3)]
    [InlineData(5000, 3)]
    public void Width_chooses_the_columns(double width, int columns) => Assert.Equal(columns, CardGrid.ColumnsForWidth(width, 600, Gap, 3));

    [Theory]
    [InlineData(2000, 1)]
    [InlineData(740, 2)]
    [InlineData(300, 3)]
    public void Height_chooses_the_columns(double height, int columns) => Assert.Equal(columns, CardGrid.ColumnsForHeight(Cards, height, Gap));
}
