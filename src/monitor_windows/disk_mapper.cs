using System.Management;
using System.Runtime.InteropServices;
using LibreHardwareMonitor.Hardware;
using MonitorCore;

namespace MonitorWindows;

internal sealed class DiskMapper
{
    private const uint IoctlStorageGetDeviceNumber = 0x002D1080;
    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint OpenExisting = 3;
    private static readonly IntPtr InvalidHandleValue = new(-1);

    [StructLayout(LayoutKind.Sequential)]
    private struct StorageDeviceNumber
    {
        public uint DeviceType;
        public uint DeviceNumber;
        public uint PartitionNumber;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        IntPtr hDevice,
        uint dwIoControlCode,
        IntPtr lpInBuffer,
        uint nInBufferSize,
        out StorageDeviceNumber lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr hObject);

    private string _lastVolumeSignature = "";
    private Dictionary<string, (uint? DiskIndex, bool IsNvme)> _volumeInfo = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<uint, (string Model, bool IsNvme)> _diskModels = [];

    public (List<RawStorageTemp> StorageTemps, List<RawDriveVolume> Drives) Map(IReadOnlyList<IHardware> storageHardware)
    {
        string systemDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
        bool enumerationOk = true;
        DriveInfo[] rawDrives;
        try
        {
            rawDrives = DriveInfo.GetDrives();
        }
        catch
        {
            rawDrives = [];
            enumerationOk = false;
        }

        var fixedDriveList = new List<(DriveInfo Drive, string Name)>();
        foreach (DriveInfo d in rawDrives)
        {
            try
            {
                if (d.DriveType == DriveType.Fixed && d.IsReady)
                    fixedDriveList.Add((d, d.Name));
            }
            catch
            {
                enumerationOk = false;
            }
        }

        DriveInfo[] fixedDrives = fixedDriveList
            .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
            .Select(entry => entry.Drive)
            .ToArray();

        if (enumerationOk)
        {
            string sig = string.Join("|", fixedDriveList
                .OrderBy(entry => entry.Name, StringComparer.OrdinalIgnoreCase)
                .Select(entry => entry.Name));
            if (!string.Equals(sig, _lastVolumeSignature, StringComparison.Ordinal))
            {
                _lastVolumeSignature = sig;
                RefreshTopology(fixedDrives);
            }
        }

        // Map unique model names -> physical disk key; duplicate models stay ambiguous (null).
        var modelCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach ((string Model, bool _) info in _diskModels.Values)
        {
            string norm = NormalizeModel(info.Model);
            if (!string.IsNullOrEmpty(norm))
                modelCounts[norm] = modelCounts.TryGetValue(norm, out int c) ? c + 1 : 1;
        }

        var lhmModelCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (IHardware hw in storageHardware)
        {
            string norm = NormalizeModel(hw.Name);
            if (!string.IsNullOrEmpty(norm))
                lhmModelCounts[norm] = lhmModelCounts.TryGetValue(norm, out int c) ? c + 1 : 1;
        }

        var uniqueModelToDiskKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<uint, (string Model, bool IsNvme)> kv in _diskModels)
        {
            string norm = NormalizeModel(kv.Value.Model);
            if (!string.IsNullOrEmpty(norm)
                && modelCounts.GetValueOrDefault(norm) == 1
                && lhmModelCounts.GetValueOrDefault(norm) == 1)
            {
                uniqueModelToDiskKey[norm] = $"disk_{kv.Key}";
            }
        }

        var storageTemps = new List<RawStorageTemp>();
        foreach (IHardware hw in storageHardware)
        {
            string norm = NormalizeModel(hw.Name);
            string diskKey = uniqueModelToDiskKey.TryGetValue(norm, out string? mappedKey)
                ? mappedKey
                : $"lhm_{hw.Identifier}";
            bool isNvme = hw.Identifier.ToString().Contains("nvme", StringComparison.OrdinalIgnoreCase)
                || hw.Name.Contains("NVMe", StringComparison.OrdinalIgnoreCase);
            double? temp = ReadStorageTemp(hw);
            storageTemps.Add(new RawStorageTemp(diskKey, hw.Name, isNvme, temp));
        }

