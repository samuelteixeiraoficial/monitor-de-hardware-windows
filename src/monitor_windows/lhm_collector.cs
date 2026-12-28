using System.Runtime.InteropServices;
using LibreHardwareMonitor.Hardware;
using MonitorCore;

namespace MonitorWindows;

internal sealed class LhmCollector : ITelemetryProvider
{
    private const double BytesPerGiB = 1024.0 * 1024.0 * 1024.0;
    private readonly Computer _computer;
    private readonly DiskMapper _diskMapper = new();
    private bool _disposed;

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint dwLength;
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);

    public LhmCollector()
    {
        _computer = new Computer
        {
            IsCpuEnabled = true,
            IsGpuEnabled = true,
            IsMemoryEnabled = true,
            IsMotherboardEnabled = false,
            IsStorageEnabled = true,
            IsBatteryEnabled = false,
            IsControllerEnabled = false,
            IsNetworkEnabled = false,
            IsPsuEnabled = false,
            IsPowerMonitorEnabled = false,
        };
        _computer.Open();
    }

    public RawSystemSnapshot Read()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        double? cpuLoad = null;
        double? cpuTemp = null;
        double? ramUsedBytes = null;
        double? ramTotalBytes = null;
        var gpus = new List<RawGpuReading>();
        var dimms = new List<RawDimmTemp>();
        var storageHardware = new List<IHardware>();

        foreach (IHardware hw in _computer.Hardware)
        {
            UpdateRecursive(hw);

            switch (hw.HardwareType)
            {
                case HardwareType.Cpu:
                    if (!cpuLoad.HasValue)
                        cpuLoad = FindSensor(hw, SensorType.Load, "CPU Total");
                    if (!cpuTemp.HasValue)
                        cpuTemp = FindPreferredCpuTemp(hw);
                    break;

                case HardwareType.GpuNvidia:
                case HardwareType.GpuAmd:
                case HardwareType.GpuIntel:
                    gpus.Add(ReadGpu(hw));
                    break;

                case HardwareType.Memory:
                    CollectMemory(hw, ref ramUsedBytes, ref ramTotalBytes, dimms);
                    break;

                case HardwareType.Storage:
                    storageHardware.Add(hw);
                    break;
            }
        }

        if (!ramTotalBytes.HasValue || ramTotalBytes <= 0)
            ReadOsMemoryFallback(ref ramUsedBytes, ref ramTotalBytes);

        (List<RawStorageTemp> storageTemps, List<RawDriveVolume> drives) = _diskMapper.Map(storageHardware);

        return new RawSystemSnapshot(
            CpuLoadPercent: cpuLoad,
            CpuTempC: cpuTemp,
            RamUsedBytes: ramUsedBytes,
            RamTotalBytes: ramTotalBytes,
            Gpus: gpus,
            Dimms: dimms,
            StorageTemps: storageTemps,
            Drives: drives);
    }

    private static void UpdateRecursive(IHardware hw)
    {
        try
        {
            hw.Update();
            foreach (IHardware sub in hw.SubHardware)
                UpdateRecursive(sub);
        }
        catch
        {
            // Keep remaining sensors live if a single hardware provider errors out.
        }
    }

    private static double? FindSensor(IHardware hw, SensorType type, params string[] preferredNames)
    {
        foreach (string name in preferredNames)
        {
            ISensor? exact = hw.Sensors.FirstOrDefault(s =>
                s.SensorType == type
                && s.Value.HasValue
                && string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            if (exact?.Value is float v && double.IsFinite(v))
                return v;
        }
        return null;
    }

    private static double? FindPreferredCpuTemp(IHardware hw)
    {
        double? preferred = FindSensor(
            hw,
            SensorType.Temperature,
            "CPU Package",
            "Core (Tctl/Tdie)",
            "Core (Tdie)",
            "Core (Tctl)",
            "Core Average",
            "Core Max");
        if (preferred.HasValue)
            return preferred;

        return hw.Sensors
            .Where(s => s.SensorType == SensorType.Temperature && s.Value.HasValue && double.IsFinite(s.Value.Value))
            .Select(s => (double?)s.Value!.Value)
            .FirstOrDefault();
    }

    private static RawGpuReading ReadGpu(IHardware hw)
    {
        bool isIntegrated = hw.HardwareType == HardwareType.GpuIntel
            && !hw.Name.Contains("Arc", StringComparison.OrdinalIgnoreCase)
            && !hw.Name.Contains("Flex", StringComparison.OrdinalIgnoreCase);

        double? load = FindSensor(hw, SensorType.Load, "GPU Core", "D3D 3D");
        double? coreTemp = FindSensor(hw, SensorType.Temperature, "GPU Core", "GPU Hot Spot");
        double? memTemp = FindSensor(hw, SensorType.Temperature, "GPU Memory Junction", "GPU Memory");
        double? power = FindSensor(hw, SensorType.Power, "GPU Package", "GPU Power", "GPU PPT", "GPU Core");
        double? vramUsed = FindSensor(hw, SensorType.SmallData, "GPU Memory Used", "D3D Dedicated Memory Used");
        double? vramTotal = FindSensor(hw, SensorType.SmallData, "GPU Memory Total", "D3D Dedicated Memory Total");

        if (hw.HardwareType == HardwareType.GpuAmd && hw.Name.Contains("Radeon(TM) Graphics", StringComparison.OrdinalIgnoreCase))
            isIntegrated = true;

        return new RawGpuReading(
            Name: hw.Name,
            IsIntegrated: isIntegrated,
            LoadPercent: load,
            CoreTempC: coreTemp,
            MemoryTempC: memTemp,
            PowerWatts: power,
            VramUsedMiB: vramUsed,
            VramTotalMiB: vramTotal);
    }

    private static void CollectMemory(
        IHardware hw,
        ref double? ramUsedBytes,
        ref double? ramTotalBytes,
        List<RawDimmTemp> dimms)
    {
        double? usedGiB = FindSensor(hw, SensorType.Data, "Memory Used");
        double? availGiB = FindSensor(hw, SensorType.Data, "Memory Available");
        if (usedGiB.HasValue && availGiB.HasValue && (usedGiB.Value + availGiB.Value) > 0)
        {
            ramUsedBytes = usedGiB.Value * BytesPerGiB;
            ramTotalBytes = (usedGiB.Value + availGiB.Value) * BytesPerGiB;
        }

        foreach (ISensor s in hw.Sensors)
        {
            if (s.SensorType == SensorType.Temperature && s.Value.HasValue && double.IsFinite(s.Value.Value))
                dimms.Add(new RawDimmTemp($"{hw.Identifier}/{s.Identifier}", s.Value.Value));
        }
    }

    private static void ReadOsMemoryFallback(ref double? ramUsedBytes, ref double? ramTotalBytes)
    {
        var status = new MemoryStatusEx { dwLength = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        if (GlobalMemoryStatusEx(ref status) && status.ullTotalPhys > 0)
        {
            ramTotalBytes = status.ullTotalPhys;
            ramUsedBytes = status.ullTotalPhys >= status.ullAvailPhys
                ? status.ullTotalPhys - status.ullAvailPhys
                : 0.0;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        try
        {
            _computer.Close();
        }
        catch
        {
            // Ignore close errors during shutdown.
        }
    }
}
