using System.ComponentModel;
using System.Runtime.InteropServices;

namespace MonitorTool.Core.Native;

/// <summary>Locally unique identifier for a display adapter.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Luid : IEquatable<Luid>
{
    public uint LowPart;
    public int HighPart;

    public bool Equals(Luid other) => LowPart == other.LowPart && HighPart == other.HighPart;
    public override bool Equals(object? obj) => obj is Luid other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(LowPart, HighPart);
    public override string ToString() => $"0x{HighPart:X8}:0x{LowPart:X8}";
}

/// <summary>Ratio used for refresh rates and sync frequencies.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Rational
{
    public uint Numerator;
    public uint Denominator;

    public readonly double ToDouble() => Denominator == 0 ? 0d : Numerator / (double)Denominator;
}

/// <summary>A point in desktop coordinates.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct PointL
{
    public int X;
    public int Y;

    public override readonly string ToString() => $"{X},{Y}";
}

/// <summary>A rectangle in desktop coordinates.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct RectL
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;

    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;
}

/// <summary>A two dimensional region expressed as a size in pixels.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct Region2D
{
    public uint Cx;
    public uint Cy;
}

/// <summary>Detailed description of the video signal sent to a target.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct VideoSignalInfo
{
    public ulong PixelRate;
    public Rational HSyncFreq;
    public Rational VSyncFreq;
    public Region2D ActiveSize;
    public Region2D TotalSize;
    public uint VideoStandard;
    public uint ScanLineOrdering;
}

/// <summary>Placement and size of a source surface on the virtual desktop.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct SourceMode
{
    public uint Width;
    public uint Height;
    public uint PixelFormat;
    public PointL Position;
}

/// <summary>The mode a target is driven with.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct TargetMode
{
    public VideoSignalInfo TargetVideoSignalInfo;
}

/// <summary>Describes the desktop image shown by a virtual-aware path.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DesktopImageInfo
{
    public PointL PathSourceSize;
    public RectL DesktopImageRegion;
    public RectL DesktopImageClip;
}

/// <summary>Union payload of <see cref="ModeInfo"/>.</summary>
[StructLayout(LayoutKind.Explicit)]
public struct ModeInfoUnion
{
    [FieldOffset(0)] public TargetMode TargetMode;
    [FieldOffset(0)] public SourceMode SourceMode;
    [FieldOffset(0)] public DesktopImageInfo DesktopImageInfo;
}

public enum ModeInfoType : uint
{
    Source = 1,
    Target = 2,
    DesktopImage = 3,
}

/// <summary>One entry of the display configuration mode table.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct ModeInfo
{
    public ModeInfoType InfoType;
    public uint Id;
    public Luid AdapterId;
    public ModeInfoUnion Payload;
}

/// <summary>
/// Source half of a display path. <see cref="ModeInfoIdx"/> is a union:
/// the low 16 bits are the clone group id and the high 16 bits the source mode index
/// when the path is virtual-mode aware, otherwise the whole value is the mode index.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct PathSourceInfo
{
    public Luid AdapterId;
    public uint Id;
    public uint ModeInfoIdx;
    public uint StatusFlags;

    public uint CloneGroupId
    {
        readonly get => ModeInfoIdx & 0xFFFF;
        set => ModeInfoIdx = (ModeInfoIdx & 0xFFFF0000) | (value & 0xFFFF);
    }

    public uint SourceModeInfoIdx
    {
        readonly get => ModeInfoIdx >> 16;
        set => ModeInfoIdx = (ModeInfoIdx & 0x0000FFFF) | ((value & 0xFFFF) << 16);
    }
}

