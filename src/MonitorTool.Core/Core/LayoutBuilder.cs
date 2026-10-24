using MonitorTool.Core.Models;

namespace MonitorTool.Core.Core;

/// <summary>
/// Turns the live state of the machine into a layout that can be handed to
/// <see cref="DisplayService.Apply"/> and back.
/// </summary>
public static class LayoutBuilder
{
    /// <summary>
    /// Builds the layout that describes the current desktop.
    /// </summary>
    /// <remarks>
    /// Every monitor the machine knows about ends up in the layout. Monitors that are
    /// connected but switched off are switched off in the layout as well, and
    /// monitors that are only remembered are kept so that they join the layout as
    /// soon as they are powered on.
    /// </remarks>
    public static DisplayProfile FromCurrent(DisplaySnapshot snapshot, string name = "Current")
    {
        var profile = new DisplayProfile { Name = name };

        foreach (MonitorInfo monitor in snapshot.Monitors)
        {
            profile.Entries.Add(new ProfileEntry
            {
                MonitorId = monitor.Id,
                Name = monitor.Name,
                Enabled = monitor.IsActive,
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

    /// <summary>Removes the mirror from every monitor so that all of them get their own screen.</summary>
    public static DisplayProfile WithoutMirrors(DisplayProfile profile)
    {
        DisplayProfile copy = Copy(profile);
        foreach (ProfileEntry entry in copy.Entries)
        {
            entry.CloneGroup = null;
        }

        return copy;
    }

    /// <summary>
    /// Makes the given monitors show the same picture.
    /// </summary>
    /// <remarks>
    /// The place of every monitor inside the layout is kept, so removing the mirror
    /// later puts the displays back where they were. Monitors that are remembered but
    /// currently switched off join the group as well. They are picked up the next time
    /// the layout is applied after they were powered on.
    /// </remarks>
    public static DisplayProfile WithMirrors(DisplayProfile profile, IEnumerable<string> monitorIds)
    {
        var wanted = monitorIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var members = profile.Entries.Where(e => wanted.Contains(e.MonitorId)).ToList();

        if (members.Count < 2)
        {
            return Copy(profile);
        }

        DisplayProfile copy = Copy(profile);
        var copyMembers = copy.Entries.Where(e => wanted.Contains(e.MonitorId)).ToList();

        string group = "mirror-" + Guid.NewGuid().ToString("N")[..8];

        // The monitors that are on the desktop decide where the picture ends up.
        var live = copyMembers.Where(e => e.Width > 0 && e.Height > 0).ToList();
        var anchor = live.Count > 0 ? live[0] : copyMembers[0];

        foreach (ProfileEntry entry in copyMembers)
        {
            entry.CloneGroup = group;
            entry.Enabled = true;

            if (entry.Width <= 0 || entry.Height <= 0)
            {
                entry.X = anchor.X;
                entry.Y = anchor.Y;
                entry.Width = anchor.Width;
                entry.Height = anchor.Height;
            }
        }

        return copy;
    }

    /// <summary>Switches the given monitors off.</summary>
    public static DisplayProfile Without(DisplayProfile profile, IEnumerable<string> monitorIds)
    {
        var unwanted = monitorIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        DisplayProfile copy = Copy(profile);

        foreach (ProfileEntry entry in copy.Entries)
        {
            if (unwanted.Contains(entry.MonitorId))
            {
                entry.Enabled = false;
            }
        }

        return copy;
    }

    /// <summary>Switches the given monitors on and puts them next to the desktop.</summary>
    public static DisplayProfile With(DisplayProfile profile, IEnumerable<string> monitorIds)
    {
        var wanted = monitorIds.ToHashSet(StringComparer.OrdinalIgnoreCase);
        DisplayProfile copy = Copy(profile);

        int right = copy.Entries
            .Where(e => e.Enabled && e.Width > 0)
            .Select(e => e.X + e.Width)
            .DefaultIfEmpty(0)
            .Max();

        foreach (ProfileEntry entry in copy.Entries)
        {
            if (!wanted.Contains(entry.MonitorId))
            {
                continue;
            }

            entry.Enabled = true;

            if (entry.Width <= 0 || entry.Height <= 0)
            {
                entry.X = right;
                entry.Y = 0;
                right += 1920;
            }
        }

        return copy;
    }

    /// <summary>Creates an independent copy of a layout.</summary>
    public static DisplayProfile Copy(DisplayProfile profile) => new()
    {
        Name = profile.Name,
        ModifiedAt = profile.ModifiedAt,
        Entries = profile.Entries.Select(e => e.Clone()).ToList(),
    };
}
