using System.Globalization;

namespace HWOverlay.Core.Settings;

/// <summary>Values match the Win32 MOD_* constants.</summary>
[Flags]
public enum HotkeyModifiers { None = 0, Alt = 1, Control = 2, Shift = 4, Win = 8 }

public static class HotkeyParser
{
    private static readonly Dictionary<string, HotkeyModifiers> Modifiers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Ctrl"] = HotkeyModifiers.Control,
        ["Control"] = HotkeyModifiers.Control,
        ["Alt"] = HotkeyModifiers.Alt,
        ["Shift"] = HotkeyModifiers.Shift,
        ["Win"] = HotkeyModifiers.Win,
    };

    private static readonly Dictionary<string, int> Keys = new(StringComparer.OrdinalIgnoreCase)
    {
        ["PgUp"] = 0x21, ["PageUp"] = 0x21, ["PgDn"] = 0x22, ["PageDown"] = 0x22, ["End"] = 0x23, ["Home"] = 0x24,
        ["Left"] = 0x25, ["Up"] = 0x26, ["Right"] = 0x27, ["Down"] = 0x28, ["Insert"] = 0x2D, ["Delete"] = 0x2E,
        ["Space"] = 0x20, ["Pause"] = 0x13,
    };

    /// <summary>Parses text such as "Ctrl+Alt+PgDn". At least one modifier and exactly one key are required.</summary>
    public static bool TryParse(string text, out HotkeyModifiers modifiers, out int virtualKey)
    {
        modifiers = HotkeyModifiers.None;
        virtualKey = 0;
        foreach (string part in text.Split('+', StringSplitOptions.TrimEntries))
        {
            if (Modifiers.TryGetValue(part, out HotkeyModifiers modifier))
                modifiers |= modifier;
            else if (virtualKey == 0 && KeyOf(part) is { } key)
                virtualKey = key;
            else
                return false;
        }
        return modifiers != HotkeyModifiers.None && virtualKey != 0;
    }

    private static int? KeyOf(string name)
    {
        if (name.Length == 1 && char.IsAsciiLetterOrDigit(name[0]))
            return char.ToUpperInvariant(name[0]);
        if (name.Length > 1 && name[0] is 'F' or 'f'
            && int.TryParse(name.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n is >= 1 and <= 24)
            return 0x6F + n;
        return Keys.TryGetValue(name, out int key) ? key : null;
    }
}
