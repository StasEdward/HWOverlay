using System.Text.Json;

namespace HWOverlay.Core.Settings;

/// <summary>What the app learns by itself. Kept apart from the settings file the user edits.</summary>
public sealed class AppState
{
    private readonly string _path;

    public AppState(string path)
    {
        _path = path;
        try
        {
            if (File.Exists(path) && JsonSerializer.Deserialize<Content>(File.ReadAllText(path)) is { SeenFans: { } fans })
                SeenFans.UnionWith(fans);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // Only a cache: fans are learned again as soon as they spin.
        }
    }

    public ISet<string> SeenFans { get; } = new HashSet<string>();

    public void Save() => AtomicFile.Write(_path, JsonSerializer.Serialize(new Content([.. SeenFans])));

    private sealed record Content(string[]? SeenFans);
}
