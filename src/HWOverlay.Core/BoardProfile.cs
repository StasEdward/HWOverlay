namespace HWOverlay.Core;

public record BoardEntry(string Name, float Multiplier = 1f, bool Verified = false);

/// <summary>Names and voltage multipliers for a board the sensor library does not know.</summary>
public class BoardProfile(IReadOnlyDictionary<(Quantity, int), BoardEntry> entries)
{
    /// <summary>
    /// Gigabyte Z790 UD AX (ITE IT8689E). Taken from the library's Z790 UD entry, multiplier = 1 + Ri/Rf.
    /// The library already scales voltage inputs 7 and 8.
    /// </summary>
    public static BoardProfile Z790UdAx { get; } = new(new Dictionary<(Quantity, int), BoardEntry>
    {
        [(Quantity.Voltage, 0)] = new("Vcore"),
        [(Quantity.Voltage, 1)] = new("+3.3V", 1.649f),
        [(Quantity.Voltage, 2)] = new("+12V", 6f),
        [(Quantity.Voltage, 3)] = new("+5V", 2.5f),
        [(Quantity.Voltage, 4)] = new("iGPU"),
        [(Quantity.Voltage, 5)] = new("CPU Input Auxiliary"),
        [(Quantity.Voltage, 6)] = new("Dual DDR5 5V", 2.5f),
        [(Quantity.Voltage, 7)] = new("+3V Standby"),
        [(Quantity.Voltage, 8)] = new("CMOS Battery"),
        [(Quantity.Temperature, 0)] = new("System #1"),
        [(Quantity.Temperature, 1)] = new("Chipset"),
        [(Quantity.Temperature, 2)] = new("CPU"),
        [(Quantity.Temperature, 3)] = new("PCIe x16"),
        [(Quantity.Temperature, 4)] = new("VRM MOS"),
        [(Quantity.Temperature, 5)] = new("System #2"),
        [(Quantity.Fan, 0)] = new("CPU Fan"),
        [(Quantity.Fan, 1)] = new("System Fan #1"),
        [(Quantity.Fan, 2)] = new("System Fan #2"),
        [(Quantity.Fan, 3)] = new("System Fan #3 / Pump"),
        [(Quantity.Fan, 4)] = new("CPU Optional Fan"),
    });

    /// <summary>For boards the library knows: their names and voltages are already right.</summary>
    private static readonly BoardProfile None = new(new Dictionary<(Quantity, int), BoardEntry>());

    public static BoardProfile For(string boardName)
        => boardName.EndsWith("Z790 UD AX", StringComparison.OrdinalIgnoreCase) ? Z790UdAx : None;

    public bool IsEmpty => entries.Count == 0;

    public BoardEntry? Find(Quantity quantity, int index) => entries.GetValueOrDefault((quantity, index));
}
