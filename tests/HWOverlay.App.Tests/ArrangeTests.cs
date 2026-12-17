using System.Runtime.InteropServices;
using HWOverlay.App.Windows;
using HWOverlay.App.Rendering;
using HWOverlay.Core.Views;
using HWOverlay.Core;
using HWOverlay.Core.Settings;

namespace HWOverlay.App.Tests;

/// <summary>Runs the whole app on recorded sensors and sends its windows the messages Windows sends while the mouse drags them.</summary>
public sealed class ArrangeTests : IDisposable
{
    private const uint HitTest = 0x84, EnterSizeMove = 0x231, Sizing = 0x214, ExitSizeMove = 0x232;
    private const int EdgeRight = 2, EdgeTopLeft = 4, EdgeBottom = 6, EdgeBottomRight = 8;
    private const int HitRight = 11, HitBottomRight = 17, HitCaption = 2;

    private readonly string _folder = Directory.CreateTempSubdirectory("hwoverlay-app-").FullName;
    private static readonly MonitorArea Screen = new(@"\\.\TEST", true, new RectD(0, 0, 1920, 1040));

    private SettingsStore _store = null!;
    private SlowSource _source = null!;
    private App _app = null!;

    public ArrangeTests() => Start("""{ "scale": 0.6 }""", "{}");

    private void Start(string cards, string full, TimeSpan readTime = default, bool minimal = true)
    {
        string settings = Path.Combine(_folder, "settings.json");
        // No hotkeys: the real overlay may be running.
        File.WriteAllText(settings, $$"""
            { "hotkeys": { "minimal": "", "cards": "", "full": "", "toggleAll": "", "arrange": "", "panels": "", "pageNext": "", "pagePrev": "" },
              "minimal": { "enabled": {{(minimal ? "true" : "false")}} }, "cards": {{cards}}, "full": {{full}} }
            """);
        _store = new SettingsStore(settings);
        _store.Load();
        var loop = new PollLoop(
            () => _source = new SlowSource(new RecordedSource(Path.Combine(AppContext.BaseDirectory, "probe.json")), readTime),
            new Sensors.DiskActivity(),
            new SensorNormalizer(new HashSet<string>()));
        _app = new App(_store, settings, Path.Combine(_folder, "catalog.json"), _folder, new FileLog(Path.Combine(_folder, "log.txt")), loop, () => [Screen]);
        // Every panel that is on must appear.
        Pump(() => Enum.GetValues<OverlayView>().All(v => !IsOn(v) || Window(v).Visible));
    }

    private bool IsOn(OverlayView view) => view switch
    {
        OverlayView.Minimal => _store.Current.Minimal.Enabled,
        OverlayView.Cards => _store.Current.Cards.Enabled,
        _ => _store.Current.Full.Enabled,
    };

    private void Restart(string cards, string full, TimeSpan readTime = default)
    {
        _app.Dispose();
        Start(cards, full, readTime);
    }

    public void Dispose()
    {
        _app.Dispose();
        Assert.False(File.Exists(Path.Combine(_folder, "log.txt")), "the app logged an error");
        Directory.Delete(_folder, true);
    }

    private OverlayWindow Window(OverlayView view) => _app.WindowOf(view);

    private static void Pump(Func<bool> until)
    {
        DateTime end = DateTime.UtcNow.AddSeconds(10);
        while (!until())
        {
            Assert.True(DateTime.UtcNow < end, "timed out");
            while (PeekMessageW(out Native.Msg message, 0, 0, 0, 1))
                Native.DispatchMessageW(message);
            Thread.Sleep(10);
        }
    }

    private static RectD Place(OverlayWindow w)
    {
        Native.GetWindowRect(w.Handle, out Native.Rect r);
        return r.ToRectD();
    }

    /// <summary>What the modal loop of Windows does when an edge is dragged.</summary>
    private static RectD DragEdge(OverlayWindow w, int edge, RectD proposed)
    {
        SendMessageW(w.Handle, EnterSizeMove, 0, 0);
        nint rect = Marshal.AllocHGlobal(Marshal.SizeOf<Native.Rect>());
        Marshal.StructureToPtr(Native.Rect.From(proposed), rect, false);
        Assert.Equal(1, SendMessageW(w.Handle, Sizing, edge, rect));
        RectD allowed = Marshal.PtrToStructure<Native.Rect>(rect).ToRectD();
        Marshal.FreeHGlobal(rect);
        Native.SetWindowPos(w.Handle, 0, (int)allowed.X, (int)allowed.Y, (int)allowed.Width, (int)allowed.Height, Native.SwpNoActivate | 0x4);
        Assert.Equal(allowed, Place(w));
        SendMessageW(w.Handle, ExitSizeMove, 0, 0);
        return allowed;
    }