/// <summary>
/// Target half of a display path. <see cref="ModeInfoIdx"/> is a union:
/// the low 16 bits are the desktop image index and the high 16 bits the target mode index
/// when the path is virtual-mode aware, otherwise the whole value is the mode index.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct PathTargetInfo
{
    public Luid AdapterId;
    public uint Id;
    public uint ModeInfoIdx;
    public uint OutputTechnology;
    public uint Rotation;
    public uint Scaling;
    public Rational RefreshRate;
    public uint ScanLineOrdering;
    [MarshalAs(UnmanagedType.Bool)] public bool TargetAvailable;
    public uint StatusFlags;

    public uint DesktopModeInfoIdx
    {
        readonly get => ModeInfoIdx & 0xFFFF;
        set => ModeInfoIdx = (ModeInfoIdx & 0xFFFF0000) | (value & 0xFFFF);
    }

    public uint TargetModeInfoIdx
    {
        readonly get => ModeInfoIdx >> 16;
        set => ModeInfoIdx = (ModeInfoIdx & 0x0000FFFF) | ((value & 0xFFFF) << 16);
    }
}

[Flags]
public enum PathFlags : uint
{
    None = 0,
    Active = 0x00000001,
    SupportVirtualMode = 0x00000008,
    BoostRefreshRate = 0x00000010,
}

/// <summary>A connection between one source and one target.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct PathInfo
{
    public PathSourceInfo SourceInfo;
    public PathTargetInfo TargetInfo;
    public PathFlags Flags;

    public readonly bool IsActive => (Flags & PathFlags.Active) != 0;
    public readonly bool SupportsVirtualMode => (Flags & PathFlags.SupportVirtualMode) != 0;
}

public enum DeviceInfoType : uint
{
    GetSourceName = 1,
    GetTargetName = 2,
    GetTargetPreferredMode = 3,
    GetAdapterName = 4,
}

/// <summary>Common header of every <c>DisplayConfigGetDeviceInfo</c> request.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DeviceInfoHeader
{
    public DeviceInfoType Type;
    public uint Size;
    public Luid AdapterId;
    public uint Id;
}

/// <summary>Friendly name and EDID identity of a target (a monitor or a connector).</summary>
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct TargetDeviceName
{
    public DeviceInfoHeader Header;
    public uint Flags;
    public uint OutputTechnology;
    public ushort EdidManufactureId;
    public ushort EdidProductCodeId;
    public uint ConnectorInstance;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string MonitorFriendlyDeviceName;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string MonitorDevicePath;
}

/// <summary>Name of a source (a GDI display device such as <c>\\.\DISPLAY1</c>).</summary>
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct SourceDeviceName
{
    public DeviceInfoHeader Header;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
}

