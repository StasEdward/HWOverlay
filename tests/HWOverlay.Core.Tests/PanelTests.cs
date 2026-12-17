using HWOverlay.Core.Settings;
using HWOverlay.Core.Views;
using static HWOverlay.Core.Tests.Build;

namespace HWOverlay.Core.Tests;

public class PanelTests
{
    private const string Gtx = "/gpu-nvidia/0";
    private const string CoreMax = "/intelcpu/0/temperature/0", HotSpot = "/gpu-nvidia/0/temperature/2", Chipset = "/lpc/it8689e/0/temperature/1";
    private readonly Snapshot _pc = Fixture.Snapshot();
    private static readonly AppSettings Settings = AppSettings.Default;
    private string UhdId => _pc.Devices.Single(d => d.Device.Kind == DeviceKind.GpuIntegrated).Device.Id;

    [Fact]
    public void Gpu_selection_combines_visible_panels_and_includes_graph()
    {
        var gpu = _pc.Devices.Single(d => d.Device.Id == Gtx).Device;
        var settings = Settings with
        {
            MinimalRows = ["gpu"],
            MinimalSensors = new() { ["gpu"] = ["temp"] },
            CardsItems = [Gtx, "connector"],
            CardsSensors = new() { [Gtx] = ["power"] },
            CardsGraphs = new() { [Gtx] = "clock" },
        };
        Assert.Equal(GpuMetrics.Temperature, Panel.RequestedGpu(gpu, settings, true, false));
        Assert.Equal(GpuMetrics.Temperature | GpuMetrics.Power | GpuMetrics.Clock | GpuMetrics.Connector,
            Panel.RequestedGpu(gpu, settings, true, true));
        Assert.Equal(GpuMetrics.None, Panel.RequestedGpu(gpu, settings, false, false));
    }

    [Fact]
    public void Default_cards_skip_clock_but_minimal_requests_it()
    {
        var gpu = _pc.Devices.Single(d => d.Device.Id == Gtx).Device;
        var cards = GpuMetrics.Temperature | GpuMetrics.Load | GpuMetrics.Power | GpuMetrics.Connector;
        Assert.Equal(cards, Panel.RequestedGpu(gpu, Settings, false, true));
        Assert.Equal(cards | GpuMetrics.Clock, Panel.RequestedGpu(gpu, Settings, true, false));
    }

    [Fact]
    public void Custom_sensor_or_graph_requires_full_read_only_for_its_gpu()
    {
        var gpu = _pc.Devices.Single(d => d.Device.Id == Gtx).Device;
        var other = gpu with { Id = "/gpu-nvidia/1" };
        var settings = Settings with
        {
            MinimalSensors = new() { [Gtx] = [HotSpot] },
            CardsGraphs = new() { [Gtx] = HotSpot },
        };
        Assert.True(Panel.RequestedGpu(gpu, settings, true, false).HasFlag(GpuMetrics.AllSensors));
        Assert.True(Panel.RequestedGpu(gpu, settings, false, true).HasFlag(GpuMetrics.AllSensors));
        Assert.False(Panel.RequestedGpu(other, settings, true, true).HasFlag(GpuMetrics.AllSensors));
    }

    private IReadOnlyList<PanelNode> Tree(OverlayView view, AppSettings? s = null) => PanelTree.Build(view, _pc, s ?? Settings);

    private static IEnumerable<PanelNode> Flat(IEnumerable<PanelNode> nodes) => nodes.SelectMany(n => Flat(n.Children).Prepend(n));

    private PanelNode Node(OverlayView view, AppSettings s, string group, string? item)
        => Flat(Tree(view, s)).Single(n => n.Group == group && n.Item == item && n.Device is null);

    private AppSettings Set(AppSettings s, OverlayView view, string group, string? item, bool on) => PanelTree.Set(view, _pc, s, Node(view, s, group, item), on);

    private string[] Minimal(AppSettings s) => [.. MinimalView.Build(_pc, s).Select(r => $"{r.Label}: {string.Join(" | ", r.Cells.Select(c => c.Text))}")];

