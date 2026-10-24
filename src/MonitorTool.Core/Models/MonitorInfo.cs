using MonitorTool.Core.Native;

namespace MonitorTool.Core.Models;

/// <summary>How a monitor relates to the current desktop session.</summary>
public enum MonitorState
{
    /// <summary>Attached to the desktop and showing part of the desktop.</summary>
    Active,

    /// <summary>Physically connected but not part of the desktop.</summary>
    Idle,

    /// <summary>Remembered from an earlier session; currently powered off or unplugged.</summary>
    Remembered,
}

/// <summary>A single physical monitor, whether it is connected right now or not.</summary>
public sealed class MonitorInfo
{
    /// <summary>
    /// Stable identity of the monitor, derived from its Plug and Play instance key.
    /// It survives power cycles, reboots and driver updates.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>Human readable model name, for example "LG 27UP850".</summary>
    public required string Name { get; init; }

    /// <summary>The GDI display device that carries the monitor, for example <c>\\.\DISPLAY1</c>.</summary>
    public string? AdapterDeviceName { get; init; }

    /// <summary>The display adapter the monitor is attached to.</summary>
    public Luid AdapterId { get; init; }

    /// <summary>The display source that drives the monitor, for example <c>\\.\DISPLAY1</c>.</summary>
    public string? SourceDeviceName { get; init; }

    /// <summary>Identifier of the display source inside the adapter.</summary>
    public uint SourceId { get; init; }

    /// <summary>Identifier of the connector the monitor is plugged into.</summary>
    public uint TargetId { get; init; }

    /// <summary>Device interface path reported by Plug and Play.</summary>
    public string? DeviceInterface { get; init; }

    /// <summary>Registry key of the Plug and Play instance, if known.</summary>
    public string? RegistryKey { get; init; }

    /// <summary>Connector type reported by the display driver, for example "DisplayPort".</summary>
    public string? Connector { get; init; }

    /// <summary>
    /// The output the monitor is plugged into, for example "DVI 2" or "DisplayPort 1".
    /// The number counts the outputs of the same type on the adapter.
    /// </summary>
    public string? Port { get; init; }

    /// <summary>
    /// True when another monitor with the same model is connected right now. Such a
    /// record is the same physical monitor on a different output, it is not a second
    /// monitor.
    /// </summary>
    public bool HasConnectedTwin { get; init; }

    /// <summary>Position of the monitor inside the virtual desktop.</summary>
    public int X { get; init; }

    /// <summary>Position of the monitor inside the virtual desktop.</summary>
    public int Y { get; init; }

    /// <summary>Current horizontal resolution in pixels.</summary>
    public int Width { get; init; }

    /// <summary>Current vertical resolution in pixels.</summary>
    public int Height { get; init; }

    /// <summary>Current refresh rate in Hz.</summary>
    public double RefreshRate { get; init; }

    /// <summary>Pixel format of the source that drives the monitor.</summary>
    public uint PixelFormat { get; init; }

    /// <summary>Exact timings the monitor is driven with, when it is part of the desktop.</summary>
    public VideoSignalInfo? TargetSignal { get; init; }

    /// <summary>True when this monitor is the primary display.</summary>
    public bool IsPrimary { get; init; }

    /// <summary>True when the monitor is physically connected.</summary>
    public bool IsPresent { get; init; }

    /// <summary>True when the monitor is part of the current desktop.</summary>
    public bool IsActive { get; init; }

    /// <summary>
    /// Shared by monitors that show the same content. Two connected monitors driven by
    /// the same display source are mirrored by Windows.
    /// </summary>
    public string? CloneGroup { get; init; }

    /// <summary>True when the monitor is mirrored onto at least one other monitor.</summary>
    public bool IsMirrored => CloneGroup is not null;

    public MonitorState State => IsActive
        ? MonitorState.Active
        : IsPresent
            ? MonitorState.Idle
            : MonitorState.Remembered;

    public string StateText => State switch
    {
        MonitorState.Active => "In use",
        MonitorState.Idle => "Connected",
        _ => "Not connected",
    };

    public string ResolutionText => Width > 0 && Height > 0 ? $"{Width}x{Height}" : "-";

    public string RefreshRateText => RefreshRate > 0 ? $"{RefreshRate:0.#} Hz" : "-";

    public string PositionText => IsActive ? $"{X}, {Y}" : "-";

    public string DetailText
    {
        get
        {
            var parts = new List<string>();
            if (IsActive)
            {
                parts.Add(ResolutionText);
                if (RefreshRate > 0) parts.Add($"{RefreshRate:0.#} Hz");
                parts.Add($"at {X}, {Y}");
            }
            else if (IsPresent)
            {
                parts.Add("not part of the desktop");
            }
            else
            {
                parts.Add("remembered");
            }

            return string.Join(" - ", parts);
        }
    }
}

/// <summary>The set of monitors known to the system at one point in time.</summary>
public sealed class DisplaySnapshot
{
    public DisplaySnapshot(IReadOnlyList<MonitorInfo> monitors)
    {
        Monitors = monitors;
    }

    public IReadOnlyList<MonitorInfo> Monitors { get; }

    public IEnumerable<MonitorInfo> Active => Monitors.Where(m => m.IsActive);

    public IEnumerable<MonitorInfo> Present => Monitors.Where(m => m.IsPresent);

    public IEnumerable<MonitorInfo> Remembered => Monitors.Where(m => !m.IsPresent);

    public int ActiveCount => Monitors.Count(m => m.IsActive);

    public int PresentCount => Monitors.Count(m => m.IsPresent);

    public int RememberedCount => Monitors.Count(m => !m.IsPresent);

    /// <summary>The monitors that show the same content as the given monitor.</summary>
    public IReadOnlyList<MonitorInfo> MirrorsOf(MonitorInfo monitor)
    {
        if (monitor.CloneGroup is null)
        {
            return Array.Empty<MonitorInfo>();
        }

        return Monitors
            .Where(m => m.IsActive && m.CloneGroup == monitor.CloneGroup && m.Id != monitor.Id)
            .ToList();
    }
}
