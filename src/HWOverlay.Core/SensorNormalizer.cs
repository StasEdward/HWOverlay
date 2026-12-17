namespace HWOverlay.Core;

/// <summary>Turns raw library values into values that are safe to show: an unreadable sensor is removed, never shown as 0.</summary>
public class SensorNormalizer(ISet<string> seenFans)
{
    public event Action<string>? FanFirstSeen;

    public IReadOnlyList<SensorReading> Normalize(DeviceInfo device, IReadOnlyList<SensorReading> raw, bool driverAvailable)
    {
        var result = new List<SensorReading>(raw.Count);
        var ids = new HashSet<string>(raw.Count);
        HashSet<string>? repeated = null;
        foreach (SensorReading reading in raw)
            if (!ids.Add(reading.Id))
                (repeated ??= []).Add(reading.Id);
        foreach (SensorReading reading in raw)
        {
            // The library gives "GPU Bus" and "GPU Memory" the same id.
            SensorReading unique = repeated?.Contains(reading.Id) == true ? reading with { Id = $"{reading.Id}#{reading.Name}" } : reading;
            if (IsReadable(device, unique, driverAvailable))
                result.Add(Adjust(device, unique));
        }
        return result;
    }

    private bool IsReadable(DeviceInfo device, SensorReading r, bool driverAvailable)
    {
        if (!float.IsFinite(r.Value))
            return false;
        if (r.Quantity == Quantity.Temperature && r.Value == 0)
            return false;

        switch (device.Kind)
        {
            case DeviceKind.Cpu:
                if (r.Quantity == Quantity.Power && r.Value == 0)
                    return false;
                return driverAvailable || r.Quantity is not (Quantity.Temperature or Quantity.Limit or Quantity.Power or Quantity.Voltage or Quantity.Clock);
            case DeviceKind.Board:
                return driverAvailable && (r.Quantity != Quantity.Fan || IsKnownFan(r));
            default:
                return true;
        }
    }

    private bool IsKnownFan(SensorReading fan)
    {
        if (fan.Value <= 0)
            return seenFans.Contains(fan.Id);
        if (seenFans.Add(fan.Id))
            FanFirstSeen?.Invoke(fan.Id);
        return true;
    }

    private SensorReading Adjust(DeviceInfo device, SensorReading r)
    {
        if (r.Quantity == Quantity.Level && r.Value < 0)
            return r with { Value = 0 };
        if (device.Kind != DeviceKind.Board)
            return r;

        BoardProfile board = BoardProfile.For(device.Name);
        if (board.IsEmpty)
            return r;
        BoardEntry? entry = board.Find(r.Quantity, r.Index);
        bool uncertain = r.Quantity == Quantity.Voltage && entry is not { Verified: true };
        return entry is null
            ? r with { Uncertain = uncertain }
            : r with { Name = entry.Name, Value = r.Value * entry.Multiplier, Uncertain = uncertain };
    }
}