    // ---- identity

    [Fact]
    public void Sensors_with_the_same_library_id_stay_distinguishable()
    {
        Assert.All(_pc.Devices, d => Assert.Equal(d.Readings.Count, d.Readings.Select(r => r.Id).Distinct().Count()));
        DeviceSnapshot gpu = _pc.Devices.Single(d => d.Device.Kind == DeviceKind.GpuDiscrete);
        Assert.Equal("/gpu-nvidia/0/load/3#GPU Memory", gpu.Readings.Single(r => r.Name == "GPU Memory" && r.Quantity == Quantity.Load).Id);
    }

    // ---- tree

    [Fact]
    public void Minimal_tree_lists_categories_with_key_values_and_sensors()
    {
        IReadOnlyList<PanelNode> tree = Tree(OverlayView.Minimal);
        Assert.Equal(["cpu", Gtx, UhdId, "connector", "board", "fan", "ram", "ssd", "hdd", "net"], tree.Select(n => n.Group));

        PanelNode cpu = tree[0];
        Assert.Equal(("Processor", true), (cpu.Text, cpu.Checked));
        Assert.Equal(["Temperature", "Load", "Clock", "Power"], cpu.Children.Take(4).Select(c => c.Text));
        Assert.All(cpu.Children.Take(4), c => Assert.True(c.Checked));
        PanelNode coreMax = cpu.Children.Single(c => c.Item == CoreMax);
        Assert.Equal(("Core Max", "38°C", false), (coreMax.Text, coreMax.Value, coreMax.Checked));
        Assert.All(tree.Single(n => n.Group == "hdd").Children, c => Assert.False(c.Checked));
    }

    [Fact]
    public void Categories_with_several_devices_are_grouped_by_device()
    {
        PanelNode ssd = Tree(OverlayView.Minimal).Single(n => n.Group == "ssd");
        Assert.Equal(["SanDisk SDSSDA480G (2)", "SanDisk SDSSDA480G (3)", "Samsung SSD 990 PRO 1TB"], ssd.Children.Where(c => c.Device is not null).Select(c => c.Text).Order(StringComparer.Ordinal).OrderBy(t => t.StartsWith("Samsung")));
    }

    [Fact]
    public void Full_tree_lists_every_sensor_checked()
    {
        IEnumerable<PanelNode> leaves = Flat(Tree(OverlayView.Full)).Where(n => n.Item is not null);
        Assert.Equal(_pc.Devices.Sum(d => d.Readings.Count), leaves.Count());
        Assert.All(leaves, n => Assert.True(n.Checked));
    }

    // ---- minimal and cards

    [Fact]
    public void Unchecking_a_value_removes_it_from_the_row()
    {
        AppSettings s = Set(Settings, OverlayView.Minimal, "cpu", "clock", false);
        Assert.Contains("CPU: 38°C | 3% | 17 W", Minimal(s));
        Assert.Contains("GTX 1650: 41°C | 0% | 300 MHz | 8 W", Minimal(s));
        Assert.Contains(CardsItem(Settings), CardsItem(s));   // the other panel keeps its own choice
    }

    private string CardsItem(AppSettings s) => ((GraphCard)new CardsView().Build(_pc, s, default)[0]).Power!.Text;

    [Fact]
    public void Checking_a_sensor_adds_a_line_under_its_category()
    {
        AppSettings s = Set(Settings, OverlayView.Minimal, "cpu", CoreMax, true);
        string[] rows = Minimal(s);
        Assert.Equal("CPU: 38°C | 3% | 5.5 GHz | 17 W", rows[0]);
        Assert.Equal(": 38°C | Core Max", rows[1]);
    }

    [Fact]
    public void Disk_sensors_name_their_disk()
    {
        AppSettings s = Set(Settings, OverlayView.Minimal, "ssd", "/ssd/2/level/20", true);
        Assert.Contains(": 99% | Life, SanDisk SDSSDA480G (2)", Minimal(s));
    }

