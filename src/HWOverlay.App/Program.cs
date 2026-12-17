using HWOverlay.App;
using HWOverlay.App.Windows;
using HWOverlay.Core;
using HWOverlay.Core.Settings;
using HWOverlay.Sensors;

// --autostart on|off: used by the installer; switches the logon task and quits.
if (args is ["--autostart", var autostart])
    return (autostart == "on" ? Autostart.Enable() : Autostart.Disable()) is null ? 0 : 1;

// --demo <probe.json> [seconds [folder [action...]]]: recorded sensors, own settings folder, no administrator rights.
// Runs the actions, named like the hotkeys; after the given time saves its frames to the folder and quits.
string? demo = args is ["--demo", var recorded, ..] ? recorded : null;

using var mutex = new Mutex(true, demo is null ? @"Local\HWOverlay" : @"Local\HWOverlay-demo", out bool first);
if (!first)
    return 0;

const nint perMonitorV2 = -4;
Native.SetProcessDpiAwarenessContext(perMonitorV2);

string roaming, local;
if (demo is null)
{
    roaming = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HWOverlay");
    local = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HWOverlay");
}
else
{
    roaming = local = Path.Combine(Path.GetTempPath(), "HWOverlay-demo");
}

var log = new FileLog(Path.Combine(local, "log.txt"));
AppDomain.CurrentDomain.UnhandledException += (_, e) => log.Write("crash", e.ExceptionObject.ToString() ?? "");

string settingsPath = Path.Combine(roaming, "settings.json");
var store = new SettingsStore(settingsPath);
string? settingsError = null;
store.LoadFailed += message =>
{
    settingsError = message;
    log.Write("settings", message);
};
store.Load();

var state = new AppState(Path.Combine(local, "state.json"));
var normalizer = new SensorNormalizer(state.SeenFans);
normalizer.FanFirstSeen += _ =>
{
    try
    {
        state.Save();
    }
    catch (Exception e) when (e is IOException or UnauthorizedAccessException)
    {
        log.Write("state", e.Message);
    }
};

App? app = null;
var loop = new PollLoop(
    () =>
    {
        ISensorSource source = demo is null ? new LhmSensorSource(needStorage: false) : new RecordedSource(demo, animate: true);
        if (!source.DriverAvailable)
            app?.Notify("The PawnIO driver is not available, so CPU temperatures and motherboard sensors are missing. Install it from pawnio.eu and restart HWOverlay.");
        return source;
    },
    new DiskActivity(),
    normalizer);

app = new App(store, settingsPath, Path.Combine(local, "catalog.json"), demo is null ? null : local, log, loop);
using (app)
{
    if (settingsError is not null)
        app.Notify($"settings.json has an error, the default settings are in use. {settingsError}");
    using Timer? quit = demo is not null && args.Length > 2
        ? new Timer(_ => Native.PostMessageW(app.Handle, Native.WmClose, 0, 0), null, TimeSpan.FromSeconds(int.Parse(args[2])), Timeout.InfiniteTimeSpan)
        : null;
    foreach (string action in demo is null ? [] : args.Skip(4))
        app.Execute(action);
    while (Native.GetMessageW(out Native.Msg message, 0, 0, 0) > 0)
        Native.DispatchMessageW(message);
    if (demo is not null && args.Length > 3)
        app.SaveFrames(args[3]);
}
return 0;
