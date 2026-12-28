using System.Text.Json.Serialization;

namespace MonitorCore;

public sealed record SensorDef(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("min_scale")] double MinScale,
    [property: JsonPropertyName("max_scale")] double MaxScale,
    [property: JsonPropertyName("warm_at")] double WarmAt,
    [property: JsonPropertyName("hot_at")] double HotAt,
    [property: JsonPropertyName("available")] bool Available);

public sealed record DriveReading(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("used_gb")] double UsedGb,
    [property: JsonPropertyName("total_gb")] double TotalGb,
    [property: JsonPropertyName("sensor_id")] string? SensorId);

public sealed record LiveTelemetry(
    [property: JsonPropertyName("cpu")] double? Cpu,
    [property: JsonPropertyName("gpu")] double? Gpu,
    [property: JsonPropertyName("gpu_power")] double? GpuPower,
    [property: JsonPropertyName("vram_used_gb")] double? VramUsedGb,
    [property: JsonPropertyName("vram_total_gb")] double? VramTotalGb,
    [property: JsonPropertyName("ram_used_gb")] double? RamUsedGb,
    [property: JsonPropertyName("ram_total_gb")] double? RamTotalGb,
    [property: JsonPropertyName("temps")] Dictionary<string, double?> Temps);

public sealed record HistoryPoint(
    [property: JsonPropertyName("ts")] double Ts,
    [property: JsonPropertyName("cpu")] double? Cpu,
    [property: JsonPropertyName("cpu_temp")] double? CpuTemp,
    [property: JsonPropertyName("gpu")] double? Gpu,
    [property: JsonPropertyName("gpu_temp")] double? GpuTemp,
    [property: JsonPropertyName("gpu_power")] double? GpuPower);

public sealed record SamplePayload(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("ts")] double Ts,
    [property: JsonPropertyName("live")] LiveTelemetry Live,
    [property: JsonPropertyName("sensors")] IReadOnlyList<SensorDef> Sensors,
    [property: JsonPropertyName("drives")] IReadOnlyList<DriveReading> Drives);

public sealed record SnapshotPayload(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("max_history_sec")] int MaxHistorySec,
    [property: JsonPropertyName("latest")] SamplePayload? Latest,
    [property: JsonPropertyName("history")] IReadOnlyList<HistoryPoint> History);

public sealed record RawGpuReading(
    string Name,
    bool IsIntegrated,
    double? LoadPercent,
    double? CoreTempC,
    double? MemoryTempC,
    double? PowerWatts,
    double? VramUsedMiB,
    double? VramTotalMiB);

public sealed record RawDimmTemp(string StableKey, double? TempC);

public sealed record RawStorageTemp(
    string PhysicalDiskKey,
    string DisplayName,
    bool IsNvme,
    double? TempC);

public sealed record RawDriveVolume(
    string VolumeId,
    string Label,
    bool IsSystemVolume,
    double UsedBytes,
    double TotalBytes,
    string? PhysicalDiskKey,
    bool IsNvme);

public sealed record RawSystemSnapshot(
    double? CpuLoadPercent,
    double? CpuTempC,
    double? RamUsedBytes,
    double? RamTotalBytes,
    IReadOnlyList<RawGpuReading> Gpus,
    IReadOnlyList<RawDimmTemp> Dimms,
    IReadOnlyList<RawStorageTemp> StorageTemps,
    IReadOnlyList<RawDriveVolume> Drives);

public interface ITelemetryProvider : IDisposable
{
    RawSystemSnapshot Read();
}

public enum PawnIoState
{
    Ready,
    NotInstalled,
    DeviceUnavailable,
}

public sealed record PawnIoStatus(PawnIoState State, string? InstalledVersion);
