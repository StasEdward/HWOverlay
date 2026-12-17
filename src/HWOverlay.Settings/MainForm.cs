using System.Drawing.Imaging;
using HWOverlay.Core;
using HWOverlay.Core.Settings;
using HWOverlay.Core.Views;

namespace HWOverlay.SettingsWindow;

/// <summary>Content and look of every panel. Each change is saved at once, and the overlay picks it up from the file.</summary>
internal sealed class MainForm : Form
{
    public const string Title = "HWOverlay: customize panels";

    private const string Ready = "Changes show at once. Place and size are easier to change with the mouse: tray menu, \"Move and resize\".";

    private static readonly (OverlayView View, string Title, string Hint)[] Panels =
    [
        (OverlayView.Minimal, "Minimal", "One line per category. Single sensors go on lines below it."),
        (OverlayView.Cards, "Cards", "Cards with graphs. Single sensors go on lines below the graph or in the list card. Right-click a value or a sensor to draw it as the graph of its card."),
        (OverlayView.Full, "Full", "Every sensor in a list. Clear a box to hide a sensor or a whole device."),
    ];

    private readonly SettingsStore _store;
    private readonly Snapshot _sensors;
    private readonly SensorTree _tree = new() { Dock = DockStyle.Fill };
    private readonly TextBox _search = new() { Dock = DockStyle.Fill, PlaceholderText = "Find a sensor" };
    private readonly Label _hint = new() { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(0, 6, 0, 6) };
    private readonly Label _status = new() { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(0, 6, 0, 0) };
    private readonly CheckBox _enabled = new() { Text = "Show this panel", AutoSize = true };
    private readonly TrackBar _scale = new() { Minimum = (int)(AppSettings.MinScale * 100), Maximum = (int)(AppSettings.MaxScale * 100), TickFrequency = 50, LargeChange = 25, SmallChange = 5 };
    private readonly TrackBar _opacity = new() { Minimum = 0, Maximum = 100, TickFrequency = 10, LargeChange = 10 };
    private readonly Label _scaleText = new() { AutoSize = true }, _opacityText = new() { AutoSize = true };
    private readonly Label _swatch = new() { Size = new Size(36, 36), BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(3, 0, 0, 0) };
    private readonly FlowLayoutPanel _colour = new() { AutoSize = true, WrapContents = true, Margin = new Padding(0, 12, 0, 0) };

    /// <summary>The colour of the cards' values when the settings do not choose one.</summary>
    private static readonly Color BuiltInText = Color.FromArgb(0xF1, 0xF3, 0xF5);
    private readonly System.Windows.Forms.Timer _saveDelay = new() { Interval = 150 };
    private readonly RadioButton[] _tabs;
    private readonly List<Func<AppSettings, AppSettings>> _pending = [];
    private readonly Button _repair;
    private Control _editor = null!;

    private OverlayView _view = OverlayView.Minimal;
    private AppSettings _settings;
    private bool _updating;
    private string? _loadError;

    public MainForm(SettingsStore store, Snapshot sensors)
    {
        (_store, _sensors) = (store, sensors);
        store.LoadFailed += OnLoadFailed;
        store.Load();
        _settings = store.Current;

        _repair = CreateButton("Repair the file", Repair);
        Text = Title;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Font = new Font("Segoe UI", 10);
        ClientSize = new Size(860, 640);
        MinimumSize = new Size(700, 480);
        StartPosition = FormStartPosition.CenterScreen;

        _tabs = [.. Panels.Select(CreateTab)];
        Controls.Add(CreateLayout());
        // After the controls are in place: this is what scales their fixed sizes on 150% screens.
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;

        _tree.Toggled += (node, on) =>
        {
            OverlayView view = _view;
            Change(s => PanelTree.Set(view, _sensors, s, node, on));
        };
        _tree.GraphToggled += node =>
        {
            OverlayView view = _view;
            Change(s => PanelTree.SetGraph(view, _sensors, s, node));
        };
        _search.TextChanged += (_, _) => ShowTree();
        _enabled.CheckedChanged += (_, _) => ChangeView(v => v with { Enabled = _enabled.Checked });
        _scale.ValueChanged += (_, _) => ChangeView(v => v with { Scale = _scale.Value / 100.0 });
        _opacity.ValueChanged += (_, _) => ChangeView(v => v with { Opacity = _opacity.Value / 100.0 });
        _saveDelay.Tick += (_, _) => Save();
        store.Changed += s => Post(() =>
        {
            _settings = _pending.Aggregate(s, (current, change) => change(current));
            ShowFileState(null);
            ShowState();
        });
        store.Watch();
        _tabs[0].Checked = true;
        ShowFileState(_loadError);
    }

