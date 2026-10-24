using Microsoft.Win32;
using MonitorTool.Core.Models;

namespace MonitorTool.Core.Core;

/// <summary>A monitor that Windows still remembers from an earlier session.</summary>
public sealed class RememberedMonitor
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    public string? RegistryKey { get; init; }

    public string? DeviceInterface { get; init; }

    public bool HasEdid { get; init; }

    /// <summary>
    /// The id of the display output this monitor was plugged into, taken from the
    /// <c>UID&lt;id&gt;</c> part of the instance name. Zero when the instance does
    /// not belong to an output, for example when it comes from a different adapter.
    /// </summary>
    public uint TargetId { get; init; }
}

/// <summary>
/// Reads the Plug and Play device tree to find every monitor this machine has ever seen.
/// Windows keeps these entries even after a monitor is powered off, which is what makes
/// it possible to offer a remembered monitor in the user interface.
/// </summary>
public static class MonitorRegistry
{
    private const string DisplayEnumRoot = @"SYSTEM\CurrentControlSet\Enum\DISPLAY";

    public static IReadOnlyList<RememberedMonitor> Scan()
    {
        var result = new List<RememberedMonitor>();

        using RegistryKey? root = Registry.LocalMachine.OpenSubKey(DisplayEnumRoot);
        if (root is null)
        {
            return result;
        }

        foreach (string manufacturerCode in root.GetSubKeyNames())
        {
            using RegistryKey? manufacturer = root.OpenSubKey(manufacturerCode);
            if (manufacturer is null)
            {
                continue;
            }

            foreach (string instance in manufacturer.GetSubKeyNames())
            {
                using RegistryKey? instanceKey = manufacturer.OpenSubKey(instance);
                if (instanceKey is null)
                {
                    continue;
                }

                string? friendlyName = instanceKey.GetValue("FriendlyName") as string;
                string? deviceDescription = instanceKey.GetValue("DeviceDesc") as string;

                string identity = MonitorIdentity.Compose(manufacturerCode, instance);
                MonitorIdentity.TryGetTargetId(identity, out uint targetId);

                result.Add(new RememberedMonitor
                {
                    Id = identity,
                    Name = MonitorIdentity.ExtractModelName(friendlyName, deviceDescription),
                    RegistryKey = $"{DisplayEnumRoot}\\{manufacturerCode}\\{instance}",
                    HasEdid = HasEdid(instanceKey),
                    TargetId = targetId,
                });
            }
        }

        return result;
    }

    private static bool HasEdid(RegistryKey instanceKey)
    {
        using RegistryKey? parameters = instanceKey.OpenSubKey("Device Parameters");
        if (parameters is null)
        {
            return false;
        }

        object? edid = parameters.GetValue(string.Empty);
        return edid is byte[] { Length: > 0 };
    }
}
