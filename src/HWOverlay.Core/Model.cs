namespace HWOverlay.Core;

public enum DeviceKind { Cpu, GpuDiscrete, GpuIntegrated, Memory, Board, Storage, Network, Other }

/// <summary>
/// Units: °C, %, MHz, W, RPM, V, A, GB, B/s. <see cref="Limit"/> is a temperature in °C that is
/// a threshold or a distance to one, not a measurement.
/// </summary>
public enum Quantity { Temperature, Load, Clock, Power, Fan, Voltage, Current, Data, Throughput, Level, Factor, Timing, Limit, Other }

public record DeviceInfo(string Id, string Name, DeviceKind Kind, bool IsHdd = false, int? DriveNumber = null);

public record SensorReading(string Id, string Name, Quantity Quantity, int Index, float Value, bool Uncertain = false);

public record DeviceSnapshot(DeviceInfo Device, IReadOnlyList<SensorReading> Readings, DateTimeOffset ReadAt, bool Stale);

public record Snapshot(IReadOnlyList<DeviceSnapshot> Devices, bool DriverAvailable);