    [Fact]
    public void Checking_a_sensor_of_a_disabled_category_enables_it_with_that_sensor_only()
    {
        AppSettings s = Set(Settings, OverlayView.Minimal, "board", Chipset, true);
        Assert.Contains("MB: 33°C | Chipset", Minimal(s));
        Assert.Equal(["cpu", Gtx, "connector", "board", "ram", "fan", "ssd"], s.MinimalRows);
    }

    [Fact]
    public void Enabling_the_board_shows_its_temperatures()
    {
        AppSettings s = Set(Settings, OverlayView.Minimal, "board", null, true);
        Assert.Equal(6, MinimalView.Build(_pc, s).SelectMany(r => r.Cells).Count(c => c.Text is "Chipset" or "CPU" or "VRM MOS" or "PCIe x16" or "System #1" or "System #2"));
    }

    [Fact]
    public void Unchecking_the_last_value_disables_the_category_and_enabling_restores_defaults()
    {
        AppSettings s = Set(Settings, OverlayView.Minimal, "ram", "used", false);
        Assert.DoesNotContain("ram", s.MinimalRows);
        s = Set(s, OverlayView.Minimal, "ram", null, true);
        Assert.Contains("RAM: 33.3 / 64 GB", Minimal(s));
    }

    [Fact]
    public void Disabled_category_remembers_its_choice()
    {
        AppSettings s = Set(Settings, OverlayView.Minimal, "cpu", "clock", false);
        s = Set(s, OverlayView.Minimal, "cpu", null, false);
        Assert.DoesNotContain(Minimal(s), r => r.StartsWith("CPU"));
        Assert.Contains("CPU: 38°C | 3% | 17 W", Minimal(Set(s, OverlayView.Minimal, "cpu", null, true)));
    }

    [Fact]
    public void Returning_to_the_default_choice_leaves_no_trace_in_settings()
    {
        AppSettings s = Set(Settings, OverlayView.Minimal, "cpu", "clock", false);
        Assert.Equal(["temp", "load", "power"], s.MinimalSensors["cpu"]);
        Assert.Empty(Set(s, OverlayView.Minimal, "cpu", "clock", true).MinimalSensors);
    }

    [Fact]
    public void Sensor_missing_now_stays_selected()
    {
        AppSettings s = Settings with { MinimalSensors = new() { ["cpu"] = ["temp", "/gone/1"] } };
        PanelNode gone = Node(OverlayView.Minimal, s, "cpu", "/gone/1");
        Assert.Equal(("/gone/1", "no data", true), (gone.Text, gone.Value, gone.Checked));
        Assert.Contains("/gone/1", Set(s, OverlayView.Minimal, "cpu", "load", true).MinimalSensors["cpu"]);
    }

    [Fact]
    public void Toggling_a_device_toggles_all_its_sensors()
    {
        PanelNode disk = Tree(OverlayView.Minimal).Single(n => n.Group == "ssd").Children.First(c => c.Device == "/ssd/2");
        AppSettings s = PanelTree.Set(OverlayView.Minimal, _pc, Settings, disk, true);
        Assert.Equal(disk.Children.Count + 1, s.MinimalSensors["ssd"].Length);
        s = PanelTree.Set(OverlayView.Minimal, _pc, s, disk, false);
        Assert.Empty(s.MinimalSensors);
    }

    [Fact]
    public void Card_shows_extra_sensors_below_the_graph()
    {
        AppSettings s = Set(Settings, OverlayView.Cards, Gtx, HotSpot, true);
        s = Set(s, OverlayView.Cards, Gtx, "clock", true);
        GraphCard gpu = new CardsView().Build(_pc, s, default).OfType<GraphCard>().Single(c => c.Accent == Accent.Teal);
        Assert.Equal(["Clock: 300 MHz", "GPU Hot Spot: 52°C"], gpu.Extra.Select(e => $"{e.Label}: {e.Values[0].Text}"));
        Assert.Empty(new CardsView().Build(_pc, Settings, default).OfType<GraphCard>().First().Extra);
    }

