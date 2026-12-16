using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace HWOverlay.Core.Settings;

/// <summary>Settings file the user edits by hand. A broken file never replaces the last good settings.</summary>
public sealed class SettingsStore(string path) : IDisposable
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(300);

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new SecondsConverter() },
    };

    private static readonly JsonDocumentOptions Lenient = new()
    {
        AllowTrailingCommas = true,
        AllowDuplicateProperties = false,
        CommentHandling = JsonCommentHandling.Skip,
    };

    private readonly Lock _lock = new();
    private string? _lastText;
    private bool _broken;
    private FileSystemWatcher? _watcher;
    private Timer? _timer;

    public AppSettings Current { get; private set; } = AppSettings.Default;

    /// <summary>The file has an error, and <see cref="Current"/> holds what worked before it.</summary>
    public bool IsBroken
    {
        get { lock (_lock) return _broken; }
    }

    /// <summary>False while <see cref="Current"/> is only the built-in defaults, because the file never could be read.</summary>
    public bool HasWorkingSettings { get; private set; }

    /// <summary>The file was edited outside the app. Raised on a thread-pool thread.</summary>
    public event Action<AppSettings>? Changed;

    public event Action<string>? LoadFailed;

    public void Load()
    {
        if (File.Exists(path))
            Reload();
        else
            Save(AppSettings.Default);
    }

    /// <summary>Changes the newest content of the file, so that a change another program has just saved is not lost.</summary>
    public AppSettings Update(Func<AppSettings, AppSettings> change)
    {
        lock (_lock)
        {
            try
            {
                if (File.Exists(path) && File.ReadAllText(path) is var text && text != _lastText)
                {
                    _lastText = text;
                    Current = Parse(text);
                    (_broken, HasWorkingSettings) = (false, true);
                }
            }
            catch (Exception e) when (IsInvalid(e))
            {
                _broken = true;
            }
            catch (IOException)
            {
                // Being written right now: the change goes on top of what is known.
            }
            Save(change(Current));
            return Current;
        }
    }

    /// <summary>Replaces the file. If it could not be read, the user's text is kept next to it as *.bad.</summary>
    public void Save(AppSettings settings)
    {
        lock (_lock)
        {
            Current = settings.Clamped();
            if (_broken && File.Exists(path))
                File.Copy(path, path + ".bad", overwrite: true);
            _broken = false;
            _lastText = JsonSerializer.Serialize(Current, Json);
            AtomicFile.Write(path, _lastText);
            HasWorkingSettings = true;
        }
    }

    public void Watch()
    {
        _timer = new Timer(_ => OnQuiet());
        _watcher = new FileSystemWatcher(Path.GetDirectoryName(path)!, Path.GetFileName(path));
        _watcher.Changed += (_, _) => Restart();
        _watcher.Created += (_, _) => Restart();
        _watcher.Renamed += (_, _) => Restart();
        _watcher.EnableRaisingEvents = true;
    }

    public void Dispose()
    {
        _watcher?.Dispose();
        _timer?.Dispose();
    }

    private void Restart() => _timer?.Change(Debounce, Timeout.InfiniteTimeSpan);

    private void OnQuiet()
    {
        if (Reload())
            Changed?.Invoke(Current);
    }

    /// <returns>True when new valid content was loaded.</returns>
    private bool Reload()
    {
        string? failure;
        lock (_lock)
        {
            try
            {
                string text = File.ReadAllText(path);
                if (text == _lastText)
                    return false;
                _lastText = text;
                Current = Parse(text);
                (_broken, HasWorkingSettings) = (false, true);
                return true;
            }
            catch (Exception e) when (IsInvalid(e) || e is IOException or UnauthorizedAccessException)
            {
                failure = e.Message;
                _broken = true;
            }
        }
        LoadFailed?.Invoke(failure);
        return false;
    }

    private static bool IsInvalid(Exception e) => e is JsonException or InvalidOperationException or FormatException;

    private static AppSettings Parse(string text)
    {
        if (JsonNode.Parse(text, null, Lenient) is not JsonObject user)
            throw new JsonException("The settings file must contain a JSON object.");

        var merged = (JsonObject)JsonSerializer.SerializeToNode(AppSettings.Default, Json)!;
        Merge(merged, user);
        return merged.Deserialize<AppSettings>(Json)!.Clamped();
    }

    private static void Merge(JsonObject target, JsonObject source)
    {
        foreach ((string key, JsonNode? value) in source)
        {
            if (value is null)
                continue;
            if (value is JsonObject child && target[key] is JsonObject existing)
                Merge(existing, child);
            else
                target[key] = value is JsonArray list
                    ? new JsonArray([.. list.Where(i => i is not null).Select(i => i!.DeepClone())])
                    : value.DeepClone();
        }
    }

    private sealed class SecondsConverter : JsonConverter<TimeSpan>
    {
        private const double Day = 86400;

        public override TimeSpan Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
            => TimeSpan.FromSeconds(Math.Clamp(reader.GetDouble(), 0, Day));

        public override void Write(Utf8JsonWriter writer, TimeSpan value, JsonSerializerOptions options)
            => writer.WriteNumberValue(value.TotalSeconds);
    }
}

internal static class AtomicFile
{
    /// <summary>Writes next to the target and replaces it, so a reader never sees half a file.</summary>
    public static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = $"{path}.{Environment.ProcessId}.tmp";   // the overlay and the settings window may write at the same time
        File.WriteAllText(temp, text);
        File.Move(temp, path, overwrite: true);
    }
}
