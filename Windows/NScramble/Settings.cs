using System.Text.Json;

namespace NScramble;

/// <summary>
/// Preferences kept between launches (the Apple app's UserDefaults), in
/// <c>%LOCALAPPDATA%\NScramble\settings.json</c>. Secrets don't belong here.
/// </summary>
internal sealed class Settings
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NScramble", "settings.json");

    public bool IsMiniMode { get; set; }

    /// <summary>system, light or dark (see <see cref="AppearanceMode"/>).</summary>
    public string? Appearance { get; set; }

    /// <summary>Base URL of the sync server, e.g. <c>https://sync.example.com</c>. (The API key is in Credential Manager.)</summary>
    public string? SyncUrl { get; set; }

    /// <summary>Sync on launch, hourly while open, and every 10 solves.</summary>
    public bool AutoSync { get; set; } = true;

    /// <summary>The saved settings, or defaults if there are none or they can't be read.</summary>
    public static Settings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), JsonOptions) ?? new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    /// <summary>Saves, ignoring failures: losing a preference isn't worth interrupting the user.</summary>
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
