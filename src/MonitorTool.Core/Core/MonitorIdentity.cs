using System.Globalization;
using System.Text.RegularExpressions;

namespace MonitorTool.Core.Core;

/// <summary>
/// Turns the various Windows identifiers of a monitor into one stable key.
/// </summary>
/// <remarks>
/// Windows identifies a monitor by its Plug and Play instance, for example
/// <c>ACD1234\5&amp;1a2b3c4d&amp;1&amp;UID42</c>. That instance is recorded in the
/// <c>Enum\DISPLAY</c> registry hive and stays the same across power cycles and
/// reboots, which makes it the right anchor for remembering a monitor.
/// </remarks>
public static partial class MonitorIdentity
{
    [GeneratedRegex(@"\\DISPLAY\\(?<mfg>[^\\]+)\\(?<instance>[^\\]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RegistryKeyPattern();

    [GeneratedRegex(@"\\DISPLAY#(?<id>[^#\\]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DeviceInterfacePattern();

    [GeneratedRegex(@"\\MONITOR\\(?<id>[^\\]+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DeviceIdPattern();

    [GeneratedRegex(@"^\\\\\?\\DISPLAY#(?<mfg>[^#]+)#(?<instance>[^#]+)#", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DisplayConfigDevicePathPattern();

    /// <summary>
    /// Extracts the identity from a display configuration device path such as
    /// <c>\\?\DISPLAY#ACD1234#5&amp;1a2b3c4d&amp;1&amp;UID42#{...}</c>.
    /// </summary>
    public static string? FromDisplayConfigDevicePath(string? devicePath)
    {
        if (string.IsNullOrWhiteSpace(devicePath))
        {
            return null;
        }

        Match match = DisplayConfigDevicePathPattern().Match(devicePath);
        if (!match.Success)
        {
            return null;
        }

        return Compose(match.Groups["mfg"].Value, match.Groups["instance"].Value);
    }

    /// <summary>Builds the canonical identity key for a monitor instance.</summary>
    public static string Compose(string manufacturerCode, string instance) =>
        $"DISPLAY\\{manufacturerCode.ToUpperInvariant()}\\{instance.ToUpperInvariant()}";

    /// <summary>Extracts the identity from a Plug and Play device key such as <c>\REGISTRY\MACHINE\...\DISPLAY\ACD1234\5&amp;...</c>.</summary>
    public static string? FromDeviceKey(string? deviceKey)
    {
        if (string.IsNullOrWhiteSpace(deviceKey))
        {
            return null;
        }

        Match match = RegistryKeyPattern().Match(deviceKey);
        if (!match.Success)
        {
            return null;
        }

        return Compose(match.Groups["mfg"].Value, match.Groups["instance"].Value);
    }

    /// <summary>Extracts the identity from a monitor device interface path.</summary>
    public static string? FromDeviceInterface(string? deviceInterface)
    {
        if (string.IsNullOrWhiteSpace(deviceInterface))
        {
            return null;
        }

        Match match = DeviceInterfacePattern().Match(deviceInterface);
        return match.Success ? match.Groups["id"].Value.ToUpperInvariant() : null;
    }

    /// <summary>Extracts the identity from a <c>MONITOR\...</c> device id.</summary>
    public static string? FromDeviceId(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return null;
        }

        Match match = DeviceIdPattern().Match(deviceId);
        return match.Success ? match.Groups["id"].Value.ToUpperInvariant() : null;
    }

    /// <summary>
    /// Matches a display configuration target device path against the known monitors.
    /// The path embeds the manufacturer code and the instance without a separator,
    /// so the known identities are tried one by one.
    /// </summary>
    public static string? MatchDevicePath(string? devicePath, IEnumerable<string> knownIdentities)
    {
        if (string.IsNullOrWhiteSpace(devicePath))
        {
            return null;
        }

        string flattened = devicePath.Replace("\\", string.Empty).ToUpperInvariant();

        foreach (string identity in knownIdentities)
        {
            string[] parts = identity.Split('\\');
            if (parts.Length < 3)
            {
                continue;
            }

            string candidate = parts[1] + parts[2];
            if (flattened.Contains(candidate, StringComparison.Ordinal))
            {
                return identity;
            }
        }

        return null;
    }

    /// <summary>
    /// Reads the id of the display target from an identity key such as
    /// <c>DISPLAY\ACD1234\5&amp;1A2B3C4D&amp;1&amp;UID42</c>.
    /// </summary>
    /// <remarks>
    /// Windows creates one device instance per display target and puts the id of
    /// that target into the name of the instance as <c>UID&lt;id&gt;</c>. That id
    /// stays the same while the monitor is part of a clone group, in contrast to
    /// the id in the live display paths which Windows replaces with a temporary
    /// one whenever the clone group changes.
    /// </remarks>
    public static bool TryGetTargetId(string? identity, out uint targetId)
    {
        targetId = 0;

        if (string.IsNullOrWhiteSpace(identity))
        {
            return false;
        }

        int separator = identity.LastIndexOf('\\');
        string instance = separator >= 0 ? identity[(separator + 1)..] : identity;

        int marker = instance.LastIndexOf("UID", StringComparison.OrdinalIgnoreCase);
        if (marker < 0)
        {
            return false;
        }

        return uint.TryParse(instance[(marker + 3)..], NumberStyles.None, CultureInfo.InvariantCulture, out targetId)
            && targetId != 0;
    }

    /// <summary>
    /// Extracts a readable model name from the strings Windows stores for a monitor.
    /// The <c>FriendlyName</c> value looks like
    /// <c>@System32\drivers\dxgkrnl.sys,#303;Generic Monitor (%1);(Sample Display)</c>,
    /// where the last segment holds the model.
    /// </summary>
    public static string ExtractModelName(string? friendlyName, string? deviceDescription, string? fallback = null)
    {
        string? candidate = LastSegment(friendlyName);

        if (string.IsNullOrWhiteSpace(candidate))
        {
            candidate = LastSegment(deviceDescription);
        }

        if (string.IsNullOrWhiteSpace(candidate))
        {
            candidate = LastSegment(fallback);
        }

        return string.IsNullOrWhiteSpace(candidate) ? "Unknown display" : candidate;
    }

    private static string? LastSegment(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        string[] segments = value.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0)
        {
            return null;
        }

        string last = segments[^1].Trim();
        if (last.Length >= 2 && last[0] == '(' && last[^1] == ')')
        {
            last = last[1..^1].Trim();
        }

        return last.Length == 0 ? null : last;
    }
}
