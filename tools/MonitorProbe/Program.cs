using MonitorTool.Core.Core;
using MonitorTool.Core.Models;
using MonitorTool.Core.Native;

Console.OutputEncoding = System.Text.Encoding.UTF8;

string command = args.Length > 0 ? args[0].ToLowerInvariant() : "dump";
var service = new DisplayService();

int failures = 0;

void Check(string what, bool ok, string detail = "")
{
    Console.WriteLine($"    [{(ok ? "PASS" : "FAIL")}] {what}{(detail.Length > 0 ? "  (" + detail + ")" : string.Empty)}");
    if (!ok)
    {
        failures++;
    }
}

void Dump(string label)
{
    DisplaySnapshot snapshot = service.Capture();
    Console.WriteLine($"--- {label} ---");
    Console.WriteLine($"    active={snapshot.ActiveCount} connected={snapshot.PresentCount} remembered={snapshot.RememberedCount}");
    foreach (MonitorInfo monitor in snapshot.Monitors)
    {
        Console.WriteLine($"    {monitor.Name,-18} {monitor.StateText,-10} {monitor.DetailText}{(monitor.CloneGroup is null ? string.Empty : "  [" + monitor.CloneGroup + "]")}");
    }
}

switch (command)
{
    case "dump":
        Dump("CURRENT STATE");
        break;

    case "db":
        {
            DisplayConfigSnapshot saved = DisplayConfigApi.QueryDatabaseCurrent(out uint topology);
            Console.WriteLine($"--- PERSISTED DATABASE (topology=0x{topology:X}, {saved.Paths.Length} paths, {saved.Modes.Length} modes) ---");
            foreach (PathInfo path in saved.Paths)
            {
                TargetDeviceName name = DisplayConfigApi.GetTargetName(path.TargetInfo.AdapterId, path.TargetInfo.Id);
                Console.WriteLine($"    {(path.IsActive ? "ACTIVE  " : "INACTIVE")} src={path.SourceInfo.AdapterId}:{path.SourceInfo.Id} target={path.TargetInfo.AdapterId}:{path.TargetInfo.Id} avail={path.TargetInfo.TargetAvailable} modeSrc={path.SourceInfo.ModeInfoIdx:X8} modeTgt={path.TargetInfo.ModeInfoIdx:X8} name={name.MonitorFriendlyDeviceName}");
            }
            break;
        }

    case "clone":
        {
            DisplaySnapshot snapshot = service.Capture();
            MonitorInfo[] active = snapshot.Active.Take(2).ToArray();
            if (active.Length < 2)
            {
                Console.WriteLine("Need two active monitors.");
                break;
            }

            DisplayProfile mirrored = LayoutBuilder.WithMirrors(LayoutBuilder.FromCurrent(snapshot), active.Select(m => m.Id));
            ApplyResult result = service.Apply(mirrored);
            Console.WriteLine($"apply: success={result.Success} {result.Message}");
            Dump("AFTER CLONE");
            break;
        }

    case "extend":
        {
            DisplayProfile profile = LayoutBuilder.WithoutMirrors(LayoutBuilder.FromCurrent(service.Capture()));
            ApplyResult result = service.Apply(profile);
            Console.WriteLine($"apply: success={result.Success} {result.Message}");
            Dump("AFTER EXTEND");
            break;
        }

    case "set":
        {
            // set <index>=<x>,<y> [<index>=<x>,<y> ...]
            DisplayProfile profile = LayoutBuilder.FromCurrent(service.Capture());
            MonitorInfo[] active = service.Capture().Active.ToArray();
            foreach (string argument in args.Skip(1))
            {
                string[] parts = argument.Split('=', 2);
                int index = int.Parse(parts[0]);
                string[] position = parts[1].Split(',');
                ProfileEntry entry = profile.Entries.First(e => e.MonitorId == active[index].Id);
                entry.X = int.Parse(position[0]);
                entry.Y = int.Parse(position[1]);
            }

            ApplyResult result = service.Apply(profile);
            Console.WriteLine($"apply: success={result.Success} {result.Message}");
            Dump("AFTER SET");
            break;
        }

    case "drop":
        {
            int keep = args.Length > 1 ? int.Parse(args[1]) : 0;
            DisplaySnapshot snapshot = service.Capture();
            DisplayProfile profile = LayoutBuilder.FromCurrent(snapshot);

            MonitorInfo[] active = snapshot.Active.ToArray();
            if (active.Length <= 1)
            {
                Console.WriteLine("Need at least two active monitors.");
                break;
            }

            MonitorInfo victim = active[Math.Clamp(keep, 0, active.Length - 1)];
            Console.WriteLine($"dropping {victim.Name}");
            profile = LayoutBuilder.Without(profile, new[] { victim.Id });

            ApplyResult result = service.Apply(profile);
            Console.WriteLine($"apply: success={result.Success} {result.Message}");
            Dump("AFTER DROP");
            break;
        }

    case "enable":
        {
            DisplaySnapshot snapshot = service.Capture();
            DisplayProfile profile = LayoutBuilder.FromCurrent(snapshot);

            MonitorInfo? candidate = snapshot.Present.FirstOrDefault(m => !m.IsActive);
            if (candidate is null)
            {
                Console.WriteLine("No connected monitor is switched off.");
                break;
            }

            Console.WriteLine($"enabling {candidate.Name}");
            profile = LayoutBuilder.With(profile, new[] { candidate.Id });

            ApplyResult result = service.Apply(profile);
            Console.WriteLine($"apply: success={result.Success} {result.Message}");
            Dump("AFTER ENABLE");
            break;
        }

    case "reset":
        {
            // A simple reference arrangement: the first two displays of the desktop
            // next to each other, everything else switched off.
            DisplayProfile profile = LayoutBuilder.FromCurrent(service.Capture());
            MonitorInfo[] onDesktop = service.Capture().Active.ToArray();

            foreach (ProfileEntry entry in profile.Entries)
            {
                entry.CloneGroup = null;
                entry.Enabled = false;
                entry.X = 0;
                entry.Y = 0;
            }

            int offset = 0;
            foreach (MonitorInfo monitor in onDesktop.Take(2))
            {
                ProfileEntry entry = profile.Entries.First(e => e.MonitorId == monitor.Id);
                entry.Enabled = true;
                entry.X = offset;
                entry.Y = 0;
                offset += Math.Max(monitor.Width, 1);
            }

            ApplyResult result = service.Apply(profile);
            Console.WriteLine($"apply: success={result.Success} {result.Message}");
            Dump("AFTER RESET");
            break;
        }

    case "restore":
        {
            // Apply a saved layout by name, for example "restore Desk".
            string name = args.Length > 1 ? args[1] : "Desk";
            ProfileStore store = new();
            DisplayProfile? saved = store.Load().FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));

            if (saved is null)
            {
                Console.WriteLine($"no layout called '{name}' in {store.Directory}");
                break;
            }

            ApplyResult result = service.Apply(saved);
            Console.WriteLine($"apply '{name}': success={result.Success} {result.Message}");
            Dump($"AFTER RESTORE '{name}'");
            break;
        }

    case "u-sim":
        {
            Console.WriteLine("=== end to end test of the user interface flows ===");
            Console.WriteLine();

            DisplaySnapshot snapshot = service.Capture();
            MonitorInfo[] active = snapshot.Active.ToArray();
            Console.WriteLine($"  setup: {active.Length} active displays");

            if (active.Length < 2)
            {
                Console.WriteLine("  need two active displays for the test");
                break;
            }

            // The layout the machine is in right now. It is put back at the end so the
            // test never leaves the desktop in a different state than it found it.
            DisplayProfile restore = LayoutBuilder.FromCurrent(snapshot);

            // 1. Duplicate every display.
            DisplayProfile draft = LayoutBuilder.FromCurrent(snapshot);
            draft = LayoutBuilder.WithMirrors(draft, active.Select(m => m.Id));
            ApplyResult applied = service.Apply(draft);

            DisplaySnapshot afterClone = service.Capture();
            Check("duplicate succeeded", applied.Success, applied.Message);
            Check("all displays are still on the desktop", afterClone.ActiveCount == active.Length);
            Check("all displays show the same picture", afterClone.Active.All(m => m.CloneGroup is not null) && afterClone.Active.Select(m => m.CloneGroup).Distinct().Count() == 1);

            // 2. Extend them again.
            draft = LayoutBuilder.WithoutMirrors(draft);
            applied = service.Apply(draft);

            DisplaySnapshot afterExtend = service.Capture();
            Check("extend succeeded", applied.Success, applied.Message);
            Check("all displays are on the desktop", afterExtend.ActiveCount == active.Length);
            Check("no display is mirrored any more", afterExtend.Active.All(m => m.CloneGroup is null));

            // 3. Disconnect the last display.
            MonitorInfo dropped = active[^1];
            draft = LayoutBuilder.Without(draft, new[] { dropped.Id });
            applied = service.Apply(draft);

            DisplaySnapshot afterDrop = service.Capture();
            Check("disconnect succeeded", applied.Success, applied.Message);
            Check("one display less is left", afterDrop.ActiveCount == active.Length - 1);
            Check("the display that was dropped is no longer in use", afterDrop.Monitors.All(m => m.Id != dropped.Id || !m.IsActive));

            // 4. Bring it back.
            draft = LayoutBuilder.With(draft, new[] { dropped.Id });
            applied = service.Apply(draft);

            DisplaySnapshot afterEnable = service.Capture();
            Check("enable succeeded", applied.Success, applied.Message);
            Check("all displays are back", afterEnable.ActiveCount == active.Length);

            // 5. Save the layout, read it back and apply it.
            string folder = Path.Combine(Path.GetTempPath(), "MonitorToolTest");
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }

            var store = new ProfileStore(folder);
            DisplayProfile saved = LayoutBuilder.Copy(draft);
            saved.Name = "test layout";
            store.Save(saved);

            DisplayProfile? loaded = store.Load().FirstOrDefault();
            Check("the saved layout can be read back", loaded is not null);
            applied = service.Apply(loaded!);
            Check("the saved layout can be applied", applied.Success, applied.Message);

            // 6. A remembered display that is switched off joins the layout.
            DisplaySnapshot current = service.Capture();
            MonitorInfo? remembered = current.Remembered.FirstOrDefault();
            if (remembered is null)
            {
                Console.WriteLine("    (no remembered display on this machine, skipping the last check)");
            }
            else
            {
                DisplayProfile withRemembered = LayoutBuilder.WithMirrors(LayoutBuilder.FromCurrent(current), new[] { active[0].Id, remembered.Id });
                ProfileEntry rememberedEntry = withRemembered.Entries.First(e => e.MonitorId == remembered.Id);

                Check("the remembered display is part of the layout", rememberedEntry.Enabled);
                Check("the remembered display is in the mirrored group", rememberedEntry.CloneGroup is not null);

                applied = service.Apply(withRemembered);
                Check("applying a layout with a switched off display still works", applied.Success, applied.Message);
                Check("the switched off display is reported as not connected", applied.Skipped.Any(s => s == remembered.Name), string.Join(", ", applied.Skipped));
            }

            // 7. A display that is connected but switched off joins the mirrored group.
            DisplaySnapshot beforeIdle = service.Capture();
            MonitorInfo? idle = beforeIdle.Present.FirstOrDefault(m => !m.IsActive);
            if (idle is null)
            {
                Console.WriteLine("    (no connected display that is switched off, skipping the check)");
            }
            else
            {
                DisplayProfile withIdle = LayoutBuilder.WithMirrors(LayoutBuilder.FromCurrent(beforeIdle), new[] { active[0].Id, idle.Id });
                applied = service.Apply(withIdle);

                DisplaySnapshot afterIdle = service.Capture();
                MonitorInfo? joined = afterIdle.Monitors.FirstOrDefault(m => m.Id == idle.Id);

                Check("a display that was switched off joins the mirrored group", applied.Success && joined is not null && joined.IsActive && joined.IsMirrored, applied.Message);
            }

            // 8. A display that is switched off can be switched on next to a clone group.
            //    Windows hands out a temporary id for a monitor that is part of a clone
            //    group and that id is only accepted while the group stays the same.
            MonitorInfo? offDisplay = snapshot.Present.FirstOrDefault(m => !m.IsActive);
            if (active.Length < 3 || offDisplay is null)
            {
                Console.WriteLine("    (need three displays and one that is switched off for the clone group test, skipping the check)");
            }
            else
            {
                DisplayProfile group = LayoutBuilder.Copy(LayoutBuilder.FromCurrent(snapshot));

                ProfileEntry first = group.Entries.First(e => e.MonitorId == active[0].Id);
                ProfileEntry second = group.Entries.First(e => e.MonitorId == active[1].Id);
                ProfileEntry third = group.Entries.First(e => e.MonitorId == active[2].Id);

                int groupWidth = Math.Min(first.Width, second.Width);
                int groupHeight = Math.Min(first.Height, second.Height);

                first.CloneGroup = "clone";
                second.CloneGroup = "clone";
                first.Width = groupWidth;
                first.Height = groupHeight;
                second.Width = groupWidth;
                second.Height = groupHeight;
                first.X = 0;
                first.Y = 0;
                second.X = 0;
                second.Y = 0;
                third.X = groupWidth;
                third.Y = 0;

                ProfileEntry off = group.Entries.First(e => e.MonitorId == offDisplay.Id);
                off.Enabled = false;
                off.X = groupWidth + third.Width;
                off.Y = 0;

                applied = service.Apply(group);
                Check("a layout with a clone group can be applied", applied.Success, applied.Message);

                off.Enabled = true;
                applied = service.Apply(group);
                Check("a display can be switched on next to a clone group", applied.Success, applied.Message);

                DisplaySnapshot afterGroup = service.Capture();
                Check("the switched on display joined the desktop", afterGroup.Monitors.Any(m => m.Id == offDisplay.Id && m.IsActive));
            }

            // 9. Put the machine back the way it was. The layout that was captured at
            //    the start of the test is applied, so nothing depends on the name of a
            //    particular monitor.
            service.Apply(restore);
            Console.WriteLine();
            Console.WriteLine(failures == 0 ? "    ALL CHECKS PASSED" : $"    {failures} CHECK(S) FAILED");
            Dump("FINAL STATE");
            break;
        }

    default:
        Console.WriteLine("commands: dump | clone | extend | set <i>=<x>,<y> | drop [index] | enable | reset | restore <name> | u-sim");
        break;
}