    [Fact]
    public void Dragging_the_corner_scales_the_panel_and_saves_its_place_and_size()
    {
        _app.Execute("arrange");
        OverlayWindow cards = Window(OverlayView.Cards);
        RectD before = Place(cards);

        DragEdge(cards, EdgeBottomRight, before with { Width = before.Width * 1.25, Height = before.Height * 1.25 });

        RectD after = Place(cards);
        Assert.Equal(before.Width * 1.25, after.Width, 2.0);
        Assert.Equal(before.Height * 1.25, after.Height, 3.0);
        ViewSettings saved = new SettingsStoreReader(Path.Combine(_folder, "settings.json")).Cards;
        Assert.Equal(0.75, saved.Scale, 0.01);
        Assert.NotNull(saved.Monitor);
        Assert.NotNull(saved.X);
        Assert.NotNull(saved.Y);
    }

    [Fact]
    public void Dragging_a_side_puts_the_cards_side_by_side_and_keeps_their_size()
    {
        _app.Execute("arrange");
        OverlayWindow cards = Window(OverlayView.Cards);
        RectD before = Place(cards);

        RectD wide = DragEdge(cards, EdgeRight, before with { Width = before.Width * 2 });

        Assert.Equal(before.Width * 2 + 20 * 0.6, wide.Width, 3.0);
        Assert.True(wide.Height < before.Height, $"{wide.Height} should be lower than {before.Height}");
        Assert.Equal((before.X, before.Y), (wide.X, wide.Y));
        ViewSettings saved = new SettingsStoreReader(Path.Combine(_folder, "settings.json")).Cards;
        Assert.Equal((2, 0.6), (saved.Columns, saved.Scale));

        RectD tall = DragEdge(cards, EdgeBottom, wide with { Height = before.Height });
        Assert.Equal(before.Width, tall.Width, 1.0);
        Assert.Equal(before.Height, tall.Height, 1.0);
        Assert.Equal(1, new SettingsStoreReader(Path.Combine(_folder, "settings.json")).Cards.Columns);
    }

    [Fact]
    public void Saved_columns_lay_the_cards_out_at_start()
    {
        RectD one = Place(Window(OverlayView.Cards));
        Restart("""{ "scale": 0.6, "columns": 3 }""", "{}");
        RectD three = Place(Window(OverlayView.Cards));
        Assert.True(three.Width > one.Width * 2.5 && three.Height < one.Height, $"{three} should be a row, not like {one}");
    }

    [Fact]
    public void Left_top_corner_keeps_the_right_bottom_corner()
    {
        _app.Execute("arrange");
        OverlayWindow cards = Window(OverlayView.Cards);
        RectD before = Place(cards);

        DragEdge(cards, EdgeTopLeft, new RectD(before.X + 60, before.Y + 60, before.Width - 60, before.Height - 60));

        RectD after = Place(cards);
        Assert.True(after.Width < before.Width);
        Assert.Equal(before.Right, after.Right, 2.0);
        Assert.Equal(before.Bottom, after.Bottom, 2.0);
    }

    [Fact]
    public void Panels_are_remembered_separately()
    {
        _app.Execute("arrange");
        OverlayWindow minimal = Window(OverlayView.Minimal);
        RectD before = Place(minimal);
        // Away from the screen edge, where it has room to grow.
        Native.SetWindowPos(minimal.Handle, 0, (int)before.X - 900, (int)before.Y + 100, 0, 0, Native.SwpNoActivate | Native.SwpNoSize | 0x4);
        SendMessageW(minimal.Handle, EnterSizeMove, 0, 0);
        SendMessageW(minimal.Handle, ExitSizeMove, 0, 0);
        Assert.Equal(1, _store.Current.Minimal.Scale);      // moved, not resized
        RectD moved = Place(minimal);
        Assert.Equal(before.X - 900, moved.X);

        DragEdge(minimal, EdgeRight, moved with { Width = moved.Width * 2 });
        Assert.Equal(2, _store.Current.Minimal.Scale, 0.02);
        Assert.Equal(0.6, _store.Current.Cards.Scale);
        Assert.Null(_store.Current.Cards.X);
    }

