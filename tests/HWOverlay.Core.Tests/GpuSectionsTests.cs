using HWOverlay.Core.Settings;
using HWOverlay.Core.Views;
using static HWOverlay.Core.Tests.Build;

namespace HWOverlay.Core.Tests;

/// <summary>A Ryzen with built-in graphics and an RTX 5080: the built-in graphics come first in the library's list.</summary>
public class GpuSectionsTests
{
    private const string RtxId = "/gpu-nvidia/0", RadeonId = "/gpu-amd/0";
    private static readonly DeviceInfo Rtx = new(RtxId, "NVIDIA GeForce RTX 5080", DeviceKind.GpuDiscrete);
    private static readonly DeviceInfo Radeon = new(RadeonId, "AMD Radeon(TM) Graphics", DeviceKind.GpuIntegrated);
    private static readonly AppSettings Settings = AppSettings.Default;

    private static readonly Snapshot Pc = Snap(
        Dev(Cpu, ("CPU Package", Quantity.Temperature, 45), ("CPU Total", Quantity.Load, 7)),
        Dev(Radeon, ("GPU Core", Quantity.Load, 0), ("GPU Core", Quantity.Clock, 600), ("GPU VR SoC", Quantity.Temperature, 41)),
        Dev(Rtx, ("GPU Core", Quantity.Temperature, 28), ("GPU Core", Quantity.Load, 4), ("GPU Core", Quantity.Clock, 645), ("GPU Package", Quantity.Power, 40)));

    private static Category Section(OverlayView view, string id, Snapshot? s = null) => Panel.Find(view, id, s ?? Pc)!;

    [Fact]
    public void Every_card_has_a_section_cards_before_built_in()
    {
        Assert.Equal(["cpu", RtxId, RadeonId, "connector", "board", "fan", "ram", "ssd", "hdd", "net"], Panel.Categories(OverlayView.Minimal, Pc).Select(c => c.Key));
        Category rtx = Section(OverlayView.Minimal, RtxId), radeon = Section(OverlayView.Minimal, RadeonId);
        Assert.Equal(("NVIDIA GeForce RTX 5080", "RTX 5080", RtxId), (rtx.Title, rtx.Label, rtx.Device));
        Assert.Equal(("AMD Radeon(TM) Graphics", "Radeon iGPU", RadeonId), (radeon.Title, radeon.Label, radeon.Device));
    }

    [Theory]
    [InlineData("NVIDIA GeForce RTX 5080", false, "RTX 5080")]
    [InlineData("NVIDIA GeForce GTX 1650", false, "GTX 1650")]
    [InlineData("NVIDIA RTX A4000", false, "RTX A4000")]
    [InlineData("AMD Radeon RX 9070 XT", false, "RX 9070 XT")]
    [InlineData("AMD Radeon Pro W7800", false, "Radeon Pro W7800")]
    [InlineData("Intel(R) Arc(TM) B580 Graphics", false, "Arc B580")]
    [InlineData("AMD Radeon(TM) Graphics", true, "Radeon iGPU")]
    [InlineData("AMD Radeon 780M Graphics", true, "Radeon 780M")]
    [InlineData("AMD Radeon(TM) RX Vega 11 Graphics", true, "RX Vega 11")]
    [InlineData("Intel(R) UHD Graphics 770", true, "UHD 770")]
    [InlineData("Intel(R) Graphics", true, "iGPU")]
    public void Short_name_is_the_model(string name, bool builtIn, string expected)
        => Assert.Equal(expected, KeyMetrics.ShortName(new DeviceInfo("/gpu", name, builtIn ? DeviceKind.GpuIntegrated : DeviceKind.GpuDiscrete)));

    [Fact]
    public void Twin_cards_are_numbered()
    {
        DeviceInfo second = Rtx with { Id = "/gpu-nvidia/1" };
        Snapshot s = Snap(Dev(Rtx, ("GPU Core", Quantity.Load, 4)), Dev(second, ("GPU Core", Quantity.Load, 90)));
        Assert.Equal(
            [("NVIDIA GeForce RTX 5080", "RTX 5080"), ("NVIDIA GeForce RTX 5080 #2", "RTX 5080 #2")],
            Panel.Categories(OverlayView.Cards, s).Where(c => c.Device is not null).Select(c => (c.Title, c.Label)));
    }

    [Fact]
    public void Old_keys_stand_for_cards_not_listed_by_id()
    {
        Assert.Equal(["cpu", RtxId, RadeonId, "ram"], Panel.Rows(OverlayView.Minimal, Settings with { MinimalRows = ["cpu", "gpu", "igpu", "ram"] }, Pc));
        Assert.Equal([RadeonId, "cpu", RtxId], Panel.Rows(OverlayView.Minimal, Settings with { MinimalRows = [RadeonId, "cpu", "gpu", "igpu"] }, Pc));
        Assert.Equal(["cpu"], Panel.Rows(OverlayView.Minimal, Settings with { MinimalRows = ["cpu", "gpu"] }, Snap(Dev(Cpu))));
    }

