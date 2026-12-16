using HWOverlay.Core;
using HWOverlay.Core.Settings;

namespace HWOverlay.SettingsWindow;

internal static class Program
{
    /// <param name="args">
    /// Nothing in normal use. [folder]: take settings.json and catalog.json from there, for the overlay's --demo.
    /// [folder] [prefix]: also save pictures of the window to prefix-N.png and quit, for checking the layout.
    /// </param>
    [STAThread]
    private static void Main(string[] args)
    {
        string? demo = args.Length > 0 ? args[0] : null;
        using var mutex = new Mutex(true, demo is null ? @"Local\HWOverlay-settings" : @"Local\HWOverlay-settings-demo", out bool first);
        if (!first)
        {
            Native.BringToFront(MainForm.Title);
            return;
        }

        string settings = Path.Combine(demo ?? Folder(Environment.SpecialFolder.ApplicationData), "settings.json");
        string catalog = Path.Combine(demo ?? Folder(Environment.SpecialFolder.LocalApplicationData), "catalog.json");

        ApplicationConfiguration.Initialize();
        Application.SetColorMode(SystemColorMode.System);

        if (Catalog.Load(catalog) is not { } sensors)
        {
            MessageBox.Show("The sensor list has not been made yet. Open this window from the HWOverlay menu in the notification area.", "HWOverlay", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        using var store = new SettingsStore(settings);
        using var form = new MainForm(store, sensors);
        if (args.Length > 1)
            form.Shown += (_, _) => form.SavePictures(args[1]);
        Application.Run(form);
    }

    private static string Folder(Environment.SpecialFolder folder) => Path.Combine(Environment.GetFolderPath(folder), "HWOverlay");
}
