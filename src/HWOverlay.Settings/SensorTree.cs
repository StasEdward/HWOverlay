using HWOverlay.Core.Views;

namespace HWOverlay.SettingsWindow;

/// <summary>Tree of checkboxes. The checkboxes show the settings: a click asks for a change, and the new state comes back.</summary>
internal sealed class SensorTree : TreeView
{
    private const int LeftButtonDoubleClick = 0x203;
    private readonly HashSet<string> _expanded = [];
    private bool _updating;

    public SensorTree()
    {
        CheckBoxes = true;
        HideSelection = false;
        ShowLines = false;
        FullRowSelect = true;
        BorderStyle = BorderStyle.None;
    }

    /// <summary>The user checked or unchecked a node.</summary>
    public event Action<PanelNode, bool>? Toggled;

    /// <param name="filter">Shows only nodes with this text, all expanded.</param>
    public void Display(IReadOnlyList<PanelNode> nodes, string filter)
    {
        _updating = true;
        BeginUpdate();
        Nodes.Clear();
        foreach (PanelNode node in nodes)
        {
            if (Create(node, filter) is { } created)
                Nodes.Add(created);
        }
        if (filter.Length > 0)
            ExpandAll();
        else
            Restore(Nodes);
        if (Nodes.Count > 0)
            Nodes[0].EnsureVisible();
        EndUpdate();
        _updating = false;
    }

    /// <summary>Updates the checkboxes and keeps the scroll position.</summary>
    public void Refresh(IReadOnlyList<PanelNode> nodes)
    {
        _updating = true;
        Apply(Nodes, All(nodes).ToDictionary(Key));
        _updating = false;
    }

    protected override void OnAfterCheck(TreeViewEventArgs e)
    {
        base.OnAfterCheck(e);
        if (!_updating && e.Node?.Tag is PanelNode node)
            Toggled?.Invoke(node, e.Node.Checked);
    }

    protected override void OnAfterExpand(TreeViewEventArgs e)
    {
        base.OnAfterExpand(e);
        if (!_updating && e.Node?.Tag is PanelNode node)
            _expanded.Add(Key(node));
    }

    protected override void OnAfterCollapse(TreeViewEventArgs e)
    {
        base.OnAfterCollapse(e);
        if (!_updating && e.Node?.Tag is PanelNode node)
            _expanded.Remove(Key(node));
    }

    protected override void WndProc(ref Message m)
    {
        // A fast second click flips the checkbox without telling anybody.
        if (m.Msg == LeftButtonDoubleClick && HitTest(PointToClient(Cursor.Position)).Location == TreeViewHitTestLocations.StateImage)
            return;
        base.WndProc(ref m);
    }

    private static string Key(PanelNode n) => $"{n.Group}|{n.Device}|{n.Item}";

    private static IEnumerable<PanelNode> All(IEnumerable<PanelNode> nodes) => nodes.SelectMany(n => All(n.Children).Prepend(n));

    private static TreeNode? Create(PanelNode node, string filter)
    {
        bool matches = node.Text.Contains(filter, StringComparison.CurrentCultureIgnoreCase);
        // A matching group shows all its sensors.
        TreeNode[] children = [.. node.Children.Select(c => Create(c, matches ? "" : filter)).OfType<TreeNode>()];
        if (!matches && children.Length == 0)
            return null;
        return new TreeNode(node.Value.Length > 0 ? $"{node.Text}   {node.Value}" : node.Text, children) { Tag = node, Checked = node.Checked };
    }

    private void Restore(TreeNodeCollection nodes)
    {
        foreach (TreeNode node in nodes)
        {
            if (_expanded.Contains(Key((PanelNode)node.Tag!)))
                node.Expand();
            Restore(node.Nodes);
        }
    }

    private static void Apply(TreeNodeCollection nodes, Dictionary<string, PanelNode> fresh)
    {
        foreach (TreeNode node in nodes)
        {
            if (fresh.TryGetValue(Key((PanelNode)node.Tag!), out PanelNode? now))
            {
                node.Tag = now;
                if (node.Checked != now.Checked)
                    node.Checked = now.Checked;
            }
            Apply(node.Nodes, fresh);
        }
    }
}
