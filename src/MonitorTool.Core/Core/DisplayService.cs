using MonitorTool.Core.Models;
using MonitorTool.Core.Native;

namespace MonitorTool.Core.Core;

/// <summary>The outcome of trying to apply a display layout.</summary>
public sealed class ApplyResult
{
    public bool Success { get; init; }

    public int ErrorCode { get; init; }

    public string Message { get; init; } = string.Empty;

    /// <summary>Monitors that were switched on as part of the layout.</summary>
    public IReadOnlyList<string> Applied { get; init; } = Array.Empty<string>();

    /// <summary>Monitors that were asked for but are not connected right now.</summary>
    public IReadOnlyList<string> Skipped { get; init; } = Array.Empty<string>();

    /// <summary>Monitors that were switched off as part of the layout.</summary>
    public IReadOnlyList<string> Disconnected { get; init; } = Array.Empty<string>();

    public static ApplyResult Fail(int errorCode, string message) => new()
    {
        Success = false,
        ErrorCode = errorCode,
        Message = message,
    };
}

/// <summary>
/// Reads and writes the display configuration of the machine.
/// </summary>
/// <remarks>
/// The implementation uses the DisplayConfig API, which is the only modern way to
/// address individual monitors. The legacy GDI calls cannot tell two identical
/// monitors apart reliably on current Windows builds.
/// </remarks>
public sealed class DisplayService
{
    private const uint PixelFormat32Bpp = 4;

