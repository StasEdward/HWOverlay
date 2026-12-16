using HWOverlay.Core.Settings;

namespace HWOverlay.Core.Views;

/// <summary>A checkbox in the settings window.</summary>
/// <param name="Group">Category key, or the device id in the full view.</param>
/// <param name="Device">Set for a device inside a category: switches all its sensors at once.</param>
/// <param name="Item">Metric key or sensor id; null for groups.</param>
public record PanelNode(string Group, string? Device, string? Item, string Text, string Value, bool Checked, IReadOnlyList<PanelNode> Children);

/// <summary>The tree of what a panel can show, and how checking a node changes the settings.</summary>
public static class PanelTree
{
    private const string NoData = "нет данных";

    public static IReadOnlyList<PanelNode> Build(OverlayView view, Snapshot s, AppSettings settings)
        => view == OverlayView.Full ? BuildFull(s, settings) : [.. Panel.Categories(view).Select(c => BuildCategory(view, c, s, settings))];

    public static AppSettings Set(OverlayView view, Snapshot s, AppSettings settings, PanelNode node, bool on)
        => view == OverlayView.Full ? SetFull(s, settings, node, on) : SetCategory(view, s, settings, node, on);

    /// <summary>Returns the default content of a panel. Its place and size stay.</summary>
    public static AppSettings Reset(OverlayView view, AppSettings settings) => view switch
    {
        OverlayView.Minimal => settings with { MinimalRows = AppSettings.Default.MinimalRows, MinimalSensors = [] },
        OverlayView.Cards => settings with { CardsItems = AppSettings.Default.CardsItems, CardsSensors = [] },
        _ => settings with { FullHidden = [] },
    };

    // ---- minimal and cards

    private static PanelNode BuildCategory(OverlayView view, Category c, Snapshot s, AppSettings settings)
    {
        bool on = IsOn(view, c.Key, settings);
        HashSet<string> selected = on ? [.. Panel.Selected(view, c, settings, s)] : [];
        List<(DeviceSnapshot Device, SensorReading Reading)> owned = [.. Panel.Owned(c.Key, s)];

        var children = new List<PanelNode>();
        children.AddRange(c.Metrics.Select(m => new PanelNode(c.Key, null, m.Key, m.Title, "", selected.Contains(m.Key), [])));
        List<IGrouping<string, (DeviceSnapshot Device, SensorReading Reading)>> devices = [.. owned.GroupBy(x => x.Device.Device.Id)];
        foreach (IGrouping<string, (DeviceSnapshot Device, SensorReading Reading)> device in devices)
        {
            List<PanelNode> sensors = [.. device.OrderBy(x => x.Reading.Quantity).ThenBy(x => x.Reading.Index)
                .Select(x => Leaf(c.Key, x.Device, x.Reading, selected.Contains(x.Reading.Id), settings))];
            if (devices.Count == 1)
                children.AddRange(sensors);
            else
                children.Add(new PanelNode(c.Key, device.Key, null, KeyMetrics.DeviceLabel(device.First().Device.Device, s), "", sensors.Any(n => n.Checked), sensors));
        }
        HashSet<string> known = [.. owned.Select(x => x.Reading.Id)];
        children.AddRange(selected.Where(i => Panel.IsSensor(i) && !known.Contains(i)).Select(i => new PanelNode(c.Key, null, i, i, NoData, true, [])));
        return new PanelNode(c.Key, null, null, c.Title, "", on, children);
    }

