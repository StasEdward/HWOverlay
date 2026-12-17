using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using HWOverlay.App.Rendering;
using HWOverlay.App.Windows;
using HWOverlay.Core;
using HWOverlay.Core.Settings;
using HWOverlay.Core.Views;

namespace HWOverlay.App;

/// <summary>The hidden main window: owns the views, the tray icon and the hotkeys. Everything here runs on the UI thread.</summary>
internal sealed class App : NativeWindow
{
    private const uint SnapshotReady = Native.WmApp + 1, SettingsEdited = Native.WmApp + 2, TrayClicked = Native.WmApp + 3, NoticeReady = Native.WmApp + 4;
    private const nint SessionLock = 7, SessionUnlock = 8, PowerSettingChange = 0x8013;
    private const double Margin = 16;
    private static readonly Guid DisplayState = new("6fe69556-704a-47a0-8f24-c28d936fda47");

    private readonly SettingsStore _store;
    private readonly string _settingsPath, _catalogPath;
    private readonly string? _demoFolder;
    private readonly FileLog _log;
    private readonly PollLoop _loop;
    private bool _pollStarted;
    private readonly Graphics _graphics = new();
    private readonly Dictionary<OverlayView, OverlayWindow> _windows = [];
    private readonly Dictionary<OverlayView, (SizeD Size, double Scale, PointD At, object Content)> _drawn = [];
    private readonly Dictionary<OverlayView, (SizeD Size, Action<Painter> Draw)> _content = [];
    private readonly MinimalRenderer _minimal = new();
    private FullView? _full;
    private readonly CardsView _cards = new();

    /// <summary>The cards last shown, laid out again while a side of the panel is dragged.</summary>
    private IReadOnlyList<Card> _cardsShown = [];
    private readonly RaisePolicy _raise = new();
    private readonly TrayIcon _tray;
    private readonly Hotkeys _hotkeys;
    private readonly uint _taskbarCreated = Native.RegisterWindowMessageW("TaskbarCreated");
    private readonly Queue<string> _notices = new();

    private AppSettings _settings;
    private readonly Func<IReadOnlyList<MonitorArea>> _findMonitors;
    private IReadOnlyList<MonitorArea> _monitors;
    private int _snapshotPending;
    private volatile Answer? _answer;
    private volatile bool _sensorsFailed;
    private Demand? _catalogDemand;
    private Drag? _drag;
    private RectD? _minimalPlace;
    private bool _allHidden, _locked, _displayOff, _arranging;
    private int _page;
    private long? _catalogStarted;

    /// <param name="demoFolder">Set in --demo: the settings window must use the demo's files.</param>
    /// <param name="monitors">Replaces the real monitors in tests.</param>
    public App(SettingsStore store, string settingsPath, string catalogPath, string? demoFolder, FileLog log, PollLoop loop,
        Func<IReadOnlyList<MonitorArea>>? monitors = null) : base(Native.WsExToolWindow)
    {
        _findMonitors = monitors ?? Monitors.All;
        _monitors = _findMonitors();
        (_catalogPath, _demoFolder) = (catalogPath, demoFolder);
        (_store, _settingsPath, _log, _loop, _settings) = (store, settingsPath, log, loop, store.Current);
        foreach (OverlayView view in Enum.GetValues<OverlayView>())
        {
            var window = new OverlayWindow(_graphics);
            window.Caught += () => OnCaught(view);
            window.Constrain = (place, edge) => Constrain(view, place, edge);
            window.Resized += place => OnResized(view, place);
            window.Arranged += (place, resized) => OnArranged(view, place, resized);
            _windows[view] = window;
        }

        // Explorer runs without administrator rights, and Windows drops its messages to us by default.
        Native.ChangeWindowMessageFilterEx(Handle, _taskbarCreated, 1, 0);
        Native.ChangeWindowMessageFilterEx(Handle, TrayClicked, 1, 0);
        _tray = new TrayIcon(Handle, TrayClicked);
        _hotkeys = new Hotkeys(Handle);
        RegisterHotkeys();
        Native.WTSRegisterSessionNotification(Handle, 0);
        Native.RegisterPowerSettingNotification(Handle, DisplayState, 0);

        _store.Changed += _ => Post(SettingsEdited);
        _store.LoadFailed += e => Notify($"settings.json has an error, the previous settings stay in use. {e}");
        _store.Watch();
        _loop.Updated += (s, demand) =>
        {
            _answer = new Answer(s, demand);
            if (Interlocked.Exchange(ref _snapshotPending, 1) == 0 && !Native.PostMessageW(Handle, SnapshotReady, 0, 0))
                Interlocked.Exchange(ref _snapshotPending, 0);
        };
        _loop.Faulted += e => _log.Write("poll", e.ToString());
        _loop.DeviceFailed += (id, e) => _log.Write(id, e.Message);
        _loop.OpenFailed += e =>
        {
            _log.Write("sensors", e.ToString());
            _sensorsFailed = true;
            Notify("Could not open the sensors. See log.txt for details.");
        };
        Configure();
    }