    private static bool Overlap(RectD a, RectD b) => a.X < b.Right && b.X < a.Right && a.Y < b.Bottom && b.Y < a.Bottom;

    [Fact]
    public void Cards_never_cover_the_minimal_panel_after_it_was_resized()
    {
        Restart("{}", "{}");
        _app.Execute("arrange");
        OverlayWindow minimal = Window(OverlayView.Minimal), cards = Window(OverlayView.Cards);
        Assert.False(Overlap(Place(minimal), Place(cards)));
        RectD before = Place(minimal);
        DragEdge(minimal, 1, before with { X = before.X - 60, Width = before.Width + 60 });
        Assert.True(Place(minimal).Width > before.Width + 40);
        Assert.False(Overlap(Place(minimal), Place(cards)), $"{Place(minimal)} {Place(cards)}");
    }

    [Theory]
    [InlineData(1, 1.4)]
    [InlineData(1.5, 0.8)]
    public void Full_panel_keeps_the_size_it_was_dragged_to(double scale, double factor)
    {
        Restart("""{ "enabled": false }""", $$"""{ "enabled": true, "scale": {{scale.ToString(System.Globalization.CultureInfo.InvariantCulture)}} }""", default);
        Pump(() => Window(OverlayView.Full).Visible);
        _app.Execute("arrange");
        OverlayWindow full = Window(OverlayView.Full);
        RectD before = Place(full);

        RectD dragged = DragEdge(full, EdgeRight, before with { Width = before.Width * factor });

        RectD after = Place(full);
        Assert.Equal(dragged.Width, after.Width, 2.0);
        Assert.Equal(dragged.Height, after.Height, 2.0);
        Assert.Equal(scale * factor, _store.Current.Full.Scale, 0.02);
        Assert.True(after.Right <= Screen.Work.Right && after.Bottom <= Screen.Work.Bottom, $"{after}");
    }

    [Fact]
    public void Minimal_with_every_sensor_stays_on_the_screen()
    {
        var all = new AppSettingsBuilder(_store.Current).WithEverySensor(Catalog());
        _store.Save(all);
        Restart("{}", "{}");
        _store.Save(all);
        _app.Execute("minimal");
        _app.Execute("minimal");
        Pump(() => Window(OverlayView.Minimal).Visible);
        RectD place = Place(Window(OverlayView.Minimal));
        Assert.InRange(place.Height, 500, Screen.Work.Height);
        Assert.True(place.Bottom <= Screen.Work.Bottom);
    }

    private static Snapshot Catalog()
    {
        using var source = new RecordedSource(Path.Combine(AppContext.BaseDirectory, "probe.json"));
        var normalizer = new SensorNormalizer(new HashSet<string>());
        return new Snapshot([.. source.Devices.Select(d => new DeviceSnapshot(d, normalizer.Normalize(d, source.Read(d.Id), true), default, false))], true);
    }

    [Fact]
    public void Settings_window_gets_every_device_even_when_reading_is_slow()
    {
        Restart("{}", "{}", TimeSpan.FromMilliseconds(30));
        // Asked in the middle of a poll for the panels: that poll's snapshot must not become the list.
        _source.Reading.Reset();
        Pump(() => _source.Reading.IsSet);
        _app.Execute("panels");
        string catalog = Path.Combine(_folder, "catalog.json");
        Pump(() => File.Exists(catalog));
        Snapshot sensors = Core.Catalog.Load(catalog)!;
        Assert.Equal(Catalog().Devices.Count, sensors.Devices.Count);
        // Every disk of this PC that answers must have its rates.
        Assert.All(sensors.Devices.Where(d => d.Device.DriveNumber is { } n && new Sensors.DiskActivity().Sample(n) is not null),
            d => Assert.Contains(d.Readings, r => r.Name == "Read Rate"));
    }

    [Fact]
    public void Hidden_start_waits_for_the_first_visible_panel_before_opening_hardware()
    {
        _app.Dispose();
        _source = null!;
        Start("""{ "enabled": false }""", "{}", minimal: false);
        Assert.Null(_source);
        _app.Execute("minimal");
        Pump(() => Window(OverlayView.Minimal).Visible);
        Assert.NotNull(_source);
    }