    private static AppSettings SetCategory(OverlayView view, Snapshot s, AppSettings settings, PanelNode node, bool on)
    {
        Category category = Panel.Find(view, node.Group)!;
        if (node is { Item: null, Device: null })
            return WithRows(view, settings, category.Key, on);

        HashSet<string> chosen = IsOn(view, category.Key, settings) ? [.. Panel.Selected(view, category, settings, s)] : [];
        foreach (string item in node.Item is not null ? [node.Item] : node.Children.Select(n => n.Item!))
        {
            if (on)
                chosen.Add(item);
            else
                chosen.Remove(item);
        }

        // The order of the tree; sensors that are missing now go last.
        List<string> order = [.. Leaves(BuildCategory(view, category, s, settings)).Select(n => n.Item!)];
        string[] result = [.. chosen.OrderBy(i => order.IndexOf(i) is >= 0 and var at ? at : int.MaxValue)];

        var choices = new Dictionary<string, string[]>(Panel.Choices(view, settings));
        choices.Remove(category.Key);
        if (result.Length > 0 && !result.ToHashSet().SetEquals(Panel.Default(category, s)))
            choices[category.Key] = result;
        settings = view == OverlayView.Cards ? settings with { CardsSensors = choices } : settings with { MinimalSensors = choices };
        return WithRows(view, settings, category.Key, result.Length > 0);
    }

    private static bool IsOn(OverlayView view, string category, AppSettings settings)
        => Panel.Rows(view, settings).Contains(category, StringComparer.OrdinalIgnoreCase);

    /// <summary>A category that is turned on goes before the first one that follows it in the tree, so a custom order is kept.</summary>
    private static AppSettings WithRows(OverlayView view, AppSettings settings, string category, bool on)
    {
        List<string> rows = [.. Panel.Rows(view, settings)];
        if (!on)
        {
            rows.RemoveAll(r => r.Equals(category, StringComparison.OrdinalIgnoreCase));
        }
        else if (!IsOn(view, category, settings))
        {
            List<string> order = [.. Panel.Categories(view).Select(c => c.Key)];
            int place = order.IndexOf(category);
            int before = rows.FindLastIndex(r => order.IndexOf(r.ToLowerInvariant()) is >= 0 and var at && at < place);
            rows.Insert(before + 1, category);
        }
        return view == OverlayView.Cards ? settings with { CardsItems = [.. rows] } : settings with { MinimalRows = [.. rows] };
    }

    // ---- full

    private static List<PanelNode> BuildFull(Snapshot s, AppSettings settings)
    {
        HashSet<string> hidden = [.. settings.FullHidden];
        return [.. FullView.Ordered(s).Select(d =>
        {
            bool off = hidden.Contains(d.Device.Id);
            List<PanelNode> sensors = [.. d.Readings.OrderBy(r => r.Quantity).ThenBy(r => r.Index)
                .Select(r => Leaf(d.Device.Id, d, r, !off && !hidden.Contains(r.Id), settings))];
            return new PanelNode(d.Device.Id, null, null, KeyMetrics.DeviceLabel(d.Device, s), "", sensors.Any(n => n.Checked), sensors);
        })];
    }

    private static AppSettings SetFull(Snapshot s, AppSettings settings, PanelNode node, bool on)
    {
        string device = node.Group;
        List<string> sensors = [.. s.Devices.First(d => d.Device.Id == device).Readings.Select(r => r.Id)];
        HashSet<string> hidden = [.. settings.FullHidden];
        if (node.Item is null)
        {
            hidden.ExceptWith(sensors);
            if (on)
                hidden.Remove(device);
            else
                hidden.Add(device);
        }
        else
        {
            if (hidden.Remove(device))
                hidden.UnionWith(sensors);
            if (on)
                hidden.Remove(node.Item);
            else
                hidden.Add(node.Item);
            if (sensors.All(hidden.Contains))
            {
                hidden.ExceptWith(sensors);
                hidden.Add(device);
            }
        }
        return settings with { FullHidden = [.. hidden] };
    }

    private static PanelNode Leaf(string group, DeviceSnapshot d, SensorReading r, bool on, AppSettings settings)
        => new(group, null, r.Id, settings.SensorNames.GetValueOrDefault(r.Id) ?? r.Name, CommonCells.Sensor(d, r, settings).Text, on, []);

    private static IEnumerable<PanelNode> Leaves(PanelNode node) => node.Item is not null ? [node] : node.Children.SelectMany(Leaves);
}