    internal OverlayWindow WindowOf(OverlayView view) => _windows[view];

    private bool Paused => _allHidden || _locked || _displayOff;

    /// <summary>Shows a tray message. Can be called from any thread.</summary>
    public void Notify(string text)
    {
        lock (_notices)
            _notices.Enqueue(text);
        Post(NoticeReady);
    }

    /// <summary>Saves what every visible view shows now and writes where it is.</summary>
    public void SaveFrames(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach ((OverlayView view, OverlayWindow window) in _windows.Where(w => w.Value.Visible))
        {
            window.SaveFrame(Path.Combine(folder, $"{view}.bmp"));
            Native.GetWindowRect(window.Handle, out Native.Rect r);
            File.WriteAllText(Path.Combine(folder, $"{view}.txt"), $"{r.Left},{r.Top} {r.Right - r.Left}x{r.Bottom - r.Top}");
        }
    }

    public override void Dispose()
    {
        _loop.Dispose();
        _store.Dispose();
        _hotkeys.Dispose();
        _tray.Dispose();
        foreach (OverlayWindow window in _windows.Values)
            window.Dispose();
        _graphics.Dispose();
        base.Dispose();
    }

    protected override void OnError(Exception e) => _log.Write("window", e.ToString());

    protected override nint? OnMessage(uint message, nint wParam, nint lParam)
    {
        switch (message)
        {
            case SnapshotReady:
                Interlocked.Exchange(ref _snapshotPending, 0);
                Render();
                ContinueOpeningPanelSettings();
                return 0;
            case SettingsEdited:
                ApplySettings(_store.Current);
                return 0;
            case NoticeReady:
                ShowNotice();
                return 0;
            case TrayClicked:
                if ((uint)(lParam & 0xFFFF) is Native.WmLButtonUp or Native.WmRButtonUp)
                    _tray.OpenMenu(Menu());
                return 0;
            case Native.WmHotKey:
                Execute(_hotkeys.ActionOf(wParam));
                return 0;
            case Native.WmDisplayChange:
            case Native.WmDpiChanged:
            case Native.WmSettingChange:   // the work area changes with the taskbar
                _monitors = _findMonitors();
                Redraw();
                return 0;
            case Native.WmWtsSessionChange:
                if (wParam is SessionLock or SessionUnlock)
                {
                    _locked = wParam == SessionLock;
                    Configure();
                }
                return 0;
            case Native.WmPowerBroadcast:
                if (wParam == PowerSettingChange && Marshal.PtrToStructure<Native.PowerBroadcastSetting>(lParam) is var s && s.Setting == DisplayState)
                {
                    _displayOff = s.Data == 0;
                    Configure();
                }
                return 1;
            case Native.WmClose:
            case Native.WmEndSession when wParam != 0:
                Native.PostQuitMessage(0);
                return 0;
        }
        if (message == _taskbarCreated)
        {
            _tray.Show();
            return 0;
        }
        return null;
    }

    private ViewSettings SettingsOf(OverlayView view) => view switch
    {
        OverlayView.Minimal => _settings.Minimal,
        OverlayView.Cards => _settings.Cards,
        _ => _settings.Full,
    };

    /// <summary>Changes one panel in the settings file and applies the result.</summary>
    private void ChangeView(OverlayView view, Func<ViewSettings, ViewSettings> change) => Change(s => view switch
    {
        OverlayView.Minimal => s with { Minimal = change(s.Minimal) },
        OverlayView.Cards => s with { Cards = change(s.Cards) },
        _ => s with { Full = change(s.Full) },
    });