    /// <summary>Saves a picture of every panel's page and closes the window.</summary>
    public void SavePictures(string prefix)
    {
        for (int i = 0; i < _tabs.Length; i++)
        {
            _tabs[i].Checked = true;
            if (_tree.Nodes.Count > 0)
                _tree.Nodes[0].Expand();
            Application.DoEvents();
            using var picture = new Bitmap(Width, Height);
            DrawToBitmap(picture, new Rectangle(Point.Empty, Size));
            picture.Save($"{prefix}-{i}.png", ImageFormat.Png);
        }
        Close();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_saveDelay.Enabled)
            Save();
        base.OnFormClosing(e);
    }

    private ViewSettings ViewOf(AppSettings s) => _view switch
    {
        OverlayView.Minimal => s.Minimal,
        OverlayView.Cards => s.Cards,
        _ => s.Full,
    };

    private RadioButton CreateTab((OverlayView View, string Title, string Hint) panel)
    {
        var tab = new RadioButton
        {
            Text = panel.Title,
            Appearance = Appearance.Button,
            TextAlign = ContentAlignment.MiddleCenter,
            AutoSize = false,
            Size = new Size(130, 36),
            Margin = new Padding(0, 0, 6, 0),
        };
        tab.CheckedChanged += (_, _) =>
        {
            if (!tab.Checked)
                return;
            _view = panel.View;
            _hint.Text = panel.Hint;
            ShowState();
            ShowTree();
        };
        return tab;
    }

    private TableLayoutPanel CreateLayout()
    {
        var tabs = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
        tabs.Controls.AddRange(_tabs);

        var left = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3 };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));   // long hints wrap instead of widening the column
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        left.Controls.Add(_hint, 0, 0);
        left.Controls.Add(_search, 0, 1);
        left.Controls.Add(_tree, 0, 2);

        var right = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(16, 6, 0, 0) };
        _scale.Width = _opacity.Width = 220;
        _enabled.Margin = new Padding(3, 3, 3, 18);
        right.Controls.AddRange([
            _enabled, _scaleText, _scale, _opacityText, _opacity, CreateColour(),
            CreateButton("Reset place and size", ResetPlace),
            CreateButton("Reset sensors to default", () =>
            {
                OverlayView view = _view;
                Change(s => PanelTree.Reset(view, s));
            }),
        ]);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, Padding = new Padding(16) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 270));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.Controls.Add(tabs, 0, 0);
        root.SetColumnSpan(tabs, 2);
        root.Controls.Add(left, 0, 1);
        root.Controls.Add(right, 1, 1);
        root.Controls.Add(_status, 0, 2);
        root.SetColumnSpan(_status, 2);
        root.Controls.Add(_repair, 0, 3);
        _editor = right;
        _status.Text = Ready;
        return root;
    }

    /// <summary>Text colour of the cards: a swatch, the Windows colour dialog and a way back to the built-in colours.</summary>
    private Control CreateColour()
    {
        var pick = new Button { Text = "Text colour…", AutoSize = true, MinimumSize = new Size(150, 36), Margin = new Padding(8, 0, 3, 0) };
        pick.Click += (_, _) =>
        {
            using var dialog = new ColorDialog { Color = _swatch.BackColor, FullOpen = true };
            if (dialog.ShowDialog(this) == DialogResult.OK)
                ChangeView(v => v with { TextColor = HexColor.Format(dialog.Color.ToArgb()) });
        };
        // A button, not a link: the dark theme draws links dark blue on dark grey.
        var reset = new Button { Text = "Default colour", AutoSize = true, MinimumSize = new Size(150, 36), Margin = new Padding(47, 6, 3, 0) };
        reset.Click += (_, _) => ChangeView(v => v with { TextColor = null });
        _colour.Controls.AddRange([_swatch, pick]);
        _colour.SetFlowBreak(pick, true);
        _colour.Controls.Add(reset);
        return _colour;
    }

    private static Button CreateButton(string text, Action run)
    {
        var button = new Button { Text = text, AutoSize = true, MinimumSize = new Size(240, 36), Margin = new Padding(3, 12, 3, 0) };
        button.Click += (_, _) => run();
        return button;
    }

    private void ChangeView(Func<ViewSettings, ViewSettings> change)
    {
        if (_updating)
            return;
        OverlayView panel = _view;
        Change(s => panel switch
        {
            OverlayView.Minimal => s with { Minimal = change(s.Minimal) },
            OverlayView.Cards => s with { Cards = change(s.Cards) },
            _ => s with { Full = change(s.Full) },
        });
    }

    private void ResetPlace()
    {
        ChangeView(v => v with { Monitor = null, X = null, Y = null, Scale = 1 });
        if (_view == OverlayView.Full)
            Change(s => s with { FullRows = null, FullColumns = null });
    }

    /// <summary>Remembers the change itself, not the whole settings: the overlay may save something else in the meantime.</summary>
    private void Change(Func<AppSettings, AppSettings> change)
    {
        _pending.Add(change);
        _settings = change(_settings);
        ShowState();
        _saveDelay.Stop();
        _saveDelay.Start();
    }

    private void Save()
    {
        _saveDelay.Stop();
        if (_pending.Count == 0)
            return;
        try
        {
            _settings = _store.Update(s => _pending.Aggregate(s, (current, change) => change(current)));
            _pending.Clear();
            _status.Text = Ready;
            ShowState();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _status.Text = $"Could not save, trying again: {e.Message}";
            _saveDelay.Start();
        }
    }

    /// <summary>While the file has an error, nothing can be changed: saving would replace everything the user wrote.</summary>
    private void ShowFileState(string? error)
    {
        bool broken = _store.IsBroken;
        _tree.Enabled = _editor.Enabled = !broken;
        _repair.Visible = broken;
        _status.Text = broken
            ? $"settings.json has an error: {error} Fix the file and this window updates itself. Or click \"Repair the file\": it writes "
              + (_store.HasWorkingSettings ? "the last working settings" : "the default settings") + ", and your version is kept as settings.json.bad."
            : Ready;
    }

    private void Repair()
    {
        _pending.Add(s => s);
        Save();
        ShowFileState(null);
    }

    private void ShowTree() => _tree.Display(PanelTree.Build(_view, _sensors, _settings), _search.Text.Trim());

    private void ShowState()
    {
        _updating = true;
        ViewSettings view = ViewOf(_settings);
        _enabled.Checked = view.Enabled;
        _scale.Value = Math.Clamp((int)Math.Round(view.Scale * 100), _scale.Minimum, _scale.Maximum);
        _opacity.Value = Math.Clamp((int)Math.Round(view.Opacity * 100), _opacity.Minimum, _opacity.Maximum);
        _scaleText.Text = $"Size: {_scale.Value}%";
        _opacityText.Text = $"Background opacity: {_opacity.Value}%";
        _colour.Visible = _view == OverlayView.Cards;
        _swatch.BackColor = HexColor.Parse(view.TextColor) is { } rgb ? Color.FromArgb(rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255) : BuiltInText;
        _tree.Refresh(PanelTree.Build(_view, _sensors, _settings));
        _updating = false;
    }

    private void OnLoadFailed(string message) => Post(() =>
    {
        _loadError = message;
        if (_editor is not null)
            ShowFileState(message);
    });

    private void Post(Action action)
    {
        if (IsHandleCreated)
            BeginInvoke(action);
        else
            action();
    }
}
