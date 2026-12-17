using HWOverlay.Core.Settings;

namespace HWOverlay.Core.Views;

/// <summary>A checkbox in the settings window.</summary>
/// <param name="Group">Category key, or the device id in the full view.</param>
/// <param name="Device">Set for a device inside a category: switches all its sensors at once.</param>
/// <param name="Item">Metric key or sensor id; null for groups.</param>
/// <param name="Graph">The item is drawn as the graph of its card.</param>
/// <param name="Graphable">The item can be marked as the graph: values and sensors of the cards view.</param>
public record PanelNode(string Group, string? Device, string? Item, string Text, string Value, bool Checked, IReadOnlyList<PanelNode> Children,
    bool Graph = false, bool Graphable = false);

/// <summary>The tree of what a panel can show, and how checking a node changes the settings.</summary>
public static class PanelTree
{
    private const string NoData = "no data";

    public static IReadOnlyList<PanelNode> Build(OverlayView view, Snapshot s, AppSettings settings)
        => view == OverlayView.Full ? BuildFull(s, settings) : [.. Panel.Categories(view, s).Select(c => BuildCategory(view, c, s, settings))];

    public static AppSettings Set(OverlayView view, Snapshot s, AppSettings settings, PanelNode node, bool on)
        => view == OverlayView.Full ? SetFull(s, settings, node, on) : SetCategory(view, s, ToIds(view, s, settings), node, on);

    /// <summary>Returns the default content of a panel. Its place and size stay.</summary>
    public static AppSettings Reset(OverlayView view, AppSettings settings) => view switch
    {
        OverlayView.Minimal => settings with { MinimalRows = AppSettings.Default.MinimalRows, MinimalSensors = [] },
        OverlayView.Cards => settings with { CardsItems = AppSettings.Default.CardsItems, CardsSensors = [], CardsGraphs = [] },
        _ => settings with { FullHidden = [] },
    };

    // ---- minimal and cards

    private static PanelNode BuildCategory(OverlayView view, Category c, Snapshot s, AppSettings settings)
    {
        bool on = IsOn(view, c.Key, settings, s);
        string? graph = view == OverlayView.Cards ? Panel.Graph(c, settings) : null;
        // The graph is drawn even when it is not in the choice, so it shows checked.
        HashSet<string> selected = on ? [.. Panel.Selected(view, c, settings, s), .. graph is null ? [] : new[] { graph }] : [];
        List<(DeviceSnapshot Device, SensorReading Reading)> owned = [.. Panel.Owned(c.Key, s)];

        var children = new List<PanelNode>();
        children.AddRange(c.Metrics.Select(m => new PanelNode(c.Key, null, m.Key, m.Title, "", selected.Contains(m.Key), [],
            m.Key == graph, view == OverlayView.Cards && Panel.CanGraph(c, m.Key))));
        List<IGrouping<string, (DeviceSnapshot Device, SensorReading Reading)>> devices = [.. owned.GroupBy(x => x.Device.Device.Id)];
        foreach (IGrouping<string, (DeviceSnapshot Device, SensorReading Reading)> device in devices)
        {
            List<PanelNode> sensors = [.. device.OrderBy(x => x.Reading.Quantity).ThenBy(x => x.Reading.Index)
                .Select(x => Leaf(c.Key, x.Device, x.Reading, selected.Contains(x.Reading.Id), settings) with
                {
                    Graph = x.Reading.Id == graph,
                    Graphable = view == OverlayView.Cards,
                })];
            if (devices.Count == 1)
                children.AddRange(sensors);
            else
                children.Add(new PanelNode(c.Key, device.Key, null, KeyMetrics.DeviceLabel(device.First().Device.Device, s), "", sensors.Any(n => n.Checked), sensors));
        }
        HashSet<string> known = [.. owned.Select(x => x.Reading.Id)];
        children.AddRange(selected.Where(i => Panel.IsSensor(i) && !known.Contains(i))
            .Select(i => new PanelNode(c.Key, null, i, i, NoData, true, [], i == graph, view == OverlayView.Cards)));
        return new PanelNode(c.Key, null, null, c.Title, "", on, children);
    }

