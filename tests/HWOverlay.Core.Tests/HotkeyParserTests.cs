using HWOverlay.Core.Settings;

namespace HWOverlay.Core.Tests;

public class HotkeyParserTests
{
    [Theory]
    [InlineData("Ctrl+Alt+1", HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x31)]
    [InlineData("Ctrl+Alt+PgDn", HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x22)]
    [InlineData("ctrl + alt + h", HotkeyModifiers.Control | HotkeyModifiers.Alt, 0x48)]
    [InlineData("Win+Shift+F12", HotkeyModifiers.Win | HotkeyModifiers.Shift, 0x7B)]
    public void Parses(string text, HotkeyModifiers modifiers, int key)
    {
        Assert.True(HotkeyParser.TryParse(text, out HotkeyModifiers m, out int k));
        Assert.Equal((modifiers, key), (m, k));
    }

    [Theory]
    [InlineData("Ctrl+")]
    [InlineData("Foo+1")]
    [InlineData("")]
    [InlineData("H")]              // without a modifier it would take the key away from every program
    [InlineData("Ctrl+F25")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+1+2")]
    public void Rejects(string text) => Assert.False(HotkeyParser.TryParse(text, out _, out _));

    [Fact]
    public void Every_default_hotkey_is_valid()
        => Assert.All(AppSettings.Default.Hotkeys.Values, h => Assert.True(HotkeyParser.TryParse(h, out _, out _)));
}
