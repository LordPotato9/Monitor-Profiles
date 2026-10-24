using System.Runtime.InteropServices;

namespace MonitorTool.Core.Native;

/// <summary>The GDI "display device" entry returned by <c>EnumDisplayDevices</c>.</summary>
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct DisplayDevice
{
    public int Cb;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
    public int StateFlags;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
}

[Flags]
public enum DisplayDeviceFlags : uint
{
    None = 0,
    GetDeviceInterfaceName = 0x00000001,
}

public static class DisplayDeviceState
{
    public const int AttachedToDesktop = 0x00000001;
    public const int PrimaryDevice = 0x00000002;
    public const int DisplayDevice = 0x00000004;
    public const int GraphicsVgaCompatible = 0x00000020;
}

/// <summary>Native <c>DEVMODEW</c> structure.</summary>
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct DevMode
{
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
    public ushort SpecVersion;
    public ushort DriverVersion;
    public ushort Size;
    public ushort DriverExtra;
    public uint Fields;
    public int PositionX;
    public int PositionY;
    public uint DisplayOrientation;
    public uint DisplayFixedOutput;
    public short Color;
    public short Duplex;
    public short YResolution;
    public short TTOption;
    public short Collate;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string FormName;
    public ushort LogPixels;
    public uint BitsPerPel;
    public uint PelsWidth;
    public uint PelsHeight;
    public uint DisplayFlags;
    public uint DisplayFrequency;
    public uint IcmMethod;
    public uint IcmIntent;
    public uint MediaType;
    public uint DitherType;
    public uint Reserved1;
    public uint Reserved2;
    public uint PanningWidth;
    public uint PanningHeight;
}

public static class DevModeFields
{
    public const uint Orientation = 0x00000001;
    public const uint Position = 0x00000002;
    public const uint PositionX = 0x00000008;
    public const uint PositionY = 0x00000010;
    public const uint BitsPerPel = 0x00000040;
    public const uint PelsWidth = 0x00008000;
    public const uint PelsHeight = 0x00010000;
    public const uint DisplayFrequency = 0x00040000;
}

public static class ChangeDisplaySettingsFlags
{
    /// <summary>Apply the mode to the current session.</summary>
    public const uint Apply = 0;

    /// <summary>Save the mode in the user profile so it survives a reboot.</summary>
    public const uint UpdateRegistry = 0x00000001;

    /// <summary>Broadcast the change to other users. Requires elevation.</summary>
    public const uint Global = 0x00000008;

    public const uint Test = 0x00000010;
}

public static class EnumDisplaySettingsFlags
{
    public const uint NoSpecified = 0;
    public const uint Primary = 0x00000001;
    public const uint CurrentSettings = 0x00000002;
    public const uint Registry = 0x00000004;
}

public static class GdiDisplayApi
{
    public const int DispChangeSuccessful = 0;
    public const int DispChangeRestarts = 1;
    public const int DispChangeFailed = -1;

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool EnumDisplayDevices(
        string? deviceName,
        uint deviceNum,
        ref DisplayDevice displayDevice,
        DisplayDeviceFlags flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern bool EnumDisplaySettingsEx(
        string? deviceName,
        uint modeNum,
        ref DevMode devMode,
        uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    public static extern int ChangeDisplaySettingsEx(
        string? deviceName,
        ref DevMode devMode,
        IntPtr hwnd,
        uint flags,
        IntPtr lParam);

    /// <summary>Enumerates the GDI display adapters (<c>\\.\DISPLAY1</c>, <c>\\.\DISPLAY2</c>, ...).</summary>
    public static List<DisplayDevice> EnumAdapters()
    {
        var adapters = new List<DisplayDevice>();

        for (uint i = 0; ; i++)
        {
            var device = new DisplayDevice
            {
                Cb = Marshal.SizeOf<DisplayDevice>(),
                DeviceName = string.Empty,
                DeviceString = string.Empty,
                DeviceID = string.Empty,
                DeviceKey = string.Empty,
            };

            if (!EnumDisplayDevices(null, i, ref device, DisplayDeviceFlags.None))
            {
                break;
            }

            adapters.Add(device);
        }

        return adapters;
    }

    /// <summary>Enumerates the monitors attached to a GDI display adapter.</summary>
    public static List<DisplayDevice> EnumMonitors(string adapterDeviceName)
    {
        var monitors = new List<DisplayDevice>();

        for (uint i = 0; ; i++)
        {
            var device = new DisplayDevice
            {
                Cb = Marshal.SizeOf<DisplayDevice>(),
                DeviceName = string.Empty,
                DeviceString = string.Empty,
                DeviceID = string.Empty,
                DeviceKey = string.Empty,
            };

            if (!EnumDisplayDevices(adapterDeviceName, i, ref device, DisplayDeviceFlags.None))
            {
                break;
            }

            monitors.Add(device);
        }

        return monitors;
    }

    /// <summary>Reads the current mode of a monitor, addressed by adapter device name and monitor index.</summary>
    public static DevMode? GetCurrentSettings(string adapterDeviceName, uint monitorIndex)
    {
        var devMode = new DevMode
        {
            DeviceName = adapterDeviceName,
            FormName = string.Empty,
            Size = (ushort)Marshal.SizeOf<DevMode>(),
        };

        return EnumDisplaySettingsEx(adapterDeviceName, monitorIndex, ref devMode, EnumDisplaySettingsFlags.CurrentSettings)
            ? devMode
            : null;
    }

    /// <summary>Enumerates the modes a monitor supports.</summary>
    public static List<DevMode> EnumModes(string adapterDeviceName, uint monitorIndex)
    {
        var modes = new List<DevMode>();

        for (uint i = 0; ; i++)
        {
            var devMode = new DevMode
            {
                DeviceName = adapterDeviceName,
                FormName = string.Empty,
                Size = (ushort)Marshal.SizeOf<DevMode>(),
            };

            if (!EnumDisplaySettingsEx(adapterDeviceName, monitorIndex, ref devMode, EnumDisplaySettingsFlags.NoSpecified))
            {
                break;
            }

            modes.Add(devMode);
        }

        return modes;
    }

    /// <summary>Applies a mode to a monitor.</summary>
    public static int ChangeMode(string adapterDeviceName, uint monitorIndex, ref DevMode devMode, uint flags)
    {
        devMode.DeviceName = adapterDeviceName;
        devMode.Size = (ushort)Marshal.SizeOf<DevMode>();

        return ChangeDisplaySettingsEx(adapterDeviceName, ref devMode, IntPtr.Zero, flags, IntPtr.Zero);
    }
}
