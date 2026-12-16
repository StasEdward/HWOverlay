namespace HWOverlay.App;

/// <summary>Small error log. Starts over at 1 MB and never throws.</summary>
internal sealed class FileLog(string path)
{
    private const long MaxBytes = 1024 * 1024;
    private static readonly TimeSpan RepeatInterval = TimeSpan.FromMinutes(5);

    private readonly Lock _lock = new();
    private readonly Dictionary<string, DateTime> _written = [];

    /// <param name="key">Messages with the same key are written at most once in five minutes.</param>
    public void Write(string key, string message)
    {
        lock (_lock)
        {
            DateTime now = DateTime.UtcNow;
            if (_written.TryGetValue(key, out DateTime last) && now - last < RepeatInterval)
                return;
            _written[key] = now;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                    File.Delete(path);
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {key}: {message}{Environment.NewLine}");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Nowhere left to report it.
            }
        }
    }
}