        var drives = new List<RawDriveVolume>();
        foreach (DriveInfo drive in fixedDrives)
        {
            double totalBytes;
            double freeBytes;
            string label;
            try
            {
                totalBytes = drive.TotalSize;
                freeBytes = drive.AvailableFreeSpace;
                label = drive.VolumeLabel ?? "";
            }
            catch
            {
                continue;
            }

            if (totalBytes <= 0)
                continue;

            bool isSystem = string.Equals(drive.Name, systemDrive, StringComparison.OrdinalIgnoreCase);
            string? diskKey = null;
            bool isNvme = false;
            if (_volumeInfo.TryGetValue(drive.Name, out (uint? DiskIndex, bool IsNvme) vi) && vi.DiskIndex.HasValue)
            {
                isNvme = vi.IsNvme;
                string candidateKey = $"disk_{vi.DiskIndex.Value}";
                if (storageTemps.Any(s => string.Equals(s.PhysicalDiskKey, candidateKey, StringComparison.OrdinalIgnoreCase)))
                    diskKey = candidateKey;
            }

            drives.Add(new RawDriveVolume(
                VolumeId: drive.Name,
                Label: label,
                IsSystemVolume: isSystem,
                UsedBytes: Math.Max(0.0, totalBytes - freeBytes),
                TotalBytes: totalBytes,
                PhysicalDiskKey: diskKey,
                IsNvme: isNvme));
        }

        return (storageTemps, drives);
    }

    private void RefreshTopology(DriveInfo[] fixedDrives)
    {
        var newModels = new Dictionary<uint, (string Model, bool IsNvme)>();
        try
        {
            using var searcher = new ManagementObjectSearcher("SELECT Index, Model, InterfaceType FROM Win32_DiskDrive");
            using ManagementObjectCollection results = searcher.Get();
            foreach (ManagementBaseObject obj in results)
            {
                if (obj["Index"] is not null && uint.TryParse(obj["Index"].ToString(), out uint idx))
                {
                    string model = obj["Model"]?.ToString() ?? "";
                    string iface = obj["InterfaceType"]?.ToString() ?? "";
                    bool isNvme = model.Contains("NVMe", StringComparison.OrdinalIgnoreCase)
                        || iface.Contains("NVMe", StringComparison.OrdinalIgnoreCase);
                    newModels[idx] = (model, isNvme);
                }
            }
        }
        catch
        {
            // Keep honest null mapping if WMI is unavailable.
        }

        _diskModels = newModels;
        var newVols = new Dictionary<string, (uint? DiskIndex, bool IsNvme)>(StringComparer.OrdinalIgnoreCase);
        foreach (DriveInfo drive in fixedDrives)
        {
            uint? devNum = TryGetPhysicalDiskIndex(drive.Name);
            bool isNvme = devNum.HasValue && _diskModels.TryGetValue(devNum.Value, out (string _, bool Flag) m) && m.Flag;
            newVols[drive.Name] = (devNum, isNvme);
        }
        _volumeInfo = newVols;
    }

    private static uint? TryGetPhysicalDiskIndex(string driveRoot)
    {
        string letter = driveRoot.TrimEnd('\\');
        if (letter.Length != 2 || letter[1] != ':')
            return null;

        IntPtr handle = CreateFileW(
            $@"\\.\{letter}",
            0,
            FileShareRead | FileShareWrite,
            IntPtr.Zero,
            OpenExisting,
            0,
            IntPtr.Zero);

        if (handle == InvalidHandleValue || handle == IntPtr.Zero)
            return null;

        try
        {
            bool ok = DeviceIoControl(
                handle,
                IoctlStorageGetDeviceNumber,
                IntPtr.Zero,
                0,
                out StorageDeviceNumber devNum,
                (uint)Marshal.SizeOf<StorageDeviceNumber>(),
                out _,
                IntPtr.Zero);

            return ok ? devNum.DeviceNumber : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private static double? ReadStorageTemp(IHardware hw)
    {
        ISensor? best = hw.Sensors
            .Where(s => s.SensorType == SensorType.Temperature && s.Value.HasValue)
            .OrderBy(s => s.Name.Contains("Composite", StringComparison.OrdinalIgnoreCase) ? 0
                : s.Name.Equals("Temperature", StringComparison.OrdinalIgnoreCase) ? 1
                : 2)
            .FirstOrDefault();

        return best?.Value;
    }

    private static string NormalizeModel(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "";
        return string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }
}
