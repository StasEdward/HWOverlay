using HWOverlay.App.Windows;
using HWOverlay.Core.Settings;

namespace HWOverlay.App;

internal sealed class Hotkeys(nint window) : IDisposable
{
    private const uint NoRepeat = 0x4000;
    private readonly Dictionary<int, string> _actions = [];

    /// <summary>Replaces all hotkeys. The ones that could not be registered are returned, the rest work.</summary>
    public IReadOnlyList<string> Register(IReadOnlyDictionary<string, string> hotkeys)
    {
        Clear();
        var failed = new List<string>();
        int id = 1;
        foreach ((string action, string text) in hotkeys)
        {
            if (string.IsNullOrWhiteSpace(text))
                continue;   // switched off by the user
            if (HotkeyParser.TryParse(text, out HotkeyModifiers modifiers, out int key)
                && Native.RegisterHotKey(window, id, (uint)modifiers | NoRepeat, (uint)key))
                _actions[id] = action;
            else
                failed.Add(text);
            id++;
        }
        return failed;
    }

    public string? ActionOf(nint id) => _actions.GetValueOrDefault((int)id);

    public void Dispose() => Clear();

    private void Clear()
    {
        foreach (int id in _actions.Keys)
            Native.UnregisterHotKey(window, id);
        _actions.Clear();
    }
}
