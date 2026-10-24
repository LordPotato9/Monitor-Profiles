using System.Text.Json;
using MonitorTool.Core.Models;

namespace MonitorTool.Core.Core;

/// <summary>
/// Keeps the saved display layouts on disk. Every layout lives in its own file so
/// that a single broken file can never take all of them down.
/// </summary>
public sealed class ProfileStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public ProfileStore(string? directory = null)
    {
        Directory = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MonitorTool",
            "Profiles");

        System.IO.Directory.CreateDirectory(Directory);
    }

    /// <summary>The folder that holds the saved layouts.</summary>
    public string Directory { get; }

    /// <summary>Reads every saved layout, newest first.</summary>
    public IReadOnlyList<DisplayProfile> Load()
    {
        var profiles = new List<DisplayProfile>();

        foreach (string file in System.IO.Directory.EnumerateFiles(Directory, "*.json"))
        {
            try
            {
                DisplayProfile? profile = JsonSerializer.Deserialize<DisplayProfile>(File.ReadAllText(file), SerializerOptions);
                if (profile is not null)
                {
                    profiles.Add(profile);
                }
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                // A damaged file is skipped instead of breaking the whole list.
            }
        }

        return profiles
            .OrderByDescending(p => p.ModifiedAt)
            .ToList();
    }

    /// <summary>Writes a layout to disk.</summary>
    public void Save(DisplayProfile profile)
    {
        profile.ModifiedAt = DateTimeOffset.Now;
        string path = PathFor(profile.Name);
        File.WriteAllText(path, JsonSerializer.Serialize(profile, SerializerOptions));
    }

    /// <summary>Removes a layout from disk.</summary>
    public bool Delete(DisplayProfile profile)
    {
        string path = PathFor(profile.Name);
        if (!File.Exists(path))
        {
            return false;
        }

        File.Delete(path);
        return true;
    }

    private string PathFor(string name)
    {
        string safe = string.Join("_", name.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries)).Trim();
        if (safe.Length == 0)
        {
            safe = "profile";
        }

        return Path.Combine(Directory, safe + ".json");
    }
}
