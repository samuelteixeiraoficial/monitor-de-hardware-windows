using MonitorCore;
using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace MonitorWindows;

internal static class PawnIoProbe
{
    public const string OfficialReleasesUrl = "https://github.com/namazso/PawnIO.Setup/releases/latest";
    private const string UninstallKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO";
    private const string DevicePath = @"\\?\GLOBALROOT\Device\PawnIO";
    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint OpenExisting = 3;
    private const uint FileAttributeNormal = 0x00000080;
    private static readonly IntPtr InvalidHandleValue = new(-1);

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
    private static extern bool CloseHandle(IntPtr hObject);

    public static PawnIoStatus Inspect()
    {
        string? installedVersion = ReadInstalledVersion();
        bool deviceAccessible = CanOpenDevice();

        if (deviceAccessible)
            return new PawnIoStatus(PawnIoState.Ready, installedVersion);

        if (!string.IsNullOrWhiteSpace(installedVersion))
            return new PawnIoStatus(PawnIoState.DeviceUnavailable, installedVersion);

        return new PawnIoStatus(PawnIoState.NotInstalled, null);
    }

    private static string? ReadInstalledVersion()
    {
        try
        {
            using RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using RegistryKey? subKey = baseKey.OpenSubKey(UninstallKeyPath);
            return subKey?.GetValue("DisplayVersion") as string;
        }
        catch
        {
            return null;
        }
    }

    private static bool CanOpenDevice()
    {
        IntPtr handle = CreateFileW(
            DevicePath,
            GenericRead | GenericWrite,
            FileShareRead | FileShareWrite,
            IntPtr.Zero,
            OpenExisting,
            FileAttributeNormal,
            IntPtr.Zero);

        if (handle == InvalidHandleValue || handle == IntPtr.Zero)
            return false;

        CloseHandle(handle);
        return true;
    }
}