    [Fact]
    public void Full_labels_survive_value_changes_and_recreating_the_surface()
    {
        using var graphics = new Graphics();
        using var window = new OverlayWindow(graphics);
        byte[] Frame(string name, string value)
        {
            FullPage page = new([[new FullLine(name, new Cell(value), false)]], 0, 1);
            SizeD size = FullRenderer.Measure(page, 1);
            window.Present(size, new PointD(-30000, -30000), p => FullRenderer.Draw(p, page, size, 0.82));
            string path = Path.Combine(_folder, "frame.bmp");
            window.SaveFrame(path);
            return File.ReadAllBytes(path);
        }

        byte[] original = Frame("CPU", "42");
        Assert.False(original.SequenceEqual(Frame("CPU", "43")));
        Assert.True(original.SequenceEqual(Frame("CPU", "42")));
        Assert.False(original.SequenceEqual(Frame("GPU", "42")));
        window.Hide();
        Assert.True(original.SequenceEqual(Frame("CPU", "42")));
    }

    [Fact]
    public void Panel_dropped_on_the_taskbar_stays_on_that_monitor()
    {
        _app.Execute("arrange");
        OverlayWindow minimal = Window(OverlayView.Minimal);
        Native.SetWindowPos(minimal.Handle, 0, 300, 1000, 0, 0, Native.SwpNoActivate | Native.SwpNoSize | 0x4);
        SendMessageW(minimal.Handle, EnterSizeMove, 0, 0);
        SendMessageW(minimal.Handle, ExitSizeMove, 0, 0);
        RectD place = Place(minimal);
        Assert.Equal(300, place.X);
        Assert.Equal(Screen.Work.Bottom, place.Bottom, 1.0);
    }

    [Fact]
    public void Edges_resize_and_the_middle_moves_only_while_arranging()
    {
        OverlayWindow cards = Window(OverlayView.Cards);
        RectD p = Place(cards);
        static nint At(double x, double y) => (nint)(((int)y & 0xFFFF) << 16 | ((int)x & 0xFFFF));
        Assert.NotEqual(HitRight, SendMessageW(cards.Handle, HitTest, 0, At(p.Right - 2, p.Y + p.Height / 2)));

        _app.Execute("arrange");
        Assert.Equal(HitRight, SendMessageW(cards.Handle, HitTest, 0, At(p.Right - 2, p.Y + p.Height / 2)));
        Assert.Equal(HitBottomRight, SendMessageW(cards.Handle, HitTest, 0, At(p.Right - 2, p.Bottom - 2)));
        Assert.Equal(HitCaption, SendMessageW(cards.Handle, HitTest, 0, At(p.X + p.Width / 2, p.Y + p.Height / 2)));

        _app.Execute("arrange");
        Assert.NotEqual(HitRight, SendMessageW(cards.Handle, HitTest, 0, At(p.Right - 2, p.Y + p.Height / 2)));
    }

    private sealed class AppSettingsBuilder(AppSettings settings)
    {
        public AppSettings WithEverySensor(Snapshot s)
        {
            foreach (Core.Views.Category c in Core.Views.Panel.Categories(OverlayView.Minimal, s))
            {
                string[] ids = [.. c.Metrics.Select(m => m.Key), .. Core.Views.Panel.Owned(c.Key, s).Select(x => x.Reading.Id)];
                settings = settings with
                {
                    MinimalRows = [.. settings.MinimalRows.Append(c.Key).Distinct()],
                    MinimalSensors = new(settings.MinimalSensors) { [c.Key] = ids },
                };
            }
            return settings;
        }
    }

    private sealed class SlowSource(ISensorSource inner, TimeSpan readTime) : ISensorSource
    {
        public ManualResetEventSlim Reading { get; } = new();

        public IReadOnlyList<DeviceInfo> Devices => inner.Devices;
        public bool DriverAvailable => inner.DriverAvailable;
        public void Dispose() => inner.Dispose();

        public IReadOnlyList<SensorReading> Read(string deviceId)
        {
            Reading.Set();
            Thread.Sleep(readTime);
            return inner.Read(deviceId);
        }
    }

    /// <summary>Reads the file the way the next start of the app would.</summary>
    private sealed class SettingsStoreReader
    {
        public SettingsStoreReader(string path)
        {
            using var store = new SettingsStore(path);
            store.Load();
            Cards = store.Current.Cards;
        }

        public ViewSettings Cards { get; }
    }

    [DllImport("user32.dll")]
    private static extern nint SendMessageW(nint window, uint message, nint wParam, nint lParam);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PeekMessageW(out Native.Msg message, nint window, uint min, uint max, uint remove);
}