    private static AppSettings SetCategory(OverlayView view, Snapshot s, AppSettings settings, PanelNode node, bool on)
    {
        Category category = Panel.Find(view, node.Group, s)!;
        if (node is { Item: null, Device: null })
            return WithRows(view, s, settings, category.Key, on);

        HashSet<string> chosen = IsOn(view, category.Key, settings, s) ? [.. Panel.Selected(view, category, settings, s)] : [];
        string[] items = node.Item is not null ? [node.Item] : [.. node.Children.Select(n => n.Item!)];
        foreach (string item in items)
        {
            if (on)
                chosen.Add(item);
            else
                chosen.Remove(item);
        }
        // Clearing the box of the graph takes the graph away too: it would be drawn anyway.
        if (!on && view == OverlayView.Cards && settings.CardsGraphs.GetValueOrDefault(category.Key) is { } graph && items.Contains(graph))
            settings = WithGraph(settings, category.Key, null);

        // The order of the tree; sensors that are missing now go last.
        List<string> order = [.. Leaves(BuildCategory(view, category, s, settings)).Select(n => n.Item!)];
        string[] result = [.. chosen.OrderBy(i => order.IndexOf(i) is >= 0 and var at ? at : int.MaxValue)];

        var choices = new Dictionary<string, string[]>(Panel.Choices(view, settings));
        choices.Remove(category.Key);
        if (result.Length > 0 && !result.ToHashSet().SetEquals(Panel.Default(category, s)))
            choices[category.Key] = result;
        settings = view == OverlayView.Cards ? settings with { CardsSensors = choices } : settings with { MinimalSensors = choices };
        return WithRows(view, s, settings, category.Key, result.Length > 0);
    }

    /// <summary>
    /// Marks a value or sensor as the graph of its card, and checks it. On the item that is the graph already,
    /// takes the mark away and leaves the box checked.
    /// </summary>
    public static AppSettings SetGraph(OverlayView view, Snapshot s, AppSettings settings, PanelNode node)
    {
        if (view != OverlayView.Cards || !node.Graphable || node.Item is null)
            return settings;
        settings = ToIds(view, s, settings);
        if (settings.CardsGraphs.GetValueOrDefault(node.Group) == node.Item)
            return WithGraph(settings, node.Group, null);
        return WithGraph(SetCategory(view, s, settings, node, true), node.Group, node.Item);
    }

    private static AppSettings WithGraph(AppSettings settings, string category, string? item)
    {
        var graphs = new Dictionary<string, string>(settings.CardsGraphs);
        if (item is null)
            graphs.Remove(category);
        else
            graphs[category] = item;
        return settings with { CardsGraphs = graphs };
    }

    /// <summary>
    /// Replaces the old keys gpu and igpu of a panel by the cards they stand for, with their choice and graph,
    /// so that a change to one card does not change the others.
    /// </summary>
    private static AppSettings ToIds(OverlayView view, Snapshot s, AppSettings settings)
    {
        static bool IsLegacy(string key)
            => key.Equals(Panel.AllCards, StringComparison.OrdinalIgnoreCase) || key.Equals(Panel.AllBuiltIn, StringComparison.OrdinalIgnoreCase);

        bool cards = view == OverlayView.Cards;
        if (!Panel.Rows(view, settings).Any(IsLegacy) && !Panel.Choices(view, settings).Keys.Any(IsLegacy) && !(cards && settings.CardsGraphs.Keys.Any(IsLegacy)))
            return settings;

        List<Category> gpus = [.. Panel.Categories(view, s).Where(c => c.Device is not null)];
        Dictionary<string, T> Spread<T>(Dictionary<string, T> map) where T : class
        {
            var result = gpus.Where(c => !map.ContainsKey(c.Key) && Panel.Own(map, c) is not null).ToDictionary(c => c.Key, c => Panel.Own(map, c)!);
            foreach ((string key, T value) in map.Where(x => !IsLegacy(x.Key)))
                result[key] = value;
            return result;
        }

        string[] rows = Panel.Rows(view, settings, s);
        Dictionary<string, string[]> choices = Spread(Panel.Choices(view, settings));
        return cards
            ? settings with { CardsItems = rows, CardsSensors = choices, CardsGraphs = Spread(settings.CardsGraphs) }
            : settings with { MinimalRows = rows, MinimalSensors = choices };
    }

    private static bool IsOn(OverlayView view, string category, AppSettings settings, Snapshot s)
        => Panel.Rows(view, settings, s).Contains(category, StringComparer.OrdinalIgnoreCase);

    /// <summary>A category that is turned on goes before the first one that follows it in the tree, so a custom order is kept.</summary>
    private static AppSettings WithRows(OverlayView view, Snapshot s, AppSettings settings, string category, bool on)
    {
        List<string> rows = [.. Panel.Rows(view, settings)];
        if (!on)
        {
            rows.RemoveAll(r => r.Equals(category, StringComparison.OrdinalIgnoreCase));
        }
        else if (!IsOn(view, category, settings, s))
        {
            List<string> order = [.. Panel.Categories(view, s).Select(c => c.Key)];
            int Place(string key) => order.FindIndex(k => k.Equals(key, StringComparison.OrdinalIgnoreCase));
            int place = Place(category);
            int before = rows.FindLastIndex(r => Place(r) is >= 0 and var at && at < place);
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