    /// <summary>Reads the current state of every monitor the machine knows about.</summary>
    public DisplaySnapshot Capture()
    {
        DisplayConfigSnapshot active = DisplayConfigApi.Query(QueryDisplayFlags.OnlyActivePaths);
        DisplayConfigSnapshot all = DisplayConfigApi.Query(QueryDisplayFlags.AllPaths);

        var monitors = new List<MonitorInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<uint, string> ports = BuildPortLabels(all);

        // 1. Monitors that are part of the desktop right now.
        foreach (PathInfo path in active.Paths)
        {
            if (!path.IsActive)
            {
                continue;
            }

            TargetDeviceName target = DisplayConfigApi.GetTargetName(path.TargetInfo.AdapterId, path.TargetInfo.Id);
            string? identity = MonitorIdentity.FromDisplayConfigDevicePath(target.MonitorDevicePath);
            if (identity is null)
            {
                continue;
            }

            SourceMode? sourceMode = active.GetSourceMode(path);
            TargetMode? targetMode = active.GetTargetMode(path);
            SourceDeviceName sourceName = DisplayConfigApi.GetSourceName(path.SourceInfo.AdapterId, path.SourceInfo.Id);

            monitors.Add(new MonitorInfo
            {
                Id = identity,
                Name = MonitorIdentity.ExtractModelName(target.MonitorFriendlyDeviceName, null, identity),
                AdapterId = path.SourceInfo.AdapterId,
                AdapterDeviceName = sourceName.DeviceName,
                SourceDeviceName = sourceName.DeviceName,
                SourceId = path.SourceInfo.Id,
                TargetId = path.TargetInfo.Id,
                Connector = DescribeConnector(target.OutputTechnology),
                Port = ports.GetValueOrDefault(path.TargetInfo.Id),
                X = sourceMode is null ? 0 : sourceMode.Value.Position.X,
                Y = sourceMode is null ? 0 : sourceMode.Value.Position.Y,
                Width = (int)(sourceMode?.Width ?? 0),
                Height = (int)(sourceMode?.Height ?? 0),
                PixelFormat = sourceMode?.PixelFormat ?? PixelFormat32Bpp,
                RefreshRate = targetMode?.TargetVideoSignalInfo.VSyncFreq.ToDouble() ?? 0,
                TargetSignal = targetMode?.TargetVideoSignalInfo,
                IsPrimary = sourceMode is not null && sourceMode.Value.Position.X == 0 && sourceMode.Value.Position.Y == 0,
                IsPresent = true,
                IsActive = true,
            });

            seen.Add(identity);
        }

        // 2. Monitors that are plugged in but are not part of the desktop.
        foreach (PathInfo path in all.Paths)
        {
            if (path.IsActive || !path.TargetInfo.TargetAvailable)
            {
                continue;
            }

            TargetDeviceName target = DisplayConfigApi.GetTargetName(path.TargetInfo.AdapterId, path.TargetInfo.Id);
            string? identity = MonitorIdentity.FromDisplayConfigDevicePath(target.MonitorDevicePath);
            if (identity is null || !seen.Add(identity))
            {
                continue;
            }

            monitors.Add(new MonitorInfo
            {
                Id = identity,
                Name = MonitorIdentity.ExtractModelName(target.MonitorFriendlyDeviceName, null, identity),
                AdapterId = path.TargetInfo.AdapterId,
                TargetId = path.TargetInfo.Id,
                Connector = DescribeConnector(target.OutputTechnology),
                Port = ports.GetValueOrDefault(path.TargetInfo.Id),
                IsPresent = true,
                IsActive = false,
            });
        }

        // 3. Monitors Windows still remembers from an earlier session.
        foreach (RememberedMonitor remembered in MonitorRegistry.Scan())
        {
            if (!seen.Add(remembered.Id))
            {
                continue;
            }

            monitors.Add(new MonitorInfo
            {
                Id = remembered.Id,
                Name = remembered.Name,
                RegistryKey = remembered.RegistryKey,
                TargetId = remembered.TargetId,
                Port = remembered.TargetId == 0 ? null : ports.GetValueOrDefault(remembered.TargetId),
                IsPresent = false,
                IsActive = false,
            });
        }

        // 4. Monitors driven by the same display source show the same picture.
        var sourceGroups = monitors
            .Where(m => m.IsActive)
            .GroupBy(m => $"{m.AdapterId}:{m.SourceId}")
            .Where(g => g.Count() > 1)
            .ToDictionary(g => g.Key, g => g.Key);

        // 5. Windows keeps one device instance per output, not per monitor. A monitor
        // that was plugged into another output before therefore shows up twice. Such a
        // record is marked so that the interface can show the monitor only once.
        var connectedNames = monitors
            .Where(m => m.IsPresent)
            .Select(m => m.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        monitors = monitors
            .Select(m => m.IsActive && sourceGroups.ContainsKey($"{m.AdapterId}:{m.SourceId}")
                ? CloneWithGroup(m, $"{m.AdapterId}:{m.SourceId}")
                : m)
            .Select(m => !m.IsPresent && connectedNames.Contains(m.Name)
                ? CloneWithTwin(m)
                : m)
            .ToList();

        return new DisplaySnapshot(monitors);
    }

    /// <summary>
    /// Switches the desktop to the given layout.
    /// </summary>
    /// <remarks>
    /// Every monitor that is not part of the layout is switched off, which is how a
    /// monitor gets "disconnected". Monitors that are remembered but currently off
    /// are skipped, they come back as soon as they are powered on and the layout is
    /// applied again.
    /// </remarks>
    public ApplyResult Apply(DisplayProfile profile)
    {
        DisplayConfigSnapshot all = DisplayConfigApi.Query(QueryDisplayFlags.AllPaths);
        DisplayConfigSnapshot active = DisplayConfigApi.Query(QueryDisplayFlags.OnlyActivePaths);

        var catalogue = BuildCatalogue(all, active, out Dictionary<uint, uint> targetIds);
        var resolved = new List<ResolvedEntry>();
        var skipped = new List<string>();

        foreach (ProfileEntry entry in profile.EnabledEntries)
        {
            if (!catalogue.TryGetValue(entry.MonitorId, out TargetDetails? target))
            {
                skipped.Add(entry.Name);
                continue;
            }

            if (!target.Available)
            {
                skipped.Add(entry.Name);
                continue;
            }

            resolved.Add(new ResolvedEntry(entry.Clone(), target));
        }

        if (resolved.Count == 0)
        {
            return ApplyResult.Fail(0, "None of the monitors in this layout are connected.");
        }

        // A monitor that is plugged in but switched off has no timings of its own.
        // It comes back at the resolution it prefers.
        foreach (ResolvedEntry entry in resolved)
        {
            if (entry.Entry.TargetSignal is not null || entry.Target.IsActive)
            {
                continue;
            }

            TargetPreferredMode preferred = DisplayConfigApi.GetTargetPreferredMode(entry.Target.AdapterId, entry.Target.TargetId);
            if (preferred.TargetVideoSignalInfo.ActiveSize.Cx == 0)
            {
                continue;
            }

            entry.Entry.Width = (int)preferred.Width;
            entry.Entry.Height = (int)preferred.Height;
        }

        var groups = BuildGroups(resolved);
        if (!AssignSources(groups, all, targetIds, out string? assignmentError))
        {
            return ApplyResult.Fail(0, assignmentError ?? "The layout could not be mapped onto the available display sources.");
        }

        // Tell Windows explicitly about the monitors that are connected but should
        // stay off. Without inactive paths in the display database Windows can turn
        // them back on by itself when they wake up or a fullscreen game changes mode.
        var activeTargets = new HashSet<(Luid Adapter, uint TargetId)>(
            resolved.Select(r => (r.Target.AdapterId, r.Target.StableTargetId)));
        var disabledTargets = catalogue.Values
            .Where(t => t.Available && !activeTargets.Contains((t.AdapterId, t.StableTargetId)))
            .ToList();

        (PathInfo[] Paths, ModeInfo[] Modes) Plan()
        {
            (PathInfo[] paths, ModeInfo[] modes) = BuildConfig(groups);
            return (AppendDisabledPaths(paths, all, activeTargets, disabledTargets), modes);
        }

        (PathInfo[] paths, ModeInfo[] modes) = Plan();

        if (Environment.GetEnvironmentVariable("MONITORTOOL_DEBUG") == "1")
        {
            DumpPlan(paths, modes);
        }

        int error = ApplyConfig(paths, modes);

        if (error == 87 && HasOverlap(groups))
        {
            // Windows cannot work out where to put displays that sit on top of each
            // other. Putting them side by side is what the display settings do as well.
            Arrange(groups);
            (paths, modes) = Plan();
            error = ApplyConfig(paths, modes);
        }

        if (error != 0)
        {
            return ApplyResult.Fail(error, DescribeError(error));
        }

        var applied = groups
            .SelectMany(g => g.Entries)
            .Select(e => e.Entry.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var appliedIds = new HashSet<string>(groups.SelectMany(g => g.Entries).Select(e => e.Entry.MonitorId), StringComparer.OrdinalIgnoreCase);
        var disconnected = catalogue.Values
            .Where(t => t.IsActive && !appliedIds.Contains(t.Identity))
            .Select(t => t.FriendlyName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new ApplyResult
        {
            Success = true,
            Message = applied.Count == 1 ? "1 display enabled." : $"{applied.Count} displays enabled.",
            Applied = applied,
            Skipped = skipped,
            Disconnected = disconnected,
        };
    }

    private static int ApplyConfig(PathInfo[] paths, ModeInfo[] modes)
    {
        // SaveToDatabase makes the layout stick across a restart and stops Windows
        // from bringing a disconnected monitor back on its own. Do not add
        // SDC_PATH_PERSIST_IF_REQUIRED here: Windows rejects that combination when
        // the supplied config contains inactive paths (error 87).
        SetDisplayConfigFlags strict = SetDisplayConfigFlags.UseSuppliedDisplayConfig
            | SetDisplayConfigFlags.Apply
            | SetDisplayConfigFlags.SaveToDatabase;

        SetDisplayConfigFlags saved = strict | SetDisplayConfigFlags.AllowChanges;

        SetDisplayConfigFlags plain = SetDisplayConfigFlags.UseSuppliedDisplayConfig
            | SetDisplayConfigFlags.Apply
            | SetDisplayConfigFlags.AllowChanges;

        bool debug = Environment.GetEnvironmentVariable("MONITORTOOL_DEBUG") == "1";

        int TryAll()
        {
            int code = DisplayConfigApi.SetDisplayConfig(
                (uint)paths.Length, paths, (uint)modes.Length, modes, strict);
            if (debug)
            {
                Console.WriteLine($"SetDisplayConfig strict: {code} ({paths.Length} paths, {modes.Length} modes)");
            }

            if (code != 0)
            {
                code = DisplayConfigApi.SetDisplayConfig(
                    (uint)paths.Length, paths, (uint)modes.Length, modes, saved);
                if (debug)
                {
                    Console.WriteLine($"SetDisplayConfig saved: {code}");
                }
            }

            if (code != 0)
            {
                // Some drivers refuse the saved form, try without it so the layout
                // still applies right now.
                code = DisplayConfigApi.SetDisplayConfig(
                    (uint)paths.Length, paths, (uint)modes.Length, modes, plain);
                if (debug)
                {
                    Console.WriteLine($"SetDisplayConfig plain: {code}");
                }
            }

            return code;
        }

        int error = TryAll();

        if (IsTransient(error))
        {
            // The driver was busy, a display was still waking up or locking on to its
            // signal. Give it a moment and try again.
            foreach (int wait in new[] { 600, 1500 })
            {
                Thread.Sleep(wait);
                error = TryAll();
                if (!IsTransient(error))
                {
                    break;
                }
            }
        }

        return error;
    }

    /// <summary>
    /// True for the errors a display driver reports while it is busy, they usually go
    /// away when the same request is sent a moment later.
    /// </summary>
    private static bool IsTransient(int error) => error is 31 or 170;

    /// <summary>
    /// The rectangle a group of displays occupies on the virtual desktop.
    /// </summary>
    /// <remarks>
    /// A group that holds more than one display is driven by a single source, so all
    /// of its members share one rectangle. That rectangle is as small as the smallest
    /// member, because Windows refuses a picture that is bigger than the panel of one
    /// of the monitors. The group that holds the primary display keeps the origin of
    /// the desktop, that is the spot where Windows expects the source of the primary
    /// picture to be.
    /// </remarks>
    private static Rect GroupRectangle(LayoutGroup group)
    {
        var positioned = group.Entries
            .Where(e => e.Entry.Width > 0 && e.Entry.Height > 0)
            .ToList();

        ResolvedEntry anchor = positioned.Count > 0 ? positioned[0] : group.Entries[0];
        bool holdsPrimary = positioned.Any(e => e.Entry.X == 0 && e.Entry.Y == 0);

        int x = holdsPrimary ? 0 : positioned.Count > 0 ? positioned.Min(e => e.Entry.X) : anchor.Entry.X;
        int y = holdsPrimary ? 0 : positioned.Count > 0 ? positioned.Min(e => e.Entry.Y) : anchor.Entry.Y;
        int width = positioned.Count > 0 ? positioned.Min(e => e.Entry.Width) : Math.Max(anchor.Entry.Width, 1);
        int height = positioned.Count > 0 ? positioned.Min(e => e.Entry.Height) : Math.Max(anchor.Entry.Height, 1);

        return new Rect(x, y, Math.Max(width, 1), Math.Max(height, 1));
    }

    /// <summary>True when two groups of displays would end up on top of each other.</summary>
    private static bool HasOverlap(List<LayoutGroup> groups)
    {
        List<Rect> rects = groups.Select(GroupRectangle).ToList();

        for (int i = 0; i < rects.Count; i++)
        {
            for (int j = i + 1; j < rects.Count; j++)
            {
                if (rects[i].Overlaps(rects[j]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Puts the groups of displays next to each other.</summary>
    private static void Arrange(List<LayoutGroup> groups)
    {
        int offset = 0;

        foreach (LayoutGroup group in groups)
        {
            Rect rectangle = GroupRectangle(group);

            foreach (ResolvedEntry entry in group.Entries)
            {
                entry.Entry.X = offset;
                entry.Entry.Y = 0;
            }

            offset += rectangle.Width;
        }
    }

    private static void DumpPlan(PathInfo[] paths, ModeInfo[] modes)
    {
        Console.WriteLine("PLAN:");
        for (int i = 0; i < paths.Length; i++)
        {
            PathInfo path = paths[i];
            Console.WriteLine($"  path[{i}] src=({path.SourceInfo.AdapterId}, id={path.SourceInfo.Id}, mode={path.SourceInfo.ModeInfoIdx}, status={path.SourceInfo.StatusFlags})");
            Console.WriteLine($"          tgt=(id={path.TargetInfo.Id}, mode={path.TargetInfo.ModeInfoIdx}, tech={path.TargetInfo.OutputTechnology}, rot={path.TargetInfo.Rotation}, scale={path.TargetInfo.Scaling}, refresh={path.TargetInfo.RefreshRate.Numerator}/{path.TargetInfo.RefreshRate.Denominator}, scan={path.TargetInfo.ScanLineOrdering}, avail={path.TargetInfo.TargetAvailable}, status={path.TargetInfo.StatusFlags}) flags={path.Flags}");
        }

        for (int i = 0; i < modes.Length; i++)
        {
            ModeInfo mode = modes[i];
            switch (mode.InfoType)
            {
                case ModeInfoType.Source:
                    Console.WriteLine($"  mode[{i}] SOURCE id={mode.Id} {mode.Payload.SourceMode.Width}x{mode.Payload.SourceMode.Height} pf={mode.Payload.SourceMode.PixelFormat} @ {mode.Payload.SourceMode.Position}");
                    break;
                case ModeInfoType.Target:
                    Console.WriteLine($"  mode[{i}] TARGET id={mode.Id} active={mode.Payload.TargetMode.TargetVideoSignalInfo.ActiveSize.Cx}x{mode.Payload.TargetMode.TargetVideoSignalInfo.ActiveSize.Cy} rate={mode.Payload.TargetMode.TargetVideoSignalInfo.PixelRate} vsync={mode.Payload.TargetMode.TargetVideoSignalInfo.VSyncFreq.Numerator}/{mode.Payload.TargetMode.TargetVideoSignalInfo.VSyncFreq.Denominator} hsync={mode.Payload.TargetMode.TargetVideoSignalInfo.HSyncFreq.Numerator}/{mode.Payload.TargetMode.TargetVideoSignalInfo.HSyncFreq.Denominator}");
                    break;
            }
        }
    }

    private static MonitorInfo CloneWithGroup(MonitorInfo monitor, string group) => new()
    {
        Id = monitor.Id,
        Name = monitor.Name,
        AdapterDeviceName = monitor.AdapterDeviceName,
        AdapterId = monitor.AdapterId,
        SourceDeviceName = monitor.SourceDeviceName,
        SourceId = monitor.SourceId,
        TargetId = monitor.TargetId,
        DeviceInterface = monitor.DeviceInterface,
        RegistryKey = monitor.RegistryKey,
        Connector = monitor.Connector,
        Port = monitor.Port,
        X = monitor.X,
        Y = monitor.Y,
        Width = monitor.Width,
        Height = monitor.Height,
        RefreshRate = monitor.RefreshRate,
        PixelFormat = monitor.PixelFormat,
        TargetSignal = monitor.TargetSignal,
        IsPrimary = monitor.IsPrimary,
        IsPresent = monitor.IsPresent,
        IsActive = monitor.IsActive,
        CloneGroup = group,
    };

    /// <summary>
    /// Marks a remembered monitor that is also connected under another name, which
    /// means it is the same physical monitor on a second output.
    /// </summary>
    private static MonitorInfo CloneWithTwin(MonitorInfo monitor) => new()
    {
        Id = monitor.Id,
        Name = monitor.Name,
        RegistryKey = monitor.RegistryKey,
        TargetId = monitor.TargetId,
        Port = monitor.Port,
        IsPresent = monitor.IsPresent,
        IsActive = monitor.IsActive,
        HasConnectedTwin = true,
    };

    /// <summary>
    /// Gives every output of the adapter a readable name, for example "DVI 2". The
    /// number counts the outputs of the same type, ordered by their id.
    /// </summary>
    private static Dictionary<uint, string> BuildPortLabels(DisplayConfigSnapshot all)
    {
        var labels = new Dictionary<uint, string>();

        var groups = all.Paths
            .GroupBy(p => (p.TargetInfo.AdapterId, p.TargetInfo.OutputTechnology));

        foreach (var group in groups)
        {
            uint[] ids = group
                .Select(p => p.TargetInfo.Id)
                .Distinct()
                .OrderBy(id => id)
                .ToArray();

            string connector = DescribeConnector(group.Key.OutputTechnology);

            for (int i = 0; i < ids.Length; i++)
            {
                labels[ids[i]] = $"{connector} {i + 1}";
            }
        }

        return labels;
    }

    private static Dictionary<string, TargetDetails> BuildCatalogue(
        DisplayConfigSnapshot all,
        DisplayConfigSnapshot active,
        out Dictionary<uint, uint> targetIds)
    {
        var catalogue = new Dictionary<string, TargetDetails>(StringComparer.OrdinalIgnoreCase);

        // Maps the id Windows currently reports to the id that is stable for that
        // target, so both can be used in the same lookup.
        targetIds = new Dictionary<uint, uint>();

        // The paths that are in use right now carry the values Windows really applies,
        // so they are collected first.
        foreach (PathInfo path in active.Paths)
        {
            TargetDeviceName device = DisplayConfigApi.GetTargetName(path.TargetInfo.AdapterId, path.TargetInfo.Id);
            string? identity = MonitorIdentity.FromDisplayConfigDevicePath(device.MonitorDevicePath);
            if (identity is null)
            {
                continue;
            }

            uint stableId = StableTargetId(path.TargetInfo.Id, identity);
            targetIds[path.TargetInfo.Id] = stableId;

            catalogue[identity] = new TargetDetails
            {
                Identity = identity,
                FriendlyName = MonitorIdentity.ExtractModelName(device.MonitorFriendlyDeviceName, null, identity),
                AdapterId = path.TargetInfo.AdapterId,
                TargetId = path.TargetInfo.Id,
                StableTargetId = stableId,
                Available = true,
                IsActive = true,
                OutputTechnology = path.TargetInfo.OutputTechnology,
                Rotation = path.TargetInfo.Rotation,
                Scaling = path.TargetInfo.Scaling,
                ScanLineOrdering = path.TargetInfo.ScanLineOrdering,
                RefreshRate = path.TargetInfo.RefreshRate,
                ActiveSignal = active.GetTargetMode(path)?.TargetVideoSignalInfo,
                CurrentSourceId = path.SourceInfo.Id,
            };
        }

        // Everything else is only known through the full path list.
        foreach (PathInfo path in all.Paths)
        {
            TargetDeviceName device = DisplayConfigApi.GetTargetName(path.TargetInfo.AdapterId, path.TargetInfo.Id);
            string? identity = MonitorIdentity.FromDisplayConfigDevicePath(device.MonitorDevicePath);
            if (identity is null)
            {
                continue;
            }

            uint stableId = StableTargetId(path.TargetInfo.Id, identity);
            targetIds[path.TargetInfo.Id] = stableId;

            if (catalogue.TryGetValue(identity, out TargetDetails? existing))
            {
                existing.Available |= path.TargetInfo.TargetAvailable;
                continue;
            }

            catalogue[identity] = new TargetDetails
            {
                Identity = identity,
                FriendlyName = MonitorIdentity.ExtractModelName(device.MonitorFriendlyDeviceName, null, identity),
                AdapterId = path.TargetInfo.AdapterId,
                TargetId = path.TargetInfo.Id,
                StableTargetId = stableId,
                Available = path.TargetInfo.TargetAvailable,
                IsActive = false,
                OutputTechnology = path.TargetInfo.OutputTechnology,
                Rotation = path.TargetInfo.Rotation,
                Scaling = path.TargetInfo.Scaling,
                ScanLineOrdering = path.TargetInfo.ScanLineOrdering,
                RefreshRate = path.TargetInfo.RefreshRate,
                ActiveSignal = null,
            };
        }

        return catalogue;
    }

    /// <summary>
    /// Returns the id of a target that stays the same, no matter how the monitor
    /// is used.
    /// </summary>
    /// <remarks>
    /// Windows replaces the id of a monitor with a temporary one as soon as the
    /// monitor is part of a clone group. That temporary id is only accepted while
    /// the clone group stays exactly the same, so a layout that changes the group
    /// has to use the stable id of the target instead.
    /// </remarks>
    private static uint StableTargetId(uint liveTargetId, string? identity)
    {
        if (!MonitorIdentity.TryGetTargetId(identity, out uint stableId))
        {
            return liveTargetId;
        }

        // The stable id has to point at the same target as the live one.
        return (stableId & 0xFFFF) == (liveTargetId & 0xFFFF) ? stableId : liveTargetId;
    }

    private static List<LayoutGroup> BuildGroups(List<ResolvedEntry> resolved)
    {
        var groups = new List<LayoutGroup>();

        foreach (ResolvedEntry entry in resolved)
        {
            string key = entry.Entry.CloneGroup ?? $"solo:{entry.Entry.MonitorId}";
            LayoutGroup? group = groups.FirstOrDefault(g => g.Key == key);

            if (group is null)
            {
                group = new LayoutGroup { Key = key };
                groups.Add(group);
            }

            group.Entries.Add(entry);
        }

        // Monitors on different adapters can never share a picture, so they get
        // their own group even when the profile asked for a mirror.
        var result = new List<LayoutGroup>();
        foreach (LayoutGroup group in groups)
        {
            var byAdapter = group.Entries
                .GroupBy(e => e.Target.AdapterId)
                .ToList();

            if (byAdapter.Count == 1)
            {
                result.Add(group);
                continue;
            }

            foreach (var chunk in byAdapter)
            {
                result.Add(new LayoutGroup
                {
                    Key = $"{group.Key}:{chunk.Key}",
                    Entries = chunk.ToList(),
                });
            }
        }

        return result;
    }

    private static bool AssignSources(
        List<LayoutGroup> groups,
        DisplayConfigSnapshot all,
        Dictionary<uint, uint> targetIds,
        out string? error)
    {
        error = null;

        // Which targets can be reached from which source.
        var reachable = new Dictionary<(Luid Adapter, uint Source), HashSet<uint>>();

        foreach (PathInfo path in all.Paths)
        {
            var key = (path.SourceInfo.AdapterId, path.SourceInfo.Id);
            if (!reachable.TryGetValue(key, out HashSet<uint>? targets))
            {
                targets = new HashSet<uint>();
                reachable[key] = targets;
            }

            targets.Add(targetIds.TryGetValue(path.TargetInfo.Id, out uint stable) ? stable : path.TargetInfo.Id);
        }

        var used = new HashSet<(Luid Adapter, uint Source)>();

        foreach (LayoutGroup group in groups)
        {
            var wanted = group.Entries.Select(e => e.Target.StableTargetId).ToHashSet();
            var adapter = group.Entries[0].Target.AdapterId;

            var candidates = reachable
                .Where(pair => pair.Key.Adapter.Equals(adapter) && wanted.IsSubsetOf(pair.Value))
                .Select(pair => pair.Key)
                .ToList();

            if (candidates.Count == 0)
            {
                error = "No display source can drive every monitor of this layout.";
                return false;
            }

            // Prefer a source that already drives one of the monitors of the group.
            var current = group.Entries
                .Where(e => e.Target.IsActive)
                .Select(e => (AdapterId: e.Target.AdapterId, Source: e.Target.CurrentSourceId))
                .FirstOrDefault();

            (Luid Adapter, uint Source)? best = null;
            bool bestIsCurrent = false;

            foreach (var candidate in candidates)
            {
                if (used.Contains(candidate))
                {
                    continue;
                }

                bool candidateIsCurrent = current.AdapterId.Equals(candidate.Adapter) && current.Source == candidate.Source;

                if (best is null)
                {
                    best = candidate;
                    bestIsCurrent = candidateIsCurrent;
                    continue;
                }

                if (candidateIsCurrent && !bestIsCurrent)
                {
                    best = candidate;
                    bestIsCurrent = true;
                }
                else if (!candidateIsCurrent && !bestIsCurrent && candidate.Source < best.Value.Source)
                {
                    best = candidate;
                }
            }

            if (best is null)
            {
                error = "There are not enough display sources for this layout.";
                return false;
            }

            group.AdapterId = best.Value.Adapter;
            group.SourceId = best.Value.Source;
            used.Add(best.Value);
        }

        return true;
    }

    private static PathInfo[] AppendDisabledPaths(
        PathInfo[] activePaths,
        DisplayConfigSnapshot all,
        HashSet<(Luid Adapter, uint TargetId)> activeTargets,
        List<TargetDetails> disabledTargets)
    {
        var list = new List<PathInfo>(activePaths.Length + disabledTargets.Count);
        list.AddRange(activePaths);
        var seen = new HashSet<(Luid Adapter, uint TargetId)>(activeTargets);

        foreach (TargetDetails target in disabledTargets)
        {
            if (!seen.Add((target.AdapterId, target.StableTargetId)))
            {
                continue;
            }

            PathInfo[] matches = all.Paths
                .Where(p => p.TargetInfo.AdapterId.Equals(target.AdapterId)
                    && (p.TargetInfo.Id == target.StableTargetId || p.TargetInfo.Id == target.TargetId))
                .Take(1)
                .ToArray();

            PathInfo disabled;
            if (matches.Length == 0)
            {
                disabled = default;
                disabled.SourceInfo.AdapterId = target.AdapterId;
                disabled.TargetInfo.AdapterId = target.AdapterId;
                disabled.TargetInfo.OutputTechnology = target.OutputTechnology;
                disabled.TargetInfo.Rotation = target.Rotation;
                disabled.TargetInfo.Scaling = target.Scaling;
                disabled.TargetInfo.RefreshRate = target.RefreshRate;
                disabled.TargetInfo.ScanLineOrdering = target.ScanLineOrdering;
                disabled.TargetInfo.TargetAvailable = true;
            }
            else
            {
                disabled = matches[0];
            }

            disabled.Flags &= ~PathFlags.Active;
            disabled.SourceInfo.ModeInfoIdx = DisplayConfigApi.PathModeIdxInvalid;
            disabled.TargetInfo.ModeInfoIdx = DisplayConfigApi.PathModeIdxInvalid;
            disabled.TargetInfo.Id = target.StableTargetId;
            list.Add(disabled);
        }

        return list.ToArray();
    }

    private static (PathInfo[] Paths, ModeInfo[] Modes) BuildConfig(List<LayoutGroup> groups)
    {
        var modes = new List<ModeInfo>();
        var paths = new List<PathInfo>();
        var sourceModeIndex = new Dictionary<string, uint>();

        // Every display source covers one rectangle of the virtual desktop and those
        // rectangles have to tile the desktop starting at its origin. A layout that
        // leaves a hole is rejected by Windows, so the whole layout is moved to the
        // top left corner when needed.
        var rectangles = new Dictionary<string, Rect>();

        foreach (LayoutGroup group in groups)
        {
            // The monitors that are on the desktop decide where the group ends up.
            rectangles[group.Key] = GroupRectangle(group);
        }

        // Windows wants exactly one source at the origin of the desktop, the one of
        // the primary display. When the primary display is not part of the layout the
        // whole desktop moves until a group of displays sits at the origin.
        if (!rectangles.Values.Any(r => r.X == 0 && r.Y == 0))
        {
            Rect first = rectangles.Values.OrderBy(r => r.X).ThenBy(r => r.Y).First();
            int moveX = -first.X;
            int moveY = -first.Y;

            foreach (string key in rectangles.Keys.ToList())
            {
                Rect rectangle = rectangles[key];
                rectangles[key] = new Rect(rectangle.X + moveX, rectangle.Y + moveY, rectangle.Width, rectangle.Height);
            }
        }

        foreach (LayoutGroup group in groups)
        {
            ResolvedEntry anchor = group.Entries[0];
            Rect rectangle = rectangles[group.Key];

            var sourceMode = new SourceMode
            {
                Width = (uint)rectangle.Width,                Height = (uint)rectangle.Height,
                PixelFormat = anchor.Entry.PixelFormat == 0 ? PixelFormat32Bpp : anchor.Entry.PixelFormat,
                Position = new PointL { X = rectangle.X, Y = rectangle.Y },
            };

            sourceModeIndex[group.Key] = (uint)modes.Count;
            modes.Add(new ModeInfo
            {
                InfoType = ModeInfoType.Source,
                Id = group.SourceId,
                AdapterId = group.AdapterId,
                Payload = new ModeInfoUnion { SourceMode = sourceMode },
            });
        }

        var targetModeIndex = new Dictionary<uint, uint>();
        var targetSignals = new Dictionary<uint, VideoSignalInfo>();

        foreach (LayoutGroup group in groups)
        {
            foreach (ResolvedEntry entry in group.Entries)
            {
                TargetDetails target = entry.Target;

                if (!targetModeIndex.TryGetValue(target.StableTargetId, out uint index))
                {
                    VideoSignalInfo signal = ResolveSignal(entry.Entry, target);
                    index = (uint)modes.Count;
                    targetModeIndex[target.StableTargetId] = index;
                    targetSignals[target.StableTargetId] = signal;
                    modes.Add(new ModeInfo
                    {
                        InfoType = ModeInfoType.Target,
                        Id = target.StableTargetId,
                        AdapterId = target.AdapterId,
                        Payload = new ModeInfoUnion { TargetMode = new TargetMode { TargetVideoSignalInfo = signal } },
                    });
                }
            }
        }

        foreach (LayoutGroup group in groups)
        {
            foreach (ResolvedEntry entry in group.Entries)
            {
                TargetDetails target = entry.Target;

                paths.Add(new PathInfo
                {
                    SourceInfo = new PathSourceInfo
                    {
                        AdapterId = group.AdapterId,
                        Id = group.SourceId,
                        ModeInfoIdx = sourceModeIndex[group.Key],
                        StatusFlags = 1,
                    },
                    TargetInfo = new PathTargetInfo
                    {
                        AdapterId = target.AdapterId,
                        Id = target.StableTargetId,
                        ModeInfoIdx = targetModeIndex[target.StableTargetId],
                        OutputTechnology = target.OutputTechnology,
                        Rotation = target.Rotation,
                        Scaling = target.Scaling,
                        RefreshRate = new Rational
                        {
                            Numerator = targetSignals[target.StableTargetId].VSyncFreq.Numerator,
                            Denominator = targetSignals[target.StableTargetId].VSyncFreq.Denominator,
                        },
                        ScanLineOrdering = target.ScanLineOrdering,
                        TargetAvailable = true,
                        StatusFlags = 1,
                    },
                    Flags = PathFlags.Active | PathFlags.SupportVirtualMode,
                });
            }
        }

        return (paths.ToArray(), modes.ToArray());
    }

    private static VideoSignalInfo ResolveSignal(ProfileEntry entry, TargetDetails target)
    {
        if (entry.TargetSignal is not null)
        {
            return entry.TargetSignal.ToNative();
        }

        if (target.ActiveSignal is not null)
        {
            return target.ActiveSignal.Value;
        }

        TargetPreferredMode preferred = DisplayConfigApi.GetTargetPreferredMode(target.AdapterId, target.TargetId);
        if (preferred.TargetVideoSignalInfo.ActiveSize.Cx > 0)
        {
            return preferred.TargetVideoSignalInfo;
        }

        return default;
    }

    private static string DescribeError(int error) => error switch
    {
        87 => "Windows rejected the layout. The combination of resolution and position is not supported.",
        5 => "Windows denied access to the display configuration.",
        6 => "Windows does not accept the display adapter of this layout.",
        31 => "The display driver could not apply the layout.",
        120 => "The display driver does not support this kind of change.",
        170 => "The display configuration is currently busy.",
        _ => $"Windows refused the layout (error {error}).",
    };

    // The values are the DISPLAYCONFIG_VIDEO_OUTPUT_TECHNOLOGY constants, where
    // "Other" is -1 and HD15 is 0.
    private static string DescribeConnector(uint technology) => technology switch
    {
        0 => "VGA",
        1 => "S-Video",
        2 => "Composite",
        3 => "Component",
        4 => "DVI",
        5 => "HDMI",
        6 => "LVDS",
        8 => "D-JPN",
        9 => "SDI",
        10 => "DisplayPort",
        11 => "DisplayPort embedded",
        12 => "UDI",
        13 => "UDI embedded",
        14 => "SDTVDongle",
        15 => "Miracast",
        16 => "IndirectWired",
        17 => "IndirectVirtual",
        18 => "DisplayPort USB tunnel",
        19 => "UDI embedded 2",
        20 => "SDR SDR",
        21 => "HDR10 SDR",
        22 => "HDR10 HDR",
        _ => "Unknown",
    };

    private readonly record struct Rect(int X, int Y, int Width, int Height)
    {
        public bool Overlaps(Rect other) =>
            X < other.X + other.Width &&
            other.X < X + Width &&
            Y < other.Y + other.Height &&
            other.Y < Y + Height;
    }

    private sealed class TargetDetails
    {
        public required string Identity { get; init; }

        public required string FriendlyName { get; init; }

        public required Luid AdapterId { get; init; }

        public required uint TargetId { get; init; }

        /// <summary>
        /// The id of the target that does not change when the monitor becomes part
        /// of a clone group. That one is used when a layout is handed to Windows.
        /// </summary>
        public required uint StableTargetId { get; init; }

        public bool Available { get; set; }

        public bool IsActive { get; set; }

        public uint OutputTechnology { get; set; }

        public uint Rotation { get; set; }

        public uint Scaling { get; set; }

        public uint ScanLineOrdering { get; set; }

        public Rational RefreshRate { get; set; }

        public VideoSignalInfo? ActiveSignal { get; set; }

        /// <summary>The source that drives this target right now.</summary>
        public uint CurrentSourceId { get; set; }
    }

    private sealed class ResolvedEntry
    {
        public ResolvedEntry(ProfileEntry entry, TargetDetails target)
        {
            Entry = entry;
            Target = target;
        }

        public ProfileEntry Entry { get; }

        public TargetDetails Target { get; }
    }

    private sealed class LayoutGroup
    {
        public required string Key { get; init; }

        public List<ResolvedEntry> Entries { get; init; } = new();

        public Luid AdapterId { get; set; }

        public uint SourceId { get; set; }
    }
}
