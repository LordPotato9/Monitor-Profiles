using MonitorTool.Core.Native;

namespace MonitorTool.Core.Models;

/// <summary>
/// A serialisable copy of <see cref="VideoSignalInfo"/>. It describes the exact
/// timings a monitor was driven with, so a profile can be restored later even
/// when the monitor is currently switched off.
/// </summary>
public sealed class VideoSignalData
{
    public ulong PixelRate { get; set; }

    public uint HSyncNumerator { get; set; }

    public uint HSyncDenominator { get; set; }

    public uint VSyncNumerator { get; set; }

    public uint VSyncDenominator { get; set; }

    public uint ActiveWidth { get; set; }

    public uint ActiveHeight { get; set; }

    public uint TotalWidth { get; set; }

    public uint TotalHeight { get; set; }

    public uint VideoStandard { get; set; }

    public uint ScanLineOrdering { get; set; }

    public double RefreshRate => VSyncDenominator == 0
        ? 0d
        : VSyncNumerator / (double)VSyncDenominator;

    public static VideoSignalData FromNative(VideoSignalInfo? signal) => new()
    {
        PixelRate = signal?.PixelRate ?? 0,
        HSyncNumerator = signal?.HSyncFreq.Numerator ?? 0,
        HSyncDenominator = signal?.HSyncFreq.Denominator ?? 0,
        VSyncNumerator = signal?.VSyncFreq.Numerator ?? 0,
        VSyncDenominator = signal?.VSyncFreq.Denominator ?? 0,
        ActiveWidth = signal?.ActiveSize.Cx ?? 0,
        ActiveHeight = signal?.ActiveSize.Cy ?? 0,
        TotalWidth = signal?.TotalSize.Cx ?? 0,
        TotalHeight = signal?.TotalSize.Cy ?? 0,
        VideoStandard = signal?.VideoStandard ?? 0,
        ScanLineOrdering = signal?.ScanLineOrdering ?? 0,
    };

    public VideoSignalInfo ToNative() => new()
    {
        PixelRate = PixelRate,
        HSyncFreq = new Rational { Numerator = HSyncNumerator, Denominator = HSyncDenominator },
        VSyncFreq = new Rational { Numerator = VSyncNumerator, Denominator = VSyncDenominator },
        ActiveSize = new Region2D { Cx = ActiveWidth, Cy = ActiveHeight },
        TotalSize = new Region2D { Cx = TotalWidth, Cy = TotalHeight },
        VideoStandard = VideoStandard,
        ScanLineOrdering = ScanLineOrdering,
    };
}
