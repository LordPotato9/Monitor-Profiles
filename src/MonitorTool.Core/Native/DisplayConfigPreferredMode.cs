using System.Runtime.InteropServices;

namespace MonitorTool.Core.Native;

/// <summary>
/// The mode a target prefers, used when a monitor is connected but not part of
/// the desktop and therefore has no active target mode of its own.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct TargetPreferredMode
{
    public DeviceInfoHeader Header;
    public uint Width;
    public uint Height;
    public uint PixelFormat;
    public VideoSignalInfo TargetVideoSignalInfo;
}