    private bool IsShown(OverlayView view)
        => !_allHidden && SettingsOf(view).Enabled && Placement.MonitorOf(SettingsOf(view), _monitors, view) is not null;

    private void ApplySettings(AppSettings settings)
    {
        bool hotkeysChanged = !settings.Hotkeys.OrderBy(h => h.Key).SequenceEqual(_settings.Hotkeys.OrderBy(h => h.Key));
        if (settings.MinimalRows != _settings.MinimalRows || settings.MinimalSensors != _settings.MinimalSensors || settings.SensorNames != _settings.SensorNames)
            _minimal.Reset();
        _settings = settings;
        if (hotkeysChanged)
            RegisterHotkeys();
        Configure();
        Redraw();
    }

    private void Change(Func<AppSettings, AppSettings> change)
    {
        try
        {
            _store.Update(change);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _log.Write("settings", e.Message);
            Notify($"Settings were not saved: {e.Message}");
        }
        ApplySettings(_store.Current);
    }

    private void RegisterHotkeys()
    {
        IReadOnlyList<string> failed = _hotkeys.Register(_settings.Hotkeys);
        if (failed.Count > 0)
            Notify($"These hotkeys are taken by another program or written incorrectly: {string.Join(", ", failed)}");
    }

    /// <summary>Tells the poll thread which sensors the visible views need.</summary>
    private void Configure()
    {
        if (_catalogDemand is not null)
        {
            SetDemand(_catalogDemand);
            return;
        }
        var items = new List<string>();
        var sensors = new List<string>();
        foreach (OverlayView view in (OverlayView[])[OverlayView.Minimal, OverlayView.Cards])
        {
            if (!IsShown(view))
                continue;
            string[] rows = Panel.Rows(view, _settings);
            items.AddRange(rows);
            foreach (string row in rows)
            {
                if (Panel.Choices(view, _settings).TryGetValue(row, out string[]? selected))
                    sensors.AddRange(selected.Where(Panel.IsSensor));
                if (view == OverlayView.Cards && _settings.CardsGraphs.TryGetValue(row, out string? graph) && Panel.IsSensor(graph))
                    sensors.Add(graph);
            }
        }
        AppSettings settings = _settings;
        bool minimal = IsShown(OverlayView.Minimal), cards = IsShown(OverlayView.Cards);
        var demand = new Demand(items, IsShown(OverlayView.Full))
        {
            Sensors = sensors,
            Hidden = settings.FullHidden.ToHashSet(),
            GpuSelection = gpu => Panel.RequestedGpu(gpu, settings, minimal, cards),
        };
        SetDemand(Paused ? Demand.Nothing : demand);
    }

    // Opening the hardware loads drivers and libraries even if no sensor is read.
    private void SetDemand(Demand demand)
    {
        _loop.Configure(demand, _settings.Periods);
        if (!_pollStarted && !demand.IsEmpty)
        {
            _loop.Start();
            _pollStarted = true;
        }
    }

    /// <param name="action">Name of a hotkey in the settings.</param>
    public void Execute(string? action)
    {
        switch (action)
        {
            case "minimal":
                Toggle(OverlayView.Minimal);
                break;
            case "cards":
                Toggle(OverlayView.Cards);
                break;
            case "full":
                Toggle(OverlayView.Full);
                break;
            case "toggleAll":
                ToggleAll();
                break;
            case "panels":
                OpenPanelSettings();
                break;
            case "arrange":
                ToggleArranging();
                break;
            case "pageNext" when IsShown(OverlayView.Full):
                _page++;
                Render();
                break;
            case "pagePrev" when IsShown(OverlayView.Full):
                _page--;
                Render();
                break;
        }
    }

    private void Toggle(OverlayView view)
    {
        bool show = !IsShown(view);
        _allHidden = false;
        ChangeView(view, v => show ? Placement.TurnOn(v, _monitors) : v with { Enabled = false });
    }

    private void ToggleAll()
    {
        _allHidden = !_allHidden;
        Configure();
        Redraw();
    }