    [Fact]
    public void Card_without_temperature_and_load_becomes_rows()
    {
        AppSettings s = Set(Set(Settings, OverlayView.Cards, "cpu", "temp", false), OverlayView.Cards, "cpu", "load", false);
        IReadOnlyList<Card> cards = new CardsView().Build(_pc, s, default);
        Assert.DoesNotContain(cards.OfType<GraphCard>(), c => c.Accent == Accent.Blue);
        Assert.Contains(cards.OfType<ListCard>().Single().Rows, r => r.Label == "CPU power" && r.Values[0].Text == "17 W");
    }

    [Fact]
    public void List_card_shows_selected_sensors_as_rows()
    {
        AppSettings s = Set(Settings, OverlayView.Cards, "board", Chipset, true);
        Assert.Contains(new CardsView().Build(_pc, s, default).OfType<ListCard>().Single().Rows, r => r.Label == "Chipset" && r.Values[0].Text == "33°C");
    }

    // ---- the graph of the cards

    private AppSettings Graph(AppSettings s, string group, string item)
        => PanelTree.SetGraph(OverlayView.Cards, _pc, s, Node(OverlayView.Cards, s, group, item));

    [Fact]
    public void Marking_a_sensor_checks_it_and_sets_the_graph()
    {
        AppSettings s = Graph(Settings, Gtx, HotSpot);
        Assert.Equal(HotSpot, s.CardsGraphs[Gtx]);
        Assert.Contains(HotSpot, s.CardsSensors[Gtx]);
        PanelNode node = Node(OverlayView.Cards, s, Gtx, HotSpot);
        Assert.True(node.Checked && node.Graph);
    }

    [Fact]
    public void Marking_another_item_moves_the_mark()
    {
        AppSettings s = Graph(Graph(Settings, Gtx, HotSpot), Gtx, "power");
        Assert.Equal("power", s.CardsGraphs[Gtx]);
        PanelNode hotSpot = Node(OverlayView.Cards, s, Gtx, HotSpot);
        Assert.Equal((true, false), (hotSpot.Checked, hotSpot.Graph));
    }

    [Fact]
    public void Marking_the_marked_item_again_clears_it()
    {
        AppSettings s = Graph(Graph(Settings, "cpu", "power"), "cpu", "power");
        Assert.Empty(s.CardsGraphs);
        Assert.True(Node(OverlayView.Cards, s, "cpu", "power").Checked);
    }

    [Fact]
    public void Unchecking_the_marked_item_clears_the_mark()
    {
        AppSettings s = Set(Graph(Settings, Gtx, HotSpot), OverlayView.Cards, Gtx, HotSpot, false);
        Assert.Empty(s.CardsGraphs);
        Assert.False(Node(OverlayView.Cards, s, Gtx, HotSpot).Checked);
    }

    [Fact]
    public void Unchecking_the_device_of_the_marked_sensor_clears_the_mark()
    {
        AppSettings s = Graph(Settings, "disks", "/ssd/2/level/20");
        PanelNode disk = Flat(Tree(OverlayView.Cards, s)).Single(n => n is { Group: "disks", Device: "/ssd/2", Item: null });
        Assert.Empty(PanelTree.Set(OverlayView.Cards, _pc, s, disk, false).CardsGraphs);
    }

    [Fact]
    public void Only_cards_values_and_sensors_are_graphable()
    {
        Assert.DoesNotContain(Flat(Tree(OverlayView.Minimal)), n => n.Graphable);
        Assert.True(Node(OverlayView.Cards, Settings, "cpu", "temp").Graphable);
        Assert.True(Node(OverlayView.Cards, Settings, Gtx, HotSpot).Graphable);
        Assert.False(Node(OverlayView.Cards, Settings, "fan", "all").Graphable);
        Assert.False(Node(OverlayView.Cards, Settings, "ram", "used").Graphable);
        Assert.False(Node(OverlayView.Cards, Settings, "cpu", null).Graphable);
    }

    [Fact]
    public void Hand_marked_item_shows_checked()
    {
        PanelNode node = Node(OverlayView.Cards, Settings with { CardsGraphs = new() { ["gpu"] = HotSpot } }, Gtx, HotSpot);
        Assert.True(node.Checked && node.Graph);
    }

