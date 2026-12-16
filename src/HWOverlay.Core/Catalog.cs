using System.Text.Json;
using HWOverlay.Core.Settings;

namespace HWOverlay.Core;

/// <summary>All sensors with their current values: written by the overlay, read by the settings window.</summary>
public static class Catalog
{
    public static void Save(string path, Snapshot snapshot) => AtomicFile.Write(path, JsonSerializer.Serialize(snapshot));

    /// <returns>Null when there is no readable catalog.</returns>
    public static Snapshot? Load(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(path)) is { Devices: not null } s ? s : null;
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