    [Fact]
    public void Choice_of_the_old_key_applies_to_every_card_until_it_has_its_own()
    {
        AppSettings s = Settings with { MinimalSensors = new() { ["gpu"] = ["temp", "load"] } };
        Assert.Equal(["temp", "load"], Panel.Selected(OverlayView.Minimal, Section(OverlayView.Minimal, RtxId), s, Pc));
        s = s with { MinimalSensors = new() { ["gpu"] = ["temp", "load"], [RtxId] = ["power"] } };
        Assert.Equal(["power"], Panel.Selected(OverlayView.Minimal, Section(OverlayView.Minimal, RtxId), s, Pc));
    }

    [Fact]
    public void Graph_of_the_old_key_applies_to_every_card()
        => Assert.Equal("power", Panel.Graph(Section(OverlayView.Cards, RtxId), Settings with { CardsGraphs = new() { ["gpu"] = "power" } }));

    [Fact]
    public void Card_listed_by_id_is_read()
    {
        DeviceInfo[] all = [Cpu, Radeon, Rtx];
        Assert.Equal([RadeonId], KeyMetrics.RequiredDevices(all, [RadeonId]));
        Assert.Equal([RtxId], KeyMetrics.RequiredDevices(all, ["gpu"]));
        Assert.Equal([RadeonId], KeyMetrics.RequiredDevices(all, ["igpu"]));
    }

    [Fact]
    public void Metrics_belong_to_their_card()
    {
        Assert.Equal((28f, 4f, 645f, 40f), (KeyMetrics.Gpu(Pc, RtxId) is { } m ? (m.Temp, m.Load, m.ClockMHz, m.PowerW) : default));
        Assert.Null(KeyMetrics.Gpu(Pc, RadeonId)!.Temp);
    }

    [Fact]
    public void Minimal_shows_a_row_per_card()
    {
        AppSettings s = Settings with { MinimalRows = ["gpu", "igpu"] };
        Assert.Equal(["RTX 5080: 28°C | 4% | 645 MHz | 40 W", "Radeon iGPU: 0% | 600 MHz"],
            MinimalView.Build(Pc, s).Select(r => $"{r.Label}: {string.Join(" | ", r.Cells.Select(c => c.Text))}"));
        Assert.All(MinimalView.Build(Pc, s), r => Assert.True(r.IsProcessor));
        Assert.True(MinimalView.Build(Pc, s with { MinimalRows = ["cpu"] }).Single().IsProcessor);
        Assert.False(MinimalView.Build(Fixture.Snapshot(), s with { MinimalRows = ["ram"] }).Single().IsProcessor);
    }

    [Fact]
    public void Cards_show_a_card_per_card()
    {
        IReadOnlyList<Card> cards = new CardsView().Build(Pc, Settings with { CardsItems = ["gpu", "igpu"] }, default);
        Assert.Equal(
            [("RTX 5080 temperature, last 60 s", Accent.Teal, "28°C"), ("Radeon iGPU load, last 60 s", Accent.Neutral, "0%")],
            cards.OfType<GraphCard>().Select(c => (c.Title, c.Accent, c.Main.Text)));
    }

    [Fact]
    public void Section_of_a_card_that_is_gone_shows_nothing()
    {
        AppSettings s = Settings with { MinimalRows = ["cpu", "/gpu-nvidia/7"], CardsItems = ["/gpu-nvidia/7"] };
        Assert.Single(MinimalView.Build(Pc, s));
        Assert.Empty(new CardsView().Build(Pc, s, default));
    }

    [Fact]
    public void First_change_in_the_window_writes_cards_by_id()
    {
        AppSettings s = Settings with { MinimalRows = ["cpu", "gpu", "ram"], MinimalSensors = new() { ["gpu"] = ["temp", "load"] } };
        PanelNode power = PanelTree.Build(OverlayView.Minimal, Pc, s).Single(n => n.Group == "cpu").Children.Single(c => c.Item == "load");
        s = PanelTree.Set(OverlayView.Minimal, Pc, s, power, false);
        Assert.Equal(["cpu", RtxId, "ram"], s.MinimalRows);
        Assert.Equal(["temp", "load"], s.MinimalSensors[RtxId]);
        Assert.False(s.MinimalSensors.ContainsKey("gpu"));
    }

    [Fact]
    public void Settings_tree_has_a_section_per_card()
    {
        IReadOnlyList<PanelNode> tree = PanelTree.Build(OverlayView.Cards, Pc, Settings);
        PanelNode rtx = tree.Single(n => n.Group == RtxId), radeon = tree.Single(n => n.Group == RadeonId);
        Assert.Equal(("NVIDIA GeForce RTX 5080", true), (rtx.Text, rtx.Checked));
        Assert.Equal(("AMD Radeon(TM) Graphics", false), (radeon.Text, radeon.Checked));
        Assert.Contains(radeon.Children, c => c.Text == "GPU VR SoC");
        Assert.DoesNotContain(rtx.Children, c => c.Text == "GPU VR SoC");
    }
}