    private void ToggleArranging()
    {
        _arranging = !_arranging;
        foreach (OverlayWindow window in _windows.Values)
            window.Movable = _arranging;
        Redraw();
        if (_arranging)
            Notify($"Drag a panel by its middle to move it, by an edge or corner to resize it. Finish with {_settings.Hotkeys.GetValueOrDefault("arrange")} or the menu.");
    }

    private void OnCaught(OverlayView view)
    {
        if (!_content.TryGetValue(view, out var content))
            return;
        (int rows, int columns) = view switch
        {
            OverlayView.Full when Placement.MonitorOf(_settings.Full, _monitors, view) is { } monitor => FullGrid(monitor),
            OverlayView.Cards => (0, _settings.Cards.Columns ?? 1),
            _ => (0, 0),
        };
        _drag = new Drag(content.Size, rows, columns, ScaleOf(view));
    }

    private RectD Constrain(OverlayView view, RectD place, ResizeEdge edge)
    {
        if (_drag is null || Placement.Nearest(place, _monitors) is not { } monitor)
            return place;

        double smallest = AppSettings.MinScale * monitor.DpiScale, largest = AppSettings.MaxScale * monitor.DpiScale;
        if (view == OverlayView.Cards && edge is ResizeEdge.Left or ResizeEdge.Right or ResizeEdge.Top or ResizeEdge.Bottom && _cardsShown.Count > 0)
            return LayOutCards(place, edge, monitor);
        SizeD size = _drag.Content;
        if (view != OverlayView.Full)
            largest = Math.Min(largest, FitScale(size, monitor.Work, 0));
        double scale = Resizing.ScaleOf(place, edge, size, smallest, largest);
        if (view == OverlayView.Full && _answer is { } answer)
            size = LayOutFull(answer.Snapshot, monitor, scale, _drag.Rows, _drag.Columns).Size;   // larger text leaves fewer rows
        _drag = _drag with { Scale = scale };
        return Resizing.Anchor(place, edge, new SizeD(size.Width * scale, size.Height * scale));
    }

    /// <summary>
    /// A side of the cards changes how many of them stand side by side: the width or the height of the panel chooses
    /// the columns, and the scale stays unless the cards would no longer fit the screen.
    /// </summary>
    private RectD LayOutCards(RectD place, ResizeEdge edge, MonitorArea monitor)
    {
        double scale = _drag!.Scale;
        IReadOnlyList<Card> cards = _cardsShown;
        int columns = edge is ResizeEdge.Left or ResizeEdge.Right
            ? CardsRenderer.ColumnsForWidth(cards, place.Width / scale)
            : CardsRenderer.ColumnsForHeight(cards, place.Height / scale);
        var (places, size) = CardsRenderer.Layout(cards, columns);
        scale = Math.Max(AppSettings.MinScale * monitor.DpiScale, Math.Min(scale, FitScale(size, monitor.Work, 0)));
        _content[OverlayView.Cards] = (size, DrawCards(cards, places));
        _drag = _drag with { Content = size, Columns = columns, Scale = scale };
        return Resizing.Anchor(place, edge, new SizeD(size.Width * scale, size.Height * scale));
    }

    /// <summary>Shows the panel in the new size while the mouse is held.</summary>
    private void OnResized(OverlayView view, RectD place)
    {
        if (_drag is not null && _content.ContainsKey(view))
            Draw(view, new SizeD(place.Width, place.Height), new PointD(place.X, place.Y), _drag.Scale);
    }

    private static double FitScale(SizeD size, RectD work, double taken) => Math.Min(work.Width / size.Width, (work.Height - taken) / size.Height);

    private void OnArranged(OverlayView view, RectD place, bool resized)
    {
        Drag? drag = _drag;
        _drag = null;
        if (Placement.Nearest(place, _monitors) is not { } monitor)
            return;
        Change(s =>
        {
            ViewSettings Saved(ViewSettings v) => v with
            {
                Monitor = monitor.Name,
                X = place.X - monitor.Work.X,
                Y = place.Y - monitor.Work.Y,
                Scale = resized && drag is not null ? Math.Round(drag.Scale / monitor.DpiScale, 3) : v.Scale,
            };
            return view switch
            {
                OverlayView.Minimal => s with { Minimal = Saved(s.Minimal) },
                OverlayView.Cards when resized && drag is not null && drag.Columns != (s.Cards.Columns ?? 1)
                    => s with { Cards = Saved(s.Cards) with { Columns = drag.Columns } },
                OverlayView.Cards => s with { Cards = Saved(s.Cards) },
                _ when resized && drag is not null => s with { Full = Saved(s.Full), FullRows = drag.Rows, FullColumns = drag.Columns },
                _ => s with { Full = Saved(s.Full) },
            };
        });
    }

