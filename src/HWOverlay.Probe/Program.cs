using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using HWOverlay.Probe;
using LibreHardwareMonitor.Hardware;
using LibreHardwareMonitor.PawnIo;

if (args is ["--watch", var duration, ..])
{
    Watch.Run(int.Parse(duration), args is [_, _, "--out", var target, ..] ? target : null);
    return 0;
}

if (args is ["--spin", var spinSeconds])
{
    Watch.Spin(int.Parse(spinSeconds));
    return 0;
}

string? jsonPath = args is ["--json", var path, ..] ? path : null;
var log = new StringBuilder();

void Print(string line = "")
{
    Console.WriteLine(line);
    log.AppendLine(line);
}

void PrintSpin(string when)
{
    string states = string.Join("  ", Enumerable.Range(0, 8)
        .Select(n => (n, on: Native.IsSpunUp(n)))
        .Where(x => x.on is not null)
        .Select(x => $"{x.n}:{(x.on!.Value ? "on" : "SLEEP")}"));
    Print($"Drives {when}: {states}");
}

Computer? computer = null;
try
{
    Print($"PawnIO installed: {PawnIo.IsInstalled}, version: {PawnIo.Version}");
    int error = Native.TryOpenPawnIo();
    Print($"PawnIO device: {(error == 0 ? "opened" : $"FAILED, Win32 error {error}")}");

    PrintSpin("before Open");
    computer = new Computer
    {
        IsCpuEnabled = true,
        IsGpuEnabled = true,
        IsMemoryEnabled = true,
        IsMotherboardEnabled = true,
        IsNetworkEnabled = true,
        IsStorageEnabled = true,
    };
    var watch = Stopwatch.StartNew();
    computer.Open();
    Print($"Open: {watch.ElapsedMilliseconds} ms");
    PrintSpin("after Open");

    List<IHardware> all = computer.Hardware.SelectMany(h => h.SubHardware.Prepend(h)).ToList();
    foreach (IHardware h in all)
        h.Update();
    Thread.Sleep(1000);

    var rows = new List<object>();
    foreach (IHardware h in all)
    {
        watch.Restart();
        h.Update();
        double ms = watch.Elapsed.TotalMilliseconds;
        Print();
        Print($"[{h.HardwareType}] {h.Name}  {h.Identifier}  update {ms:F1} ms");
        foreach (ISensor s in h.Sensors.OrderBy(s => s.SensorType).ThenBy(s => s.Index))
        {
            Print($"  {s.SensorType,-12} #{s.Index,-3} {s.Name,-34} {s.Value?.ToString("F3") ?? "null"}");
            rows.Add(new
            {
                deviceId = h.Identifier.ToString(),
                deviceName = h.Name,
                hardwareType = h.HardwareType.ToString(),
                parentId = h.Parent?.Identifier.ToString(),
                parentName = h.Parent?.Name,
                sensorId = s.Identifier.ToString(),
                sensorName = s.Name,
                sensorType = s.SensorType.ToString(),
                index = s.Index,
                value = s.Value is { } v && float.IsFinite(v) ? v : (float?)null,
            });
        }
    }

    if (jsonPath is not null)
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(rows, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        }));
    return 0;
}
catch (Exception e)
{
    Print(e.ToString());
    return 1;
}
finally
{
    computer?.Close();
    if (jsonPath is not null)
        File.WriteAllText(Path.ChangeExtension(jsonPath, ".txt"), log.ToString());
}
