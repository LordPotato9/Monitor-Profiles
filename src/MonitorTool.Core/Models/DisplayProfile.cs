using System.Text.Json.Serialization;

namespace MonitorTool.Core.Models;

/// <summary>One monitor inside a saved profile.</summary>
public sealed class ProfileEntry
{
    /// <summary>Stable identity of the monitor, see <see cref="MonitorInfo.Id"/>.</summary>
    public string MonitorId { get; set; } = string.Empty;

    /// <summary>Cached model name so the profile stays readable without the monitor present.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Whether the monitor takes part in the profile.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Position of the monitor inside the virtual desktop.</summary>
    public int X { get; set; }

    /// <summary>Position of the monitor inside the virtual desktop.</summary>
    public int Y { get; set; }

    /// <summary>Resolution of the monitor.</summary>
    public int Width { get; set; }

    /// <summary>Resolution of the monitor.</summary>
    public int Height { get; set; }

    /// <summary>Refresh rate of the monitor.</summary>
    public double RefreshRate { get; set; }

    /// <summary>Pixel format of the source that drives the monitor.</summary>
    public uint PixelFormat { get; set; }

    /// <summary>
    /// Exact timings the monitor was driven with. Keeping them means a profile can be
    /// restored even when the monitor was switched off in the meantime.
    /// </summary>
    public VideoSignalData? TargetSignal { get; set; }

    /// <summary>Connector the monitor is plugged into, for example "DisplayPort".</summary>
    public string? Connector { get; set; }

    /// <summary>
    /// Set when the monitor is mirrored onto another monitor. All monitors that share
    /// the same group key show identical content.
    /// </summary>
    public string? CloneGroup { get; set; }

    /// <summary>True when the monitor is the primary display of the profile.</summary>
    public bool IsPrimary { get; set; }

    public ProfileEntry Clone() => (ProfileEntry)MemberwiseClone();
}

/// <summary>A saved display layout that can be recalled with one click.</summary>
public sealed class DisplayProfile
{
    public string Name { get; set; } = "Untitled";

    public List<ProfileEntry> Entries { get; set; } = new();

    public DateTimeOffset ModifiedAt { get; set; } = DateTimeOffset.Now;

    [JsonIgnore]
    public IEnumerable<ProfileEntry> EnabledEntries => Entries.Where(e => e.Enabled);

    [JsonIgnore]
    public int EnabledCount => Entries.Count(e => e.Enabled);

    [JsonIgnore]
    public int MirroredCount => EnabledEntries
        .Where(e => e.CloneGroup is not null)
        .Select(e => e.CloneGroup!)
        .Distinct()
        .Count(g => Entries.Count(e => e.Enabled && e.CloneGroup == g) > 1);

    /// <summary>Builds a profile from the monitors that are currently on the desktop.</summary>
    public static DisplayProfile FromSnapshot(string name, DisplaySnapshot snapshot)
    {
        var profile = new DisplayProfile { Name = name };

        foreach (MonitorInfo monitor in snapshot.Active)
        {
            profile.Entries.Add(new ProfileEntry
            {
                MonitorId = monitor.Id,
                Name = monitor.Name,
                Enabled = true,
                X = monitor.X,
                Y = monitor.Y,
                Width = monitor.Width,
                Height = monitor.Height,
                RefreshRate = monitor.RefreshRate,
                PixelFormat = monitor.PixelFormat,
                TargetSignal = monitor.TargetSignal is null ? null : VideoSignalData.FromNative(monitor.TargetSignal),
                Connector = monitor.Connector,
                CloneGroup = monitor.CloneGroup,
                IsPrimary = monitor.IsPrimary,
            });
        }

        return profile;
    }

    /// <summary>Creates a copy that only contains the given monitors.</summary>
    public DisplayProfile RestrictTo(IEnumerable<string> monitorIds)
    {
        var wanted = new HashSet<string>(monitorIds, StringComparer.OrdinalIgnoreCase);
        return new DisplayProfile
        {
            Name = Name,
            ModifiedAt = ModifiedAt,
            Entries = Entries
                .Where(e => wanted.Contains(e.MonitorId))
                .Select(e => e.Clone())
                .ToList(),
        };
    }

    /// <summary>Creates a copy with the given monitors enabled.</summary>
    public DisplayProfile WithEnabled(IEnumerable<string> monitorIds, bool enabled)
    {
        var affected = new HashSet<string>(monitorIds, StringComparer.OrdinalIgnoreCase);
        var copy = new DisplayProfile
        {
            Name = Name,
            ModifiedAt = ModifiedAt,
            Entries = Entries.Select(e => e.Clone()).ToList(),
        };

        foreach (ProfileEntry entry in copy.Entries)
        {
            if (affected.Contains(entry.MonitorId))
            {
                entry.Enabled = enabled;
            }
        }

        return copy;
    }

    /// <summary>Creates a copy where the given monitors are mirrored onto each other.</summary>
    public DisplayProfile WithMirrored(IEnumerable<string> monitorIds)
    {
        var affected = monitorIds.ToList();
        var copy = new DisplayProfile
        {
            Name = Name,
            ModifiedAt = ModifiedAt,
            Entries = Entries.Select(e => e.Clone()).ToList(),
        };

        string group = "mirror-" + Guid.NewGuid().ToString("N")[..8];

        // The mirrored monitors all show the same picture, so they share one position.
        // The left most member decides where the picture ends up.
        List<ProfileEntry> members = copy.Entries.Where(e => affected.Contains(e.MonitorId)).ToList();
        int anchorX = members.Min(e => e.X);
        int anchorY = members.Min(e => e.Y);
        int anchorWidth = members.Max(e => e.Width);
        int anchorHeight = members.Max(e => e.Height);

        foreach (ProfileEntry entry in members)
        {
            entry.CloneGroup = group;
            entry.X = anchorX;
            entry.Y = anchorY;
            entry.Width = anchorWidth;
            entry.Height = anchorHeight;
        }

        return copy;
    }

    /// <summary>Summarises the profile for the user interface.</summary>
    public string Summary
    {
        get
        {
            var enabled = EnabledEntries.ToList();
            if (enabled.Count == 0)
            {
                return "No displays";
            }

            int mirroredGroups = enabled
                .Where(e => e.CloneGroup is not null)
                .GroupBy(e => e.CloneGroup!)
                .Count(g => g.Count() > 1);

            string mode = mirroredGroups > 0
                ? mirroredGroups == 1 ? "1 mirrored pair" : $"{mirroredGroups} mirrored pairs"
                : "extended";

            return $"{enabled.Count} display{(enabled.Count == 1 ? string.Empty : "s")} - {mode}";
        }
    }
}