    [Fact]
    public void Reset_clears_the_marks() => Assert.Empty(PanelTree.Reset(OverlayView.Cards, Graph(Settings, "cpu", "power")).CardsGraphs);

    // ---- full

    [Fact]
    public void Full_view_hides_unchecked_sensors_and_devices()
    {
        AppSettings s = Set(Settings, OverlayView.Full, "/intelcpu/0", CoreMax, false);
        Assert.Equal([CoreMax], s.FullHidden);
        s = Set(s, OverlayView.Full, "/gpu-nvidia/0", null, false);
        IEnumerable<FullLine> lines = FullView.Build(_pc, s, 5000, 1, 0).Columns[0];
        Assert.DoesNotContain(lines, l => l.Text is "Core Max" or "NVIDIA GeForce GTX 1650");
        Assert.Contains(lines, l => l.Text == "Core Average");
    }

    [Fact]
    public void Checking_one_sensor_of_a_hidden_device_shows_only_it()
    {
        AppSettings s = Set(Settings, OverlayView.Full, "/ram", null, false);
        Assert.Equal(["/ram"], s.FullHidden);
        s = Set(s, OverlayView.Full, "/ram", "/ram/load/0", true);
        IReadOnlyList<FullLine> lines = FullView.Build(_pc, s, 5000, 1, 0).Columns[0];
        int header = lines.Select((l, i) => (l, i)).Single(x => x.l.Text == "Total Memory").i;
        Assert.Equal("Memory", lines[header + 1].Text);
        Assert.True(lines[header + 2].IsHeader);
        Assert.Empty(Set(s, OverlayView.Full, "/ram", null, true).FullHidden);
    }

    [Fact]
    public void Hiding_the_last_sensor_hides_the_device()
    {
        AppSettings s = Settings;
        foreach (SensorReading r in _pc.Devices.Single(d => d.Device.Id == "/ram").Readings)
            s = Set(s, OverlayView.Full, "/ram", r.Id, false);
        Assert.Equal(["/ram"], s.FullHidden);
    }

    // ---- polling

    [Fact]
    public void Selected_memory_module_sensor_adds_its_device_to_polling()
    {
        DeviceInfo dimm = new("/memory/dimm/0", "DIMM", DeviceKind.Memory);
        DeviceInfo[] all = [Cpu, Ram, dimm, Board];
        Assert.Equal([Ram.Id], KeyMetrics.RequiredDevices(all, ["ram"]));
        Assert.Equal([dimm.Id, Ram.Id], KeyMetrics.RequiredDevices(all, ["ram"], ["/memory/dimm/0/temperature/0"]).Order());
        Assert.Equal([Board.Id], KeyMetrics.RequiredDevices(all, ["board"]));
    }

    [Fact]
    public void Defaults_can_be_restored()
    {
        AppSettings s = Set(Set(Settings, OverlayView.Minimal, "cpu", CoreMax, true), OverlayView.Minimal, "net", null, true);
        s = PanelTree.Reset(OverlayView.Minimal, s);
        Assert.Equal(Settings.MinimalRows, s.MinimalRows);
        Assert.Empty(s.MinimalSensors);
    }

    [Fact]
    public void Catalog_survives_saving()
    {
        string path = Path.Combine(Path.GetTempPath(), $"hwoverlay-{Guid.NewGuid():N}.json");
        try
        {
            Catalog.Save(path, _pc);
            Snapshot loaded = Catalog.Load(path)!;
            Assert.Equal(_pc.Devices.Select(d => d.Device), loaded.Devices.Select(d => d.Device));
            Assert.Equal(_pc.Devices.SelectMany(d => d.Readings), loaded.Devices.SelectMany(d => d.Readings));
            File.WriteAllText(path, "{ nope");
            Assert.Null(Catalog.Load(path));
        }
        finally
        {
            File.Delete(path);
        }
        Assert.Null(Catalog.Load(path));
    }
}
