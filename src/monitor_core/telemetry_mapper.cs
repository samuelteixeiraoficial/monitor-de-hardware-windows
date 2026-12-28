namespace MonitorCore;

public static class TelemetryMapper
{
    public const int MaxHistorySec = 900;
    public const int MaxHistoryPoints = MaxHistorySec + 1;
    public const double MinValidTempC = 0.0;
    public const double MaxValidTempC = 150.0;
    private const double BytesPerGiB = 1024.0 * 1024.0 * 1024.0;
    private const double BytesPerGB = 1000.0 * 1000.0 * 1000.0;

    public static double? SanitizeTemp(double? value)
    {
        if (!value.HasValue || !double.IsFinite(value.Value))
            return null;
        double v = value.Value;
        if (v <= MinValidTempC || v >= MaxValidTempC)
            return null;
        return Math.Round(v, 1);
    }

    public static double? SanitizePercent(double? value)
    {
        if (!value.HasValue || !double.IsFinite(value.Value))
            return null;
        return Math.Round(Math.Clamp(value.Value, 0.0, 100.0), 1);
    }

    public static double? SanitizeNonNegative(double? value, int digits = 2)
    {
        if (!value.HasValue || !double.IsFinite(value.Value) || value.Value < 0.0)
            return null;
        return Math.Round(value.Value, digits);
    }

    public static double? MibToGib(double? mib) =>
        mib.HasValue && double.IsFinite(mib.Value) && mib.Value >= 0.0
            ? Math.Round(mib.Value / 1024.0, 2)
            : null;

    public static double? BytesToGib(double? bytes) =>
        bytes.HasValue && double.IsFinite(bytes.Value) && bytes.Value >= 0.0
            ? Math.Round(bytes.Value / BytesPerGiB, 2)
            : null;

    public static double BytesToDecimalGb(double bytes) =>
        double.IsFinite(bytes) && bytes > 0.0
            ? Math.Round(bytes / BytesPerGB, 2)
            : 0.0;

    public static RawGpuReading? SelectPrimaryGpu(IReadOnlyList<RawGpuReading> gpus)
    {
        if (gpus.Count == 0)
            return null;

        return gpus
            .OrderBy(g => g.IsIntegrated ? 1 : 0)
            .ThenByDescending(g => g.VramTotalMiB.HasValue && double.IsFinite(g.VramTotalMiB.Value) ? g.VramTotalMiB.Value : -1.0)
            .ThenByDescending(CountPopulatedGpuFields)
            .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
            .First();
    }

    private static int CountPopulatedGpuFields(RawGpuReading g)
    {
        int count = 0;
        if (SanitizePercent(g.LoadPercent).HasValue) count++;
        if (SanitizeTemp(g.CoreTempC).HasValue) count++;
        if (SanitizeNonNegative(g.PowerWatts, 1).HasValue) count++;
        if (MibToGib(g.VramTotalMiB) is > 0) count++;
        return count;
    }

    public static (SamplePayload Sample, HistoryPoint Point) Map(RawSystemSnapshot raw, double nowUnixSeconds)
    {
        double ts = double.IsFinite(nowUnixSeconds) ? Math.Round(nowUnixSeconds, 3) : 0.0;
        double? cpuLoad = SanitizePercent(raw.CpuLoadPercent);
        double? cpuTemp = SanitizeTemp(raw.CpuTempC);

        RawGpuReading? gpu = SelectPrimaryGpu(raw.Gpus);
        double? gpuLoad = gpu is null ? null : SanitizePercent(gpu.LoadPercent);
        double? gpuTemp = gpu is null ? null : SanitizeTemp(gpu.CoreTempC);
        double? gpuMemTemp = gpu is null ? null : SanitizeTemp(gpu.MemoryTempC);
        double? gpuPower = gpu is null ? null : SanitizeNonNegative(gpu.PowerWatts, 1);

        double? vramTotalRaw = gpu is null ? null : MibToGib(gpu.VramTotalMiB);
        double? vramUsedRaw = gpu is null ? null : MibToGib(gpu.VramUsedMiB);
        double? vramTotal = vramTotalRaw is > 0 ? vramTotalRaw : null;
        double? vramUsed = vramTotal.HasValue && vramUsedRaw.HasValue
            ? Math.Clamp(vramUsedRaw.Value, 0.0, vramTotal.Value)
            : null;

        double? ramTotalRaw = BytesToGib(raw.RamTotalBytes);
        double? ramUsedRaw = BytesToGib(raw.RamUsedBytes);
        double? ramTotal = ramTotalRaw is > 0 ? ramTotalRaw : null;
        double? ramUsed = ramTotal.HasValue && ramUsedRaw.HasValue
            ? Math.Clamp(ramUsedRaw.Value, 0.0, ramTotal.Value)
            : null;

        var sensors = new List<SensorDef>
        {
            new("cpu", "Processador", 25, 95, 66, 79, cpuTemp.HasValue),
            new("gpu", "Placa de Vídeo", 25, 92, 65, 78, gpuTemp.HasValue),
            new("gpu_mem", "Memória da GPU", 28, 98, 68, 80, gpuMemTemp.HasValue),
        };
        var temps = new Dictionary<string, double?>(StringComparer.Ordinal)
        {
            ["cpu"] = cpuTemp,
            ["gpu"] = gpuTemp,
            ["gpu_mem"] = gpuMemTemp,
        };

        AppendDimmSensors(raw.Dimms, sensors, temps);
        Dictionary<string, string> diskSensorMap = AppendStorageSensors(raw.StorageTemps, raw.Drives, sensors, temps);
        List<DriveReading> drives = BuildDrives(raw.Drives, diskSensorMap);

        var live = new LiveTelemetry(
            Cpu: cpuLoad,
            Gpu: gpuLoad,
            GpuPower: gpuPower,
            VramUsedGb: vramUsed,
            VramTotalGb: vramTotal,
            RamUsedGb: ramUsed,
            RamTotalGb: ramTotal,
            Temps: temps);

        var sample = new SamplePayload("sample", ts, live, sensors, drives);
        var point = new HistoryPoint(ts, cpuLoad, cpuTemp, gpuLoad, gpuTemp, gpuPower);
        return (sample, point);
    }