    private List<MenuItem> Menu() =>
    [
        new("Minimal", () => Toggle(OverlayView.Minimal), IsShown(OverlayView.Minimal)),
        new("Cards", () => Toggle(OverlayView.Cards), IsShown(OverlayView.Cards)),
        new("Full", () => Toggle(OverlayView.Full), IsShown(OverlayView.Full)),
        MenuItem.Separator,
        new("Customize panels…", OpenPanelSettings),
        new("Move and resize", ToggleArranging, _arranging),
        AutostartItem(),
        new("Open settings file", OpenSettings),
        MenuItem.Separator,
        new("Exit", () => Native.PostQuitMessage(0)),
    ];

    private MenuItem AutostartItem()
    {
        if (!Autostart.IsAvailable)
            return new MenuItem("Start with Windows (only from Program Files)", null);
        bool enabled = Autostart.IsEnabled;
        return new MenuItem("Start with Windows", () =>
        {
            if ((enabled ? Autostart.Disable() : Autostart.Enable()) is { } error)
                Notify($"Could not change starting with Windows: {error}");
        }, enabled);
    }

    /// <summary>The window needs the list of all sensors, so everything is read once before it opens.</summary>
    private void OpenPanelSettings()
    {
        if (_sensorsFailed)
        {
            Notify("The sensors did not open, so there is nothing to customize. See log.txt for details.");
            return;
        }
        _catalogStarted = null;
        _catalogDemand = new Demand([], true);
        Configure();
    }

    private void ContinueOpeningPanelSettings()
    {
        // A snapshot taken for the panels, before the request, does not have all devices.
        if (_catalogDemand is null || _answer is not { } answer || answer.Demand != _catalogDemand)
            return;
        // Other devices can produce several snapshots before the second disk sample.
        _catalogStarted ??= Stopwatch.GetTimestamp();
        bool complete = answer.Snapshot.Devices.Where(d => d.Device.DriveNumber is not null)
            .All(d => d.Readings.Any(r => r.Id.EndsWith("/rate/read", StringComparison.Ordinal)));
        if (!complete && Stopwatch.GetElapsedTime(_catalogStarted.Value) < _settings.Periods.Fast * 2)
            return;
        _catalogDemand = null;
        Configure();
        try
        {
            StartSettingsWindow(answer.Snapshot);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or Win32Exception)
        {
            _log.Write("panels", e.Message);
            Notify($"Could not open the settings window: {e.Message}");
        }
    }

    private void StartSettingsWindow(Snapshot sensors)
    {
        Catalog.Save(_catalogPath, sensors);
        if (_store is { IsBroken: true, HasWorkingSettings: true })
        {
            // The window reads the file, so it must hold the settings that work now.
            Change(s => s);
            Notify("settings.json had an error. The last working settings were written, and your version was kept as settings.json.bad.");
        }

        string exe = Path.Combine(AppContext.BaseDirectory, "HWOverlay.Settings.exe");
        if (!File.Exists(exe))
            Notify("HWOverlay.Settings.exe was not found.");
        else if (_demoFolder is not null)
            Process.Start(exe, [_demoFolder]).Dispose();
        else
            OpenWithExplorer(exe);   // without administrator rights
    }