/// <summary>Name of an adapter.</summary>
[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct AdapterName
{
    public DeviceInfoHeader Header;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string AdapterDevicePath;
}

[Flags]
public enum QueryDisplayFlags : uint
{
    None = 0,
    AllPaths = 0x00000001,
    OnlyActivePaths = 0x00000002,
    DatabaseCurrent = 0x00000004,
    VirtualModeAware = 0x00000010,
    IncludeHmd = 0x00000020,
}

[Flags]
public enum SetDisplayConfigFlags : uint
{
    None = 0,
    TopologyInternal = 0x00000001,
    TopologyClone = 0x00000002,
    TopologyExtend = 0x00000004,
    TopologyExternal = 0x00000008,
    TopologySupplied = 0x00000010,
    UseSuppliedDisplayConfig = 0x00000020,
    Validate = 0x00000040,
    Apply = 0x00000080,
    NoOptimization = 0x00000100,
    SaveToDatabase = 0x00000200,
    AllowChanges = 0x00000400,
    PathPersistIfRequired = 0x00000800,
    ForceModeEnumeration = 0x00001000,
    AllowPathOrderChanges = 0x00002000,
    VirtualModeAware = 0x00008000,
}

public static class DisplayConfigApi
{
    public const uint PathModeIdxInvalid = 0xFFFFFFFF;
    public const uint PathSourceModeIdxInvalid = 0xFFFF;
    public const uint PathTargetModeIdxInvalid = 0xFFFF;
    public const uint PathDesktopImageIdxInvalid = 0xFFFF;
    public const uint PathCloneGroupInvalid = 0xFFFF;

    public const int ErrorSuccess = 0;
    public const int ErrorInsufficientBuffer = 122;

    [DllImport("user32.dll")]
    public static extern int GetDisplayConfigBufferSizes(
        QueryDisplayFlags flags,
        out uint numPathArrayElements,
        out uint numModeInfoArrayElements);

    [DllImport("user32.dll")]
    public static extern int QueryDisplayConfig(
        QueryDisplayFlags flags,
        ref uint numPathArrayElements,
        [Out] PathInfo[] pathArray,
        ref uint numModeInfoArrayElements,
        [Out] ModeInfo[] modeInfoArray,
        IntPtr currentTopologyId);

    [DllImport("user32.dll")]
    public static extern int SetDisplayConfig(
        uint numPathArrayElements,
        [In] PathInfo[]? pathArray,
        uint numModeInfoArrayElements,
        [In] ModeInfo[]? modeInfoArray,
        SetDisplayConfigFlags flags);

    [DllImport("user32.dll")]
    public static extern int QueryDisplayConfig(
        uint flags,
        ref uint numPathArrayElements,
        [Out] PathInfo[] pathArray,
        ref uint numModeInfoArrayElements,
        [Out] ModeInfo[] modeInfoArray,
        out uint topologyId);

    /// <summary>Reads the persisted display configuration from Windows' database.</summary>
    public static DisplayConfigSnapshot QueryDatabaseCurrent(out uint topologyId)
    {
        QueryDisplayFlags flags = QueryDisplayFlags.DatabaseCurrent | QueryDisplayFlags.VirtualModeAware;
        int error = GetDisplayConfigBufferSizes(flags, out uint pathCount, out uint modeCount);
        if (error != ErrorSuccess)
        {
            throw new Win32Exception(error, "GetDisplayConfigBufferSizes failed.");
        }

        var paths = new PathInfo[Math.Max(pathCount, 1)];
        var modes = new ModeInfo[Math.Max(modeCount, 1)];
        error = QueryDisplayConfig((uint)flags, ref pathCount, paths, ref modeCount, modes, out topologyId);
        if (error != ErrorSuccess)
        {
            throw new Win32Exception(error, "QueryDisplayConfig (database) failed.");
        }

        Array.Resize(ref paths, (int)pathCount);
        Array.Resize(ref modes, (int)modeCount);
        return new DisplayConfigSnapshot(paths, modes);
    }

    [DllImport("user32.dll")]
    public static extern int DisplayConfigGetDeviceInfo(ref TargetDeviceName requestPacket);

    [DllImport("user32.dll")]
    public static extern int DisplayConfigGetDeviceInfo(ref SourceDeviceName requestPacket);

    [DllImport("user32.dll")]
    public static extern int DisplayConfigGetDeviceInfo(ref AdapterName requestPacket);

    [DllImport("user32.dll", EntryPoint = "DisplayConfigGetDeviceInfo")]
    public static extern int DisplayConfigGetTargetPreferredMode(ref TargetPreferredMode requestPacket);

    /// <summary>Queries the display configuration, retrying when the topology changes mid-call.</summary>
    public static DisplayConfigSnapshot Query(QueryDisplayFlags flags)
    {
        uint pathCount;
        uint modeCount;

        for (int attempt = 0; attempt < 8; attempt++)
        {
            int error = GetDisplayConfigBufferSizes(flags, out pathCount, out modeCount);
            if (error != ErrorSuccess)
            {
                throw new Win32Exception(error, "GetDisplayConfigBufferSizes failed.");
            }

            var paths = new PathInfo[Math.Max(pathCount, 1)];
            var modes = new ModeInfo[Math.Max(modeCount, 1)];

            error = QueryDisplayConfig(flags, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
            if (error == ErrorSuccess)
            {
                Array.Resize(ref paths, (int)pathCount);
                Array.Resize(ref modes, (int)modeCount);
                return new DisplayConfigSnapshot(paths, modes);
            }

            if (error != ErrorInsufficientBuffer)
            {
                throw new Win32Exception(error, "QueryDisplayConfig failed.");
            }
        }

        throw new InvalidOperationException("The display configuration kept changing while it was being read.");
    }

    /// <summary>Reads the friendly name of a target.</summary>
    public static TargetDeviceName GetTargetName(Luid adapterId, uint targetId)
    {
        var packet = new TargetDeviceName
        {
            Header = new DeviceInfoHeader
            {
                Type = DeviceInfoType.GetTargetName,
                Size = (uint)Marshal.SizeOf<TargetDeviceName>(),
                AdapterId = adapterId,
                Id = targetId,
            },
            MonitorFriendlyDeviceName = string.Empty,
            MonitorDevicePath = string.Empty,
        };

        return DisplayConfigGetDeviceInfo(ref packet) == ErrorSuccess
            ? packet
            : default;
    }

    /// <summary>Reads the device name of a source, for example <c>\\.\DISPLAY1</c>.</summary>
    public static SourceDeviceName GetSourceName(Luid adapterId, uint sourceId)
    {
        var packet = new SourceDeviceName
        {
            Header = new DeviceInfoHeader
            {
                Type = DeviceInfoType.GetSourceName,
                Size = (uint)Marshal.SizeOf<SourceDeviceName>(),
                AdapterId = adapterId,
                Id = sourceId,
            },
            DeviceName = string.Empty,
        };

        return DisplayConfigGetDeviceInfo(ref packet) == ErrorSuccess
            ? packet
            : default;
    }

    /// <summary>Reads the mode a target prefers when it is not showing anything.</summary>
    public static TargetPreferredMode GetTargetPreferredMode(Luid adapterId, uint targetId)
    {
        var packet = new TargetPreferredMode
        {
            Header = new DeviceInfoHeader
            {
                Type = DeviceInfoType.GetTargetPreferredMode,
                Size = (uint)Marshal.SizeOf<TargetPreferredMode>(),
                AdapterId = adapterId,
                Id = targetId,
            },
        };

        return DisplayConfigGetTargetPreferredMode(ref packet) == ErrorSuccess
            ? packet
            : default;
    }

    /// <summary>Reads the device path of an adapter.</summary>
    public static AdapterName GetAdapterName(Luid adapterId)
    {
        var packet = new AdapterName
        {
            Header = new DeviceInfoHeader
            {
                Type = DeviceInfoType.GetAdapterName,
                Size = (uint)Marshal.SizeOf<AdapterName>(),
                AdapterId = adapterId,
            },
            AdapterDevicePath = string.Empty,
        };

        return DisplayConfigGetDeviceInfo(ref packet) == ErrorSuccess
            ? packet
            : default;
    }
}

/// <summary>The paths and modes returned by a single <c>QueryDisplayConfig</c> call.</summary>
public sealed class DisplayConfigSnapshot
{
    public DisplayConfigSnapshot(PathInfo[] paths, ModeInfo[] modes)
    {
        Paths = paths;
        Modes = modes;
    }

    public PathInfo[] Paths { get; }

    public ModeInfo[] Modes { get; }

    /// <summary>Finds the source mode attached to a path.</summary>
    public SourceMode? GetSourceMode(PathInfo path)
    {
        if (path.SourceInfo.ModeInfoIdx >= Modes.Length)
        {
            return null;
        }

        ModeInfo mode = Modes[path.SourceInfo.ModeInfoIdx];
        return mode.InfoType == ModeInfoType.Source ? mode.Payload.SourceMode : null;
    }

    /// <summary>Finds the target mode attached to a path.</summary>
    public TargetMode? GetTargetMode(PathInfo path)
    {
        if (path.TargetInfo.ModeInfoIdx >= Modes.Length)
        {
            return null;
        }

        ModeInfo mode = Modes[path.TargetInfo.ModeInfoIdx];
        return mode.InfoType == ModeInfoType.Target ? mode.Payload.TargetMode : null;
    }
}