    private static void AppendDimmSensors(
        IReadOnlyList<RawDimmTemp> dimms,
        List<SensorDef> sensors,
        Dictionary<string, double?> temps)
    {
        var deduped = new SortedDictionary<string, RawDimmTemp>(StringComparer.OrdinalIgnoreCase);
        foreach (RawDimmTemp dimm in dimms)
        {
            if (!string.IsNullOrWhiteSpace(dimm.StableKey) && !deduped.ContainsKey(dimm.StableKey))
                deduped[dimm.StableKey] = dimm;
        }

        int idx = 0;
        foreach (RawDimmTemp dimm in deduped.Values)
        {
            idx++;
            string sid = $"ram_dimm_{idx}";
            string name = deduped.Count == 1 ? "Memória RAM" : $"Memória RAM — Módulo {idx}";
            double? temp = SanitizeTemp(dimm.TempC);
            sensors.Add(new SensorDef(sid, name, 25, 85, 55, 70, temp.HasValue));
            temps[sid] = temp;
        }
    }

    private static Dictionary<string, string> AppendStorageSensors(
        IReadOnlyList<RawStorageTemp> storageTemps,
        IReadOnlyList<RawDriveVolume> drives,
        List<SensorDef> sensors,
        Dictionary<string, double?> temps)
    {
        var byKey = new Dictionary<string, RawStorageTemp>(StringComparer.OrdinalIgnoreCase);
        foreach (RawStorageTemp st in storageTemps)
        {
            if (!string.IsNullOrWhiteSpace(st.PhysicalDiskKey) && !byKey.ContainsKey(st.PhysicalDiskKey))
                byKey[st.PhysicalDiskKey] = st;
        }

        string? systemDiskKey = drives
            .FirstOrDefault(d => d.IsSystemVolume && !string.IsNullOrWhiteSpace(d.PhysicalDiskKey))
            ?.PhysicalDiskKey;

        List<RawStorageTemp> ordered = byKey.Values
            .OrderBy(s => systemDiskKey is not null && string.Equals(s.PhysicalDiskKey, systemDiskKey, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(s => s.IsNvme ? 0 : 1)
            .ThenBy(s => s.PhysicalDiskKey, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var diskToSensor = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? primaryKey = systemDiskKey is not null && byKey.ContainsKey(systemDiskKey)
            ? systemDiskKey
            : ordered.FirstOrDefault()?.PhysicalDiskKey;

        int secondaryCount = 0;
        foreach (RawStorageTemp st in ordered)
        {
            string sid;
            string label;
            string kindLabel = st.IsNvme ? "SSD" : "Unidade";
            if (primaryKey is not null && string.Equals(st.PhysicalDiskKey, primaryKey, StringComparison.OrdinalIgnoreCase))
            {
                sid = "ssd_main";
                label = $"{kindLabel} Principal";
            }
            else
            {
                secondaryCount++;
                sid = $"ssd_secondary_{secondaryCount}";
                label = ordered.Count == 2 ? $"{kindLabel} Secundário" : $"{kindLabel} Secundário {secondaryCount}";
            }

            double? temp = SanitizeTemp(st.TempC);
            diskToSensor[st.PhysicalDiskKey] = sid;
            sensors.Add(new SensorDef(sid, label, 22, 78, 52, 64, temp.HasValue));
            temps[sid] = temp;
        }

        return diskToSensor;
    }

    private static List<DriveReading> BuildDrives(
        IReadOnlyList<RawDriveVolume> rawDrives,
        Dictionary<string, string> diskSensorMap)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var ordered = rawDrives
            .Where(d => !string.IsNullOrWhiteSpace(d.VolumeId) && double.IsFinite(d.TotalBytes) && d.TotalBytes > 0)
            .OrderBy(d => d.IsSystemVolume ? 0 : 1)
            .ThenBy(d => d.VolumeId, StringComparer.OrdinalIgnoreCase);

        var result = new List<DriveReading>();
        int idx = 0;
        foreach (RawDriveVolume d in ordered)
        {
            if (!seen.Add(d.VolumeId))
                continue;

            idx++;
            double totalGb = BytesToDecimalGb(d.TotalBytes);
            double usedGb = Math.Clamp(BytesToDecimalGb(Math.Max(0.0, d.UsedBytes)), 0.0, totalGb);
            string id = d.IsSystemVolume ? "drive_sys" : $"drive_vol_{idx}";
            string name = d.IsSystemVolume
                ? "Sistema e Aplicativos"
                : (string.IsNullOrWhiteSpace(d.Label) ? d.VolumeId.TrimEnd('\\') : $"{d.Label} ({d.VolumeId.TrimEnd('\\')})");
            string role = d.IsSystemVolume
                ? (d.IsNvme ? "SSD Principal" : "Unidade Principal")
                : (d.IsNvme ? "SSD Secundário" : "Unidade Local");
            string? sensorId = !string.IsNullOrWhiteSpace(d.PhysicalDiskKey) && diskSensorMap.TryGetValue(d.PhysicalDiskKey, out string? mapped)
                ? mapped
                : null;

            result.Add(new DriveReading(id, name, role, usedGb, totalGb, sensorId));
        }

        return result;
    }
}