    private static void OpenWithExplorer(string path)
        => Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), $"\"{path}\"")?.Dispose();

    /// <summary>Explorer opens the file, so the editor does not inherit administrator rights.</summary>
    private void OpenSettings() => OpenWithExplorer(_settingsPath);

    private void ShowNotice()
    {
        string? text;
        lock (_notices)
            _notices.TryDequeue(out text);
        if (text is not null)
            _tray.Notify(text);
    }

    private void Redraw()
    {
        _drawn.Clear();
        Render();
    }

    private void Render()
    {
        if (_answer is not { } answer)
            return;

        RenderMinimal(answer.Snapshot);
        RenderCards(answer.Snapshot);
        RenderFull(answer.Snapshot);
        if (_raise.ShouldRaise(Native.GetForegroundWindow(), IsMenuOpen()))
        {
            foreach (OverlayWindow window in _windows.Values.Where(w => w.Visible))
                window.KeepOnTop();
        }
    }

    private static bool IsMenuOpen()
    {
        const uint inMenu = 0x4, inSystemMenu = 0x8, inPopupMenu = 0x10;
        var info = new Native.GuiThreadInfo { Size = (uint)Marshal.SizeOf<Native.GuiThreadInfo>() };
        return Native.GetGUIThreadInfo(0, ref info) && (info.Flags & (inMenu | inSystemMenu | inPopupMenu)) != 0;
    }

    private void RenderMinimal(Snapshot snapshot)
    {
        IReadOnlyList<MinimalRow> rows = IsShown(OverlayView.Minimal) ? MinimalView.Build(snapshot, _settings) : [];
        if (rows.Count == 0)
        {
            Hide(OverlayView.Minimal);
            _minimalPlace = null;
            return;
        }

        // Too many rows: first smaller text, then fewer rows.
        const double smallestShare = 0.6;
        RectD work = Placement.MonitorOf(_settings.Minimal, _monitors, OverlayView.Minimal)!.Work;
        double wanted = ScaleOf(OverlayView.Minimal);
        rows = MinimalView.Cap(rows, MinimalRenderer.RowsIn((work.Height - Margin * 2) / (wanted * smallestShare)));
        SizeD size = _minimal.Measure(rows);
        double scale = Math.Min(wanted, FitScale(size, work, _settings.Minimal.X is null ? Margin * 2 : 0));
        var pixels = new SizeD(size.Width * scale, size.Height * scale);
        if (Placement.Resolve(_settings.Minimal, pixels, _monitors, OverlayView.Minimal) is not { } at)
            return;

        if (!_windows[OverlayView.Minimal].Dragging)
            _minimalPlace = new RectD(at.X, at.Y, pixels.Width, pixels.Height);
        Present(OverlayView.Minimal, size, scale, at, rows, p => MinimalRenderer.Draw(p, rows, size, _settings.Minimal.Opacity));
    }

    private void RenderCards(Snapshot snapshot)
    {
        IReadOnlyList<Card> cards = IsShown(OverlayView.Cards) ? _cards.Build(snapshot, _settings, DateTimeOffset.UtcNow) : [];
        if (cards.Count == 0)
        {
            Hide(OverlayView.Cards);
            return;
        }
        _cardsShown = cards;
        int columns = _settings.Cards.Columns ?? 1;
        RectD work = Placement.MonitorOf(_settings.Cards, _monitors, OverlayView.Cards)!.Work;
        var (places, size) = CardsRenderer.Layout(cards, columns);
        double scale = Math.Min(ScaleOf(OverlayView.Cards), FitScale(size, work, 0));
        PointD at;
        if (_settings.Cards is { X: null, Y: null })
            (at, scale) = Placement.DefaultCards(size, scale, work, _minimalPlace);
        else
            at = Placement.Resolve(_settings.Cards, new SizeD(size.Width * scale, size.Height * scale), _monitors, OverlayView.Cards)!.Value;
        Present(OverlayView.Cards, size, scale, at, cards, DrawCards(cards, places));
    }

    private Action<Painter> DrawCards(IReadOnlyList<Card> cards, IReadOnlyList<PointD> places)
    {
        (double opacity, CardColors colors) = (_settings.Cards.Opacity, Theme.Cards(_settings.Cards.TextColor));
        return p => CardsRenderer.Draw(p, cards, places, opacity, colors);
    }

    private void RenderFull(Snapshot snapshot)
    {
        if (!IsShown(OverlayView.Full))
        {
            Hide(OverlayView.Full);
            return;
        }
        if (_windows[OverlayView.Full].Dragging)
            return;
        double scale = ScaleOf(OverlayView.Full);
        MonitorArea monitor = Placement.MonitorOf(_settings.Full, _monitors, OverlayView.Full)!;
        (int rows, int columns) = FullGrid(monitor);
        (SizeD size, FullPage page) = LayOutFull(snapshot, monitor, scale, rows, columns);
        if (Placement.Resolve(_settings.Full, new SizeD(size.Width * scale, size.Height * scale), _monitors, OverlayView.Full) is { } at)
            Present(OverlayView.Full, size, scale, at, page, _content[OverlayView.Full].Draw);
    }

    /// <summary>Rows and columns of the full view: kept from the last resizing with the mouse, otherwise as many as the screen holds.</summary>
    private (int Rows, int Columns) FullGrid(MonitorArea monitor)
        => _settings is { FullRows: { } rows, FullColumns: { } columns }
            ? (rows, columns)
            : FullRenderer.Grid(monitor.Work, Math.Max(monitor.DpiScale, ScaleOf(OverlayView.Full)));

    /// <summary>Prepares the content for a scale. Never larger than the screen: what does not fit goes to further pages.</summary>
    private (SizeD Size, FullPage Page) LayOutFull(Snapshot snapshot, MonitorArea monitor, double scale, int rows, int columns)
    {
        (int mostRows, int mostColumns) = FullRenderer.Grid(monitor.Work, scale);
        rows = Math.Min(rows, mostRows);
        FullPage page = (_full ??= new FullView()).Update(snapshot, _settings, rows, Math.Min(columns, mostColumns), _page);
        _page = page.Page;
        SizeD size = FullRenderer.Measure(page, rows);
        _content[OverlayView.Full] = (size, p => FullRenderer.Draw(p, page, size, _settings.Full.Opacity));
        return (size, page);
    }

    private double ScaleOf(OverlayView view)
        => SettingsOf(view).Scale * (Placement.MonitorOf(SettingsOf(view), _monitors, view)?.DpiScale ?? 1);

    private void Present(OverlayView view, SizeD size, double scale, PointD at, object key, Action<Painter> draw)
    {
        OverlayWindow window = _windows[view];
        if (window.Dragging || (window.Visible && _drawn.TryGetValue(view, out var last)
            && last.Size == size && last.At == at && last.Scale == scale && FrameComparison.Same(last.Content, key)))
            return;

        _content[view] = (size, draw);
        Draw(view, new SizeD(size.Width * scale, size.Height * scale), at, scale);
        _drawn[view] = (size, scale, at, key);
    }

    private void Draw(OverlayView view, SizeD pixels, PointD at, double scale)
    {
        _drawn.Remove(view);
        (SizeD size, Action<Painter> draw) = _content[view];
        _windows[view].Present(pixels, at, p =>
        {
            p.Scale(scale);
            // The mouse only catches what is not fully transparent, so the gaps and round corners are filled too.
            if (_arranging)
                p.FillRounded(0, 0, (float)size.Width, (float)size.Height, 0, Theme.ArrangeFill);
            draw(p);
            if (_arranging)
                DrawFrame(p, size, (float)scale);
        });
    }

    private static void DrawFrame(Painter p, SizeD size, float scale)
    {
        float line = 2 / scale, corner = 12 / scale, width = (float)size.Width, height = (float)size.Height;
        p.Outline(line / 2, line / 2, width - line, height - line, Theme.Highlight, line);
        foreach ((float x, float y) in ((float, float)[])[(0, 0), (width - corner, 0), (0, height - corner), (width - corner, height - corner)])
            p.FillRounded(x, y, corner, corner, 0, Theme.Highlight);
    }

    private void Hide(OverlayView view)
    {
        _windows[view].Hide();
        _drawn.Remove(view);
        _content.Remove(view);
        if (view == OverlayView.Full)
            _full = null;
        if (view == OverlayView.Cards)
            _cardsShown = [];
    }

    private void Post(uint message) => Native.PostMessageW(Handle, message, 0, 0);

    /// <summary>Sensor values and the demand they were read for.</summary>
    private sealed record Answer(Snapshot Snapshot, Demand Demand);

    /// <summary>A panel held by the mouse.</summary>
    /// <param name="Content">Size at scale 1 when it was caught.</param>
    private sealed record Drag(SizeD Content, int Rows, int Columns, double Scale);
}
