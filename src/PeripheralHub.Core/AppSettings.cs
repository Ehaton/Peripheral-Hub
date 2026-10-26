using System.Text.Json;

namespace PeripheralHub.Core;

/// <summary>User settings, stored as JSON in %APPDATA%\PeripheralHub\settings.json.</summary>
public sealed class AppSettings
{
    static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PeripheralHub", "settings.json");

    static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public int LowBatteryThreshold { get; set; } = 20;

    // Last Bluetooth reading, shown while the keyboard is wired or on the dongle.
    public int? LastBatteryPercent { get; set; }
    public DateTimeOffset? LastBatteryTime { get; set; }

    /// <summary>"System", "Light" or "Dark".</summary>
    public string Theme { get; set; } = "System";

    /// <summary>
    /// Layouts detected on first connection, by device name. Kept so remapping layer 0 later
    /// doesn't change how keys are drawn (key widths are guessed from the default keycodes).
    /// </summary>
    public Dictionary<string, Via.KeyboardLayout> Layouts { get; set; } = [];

    /// <summary>Names the user gave lighting effects and layers, by device name.</summary>
    public Dictionary<string, DeviceNames> Names { get; set; } = [];

    public DeviceNames NamesFor(string device) =>
        Names.TryGetValue(device, out var names) ? names : Names[device] = new DeviceNames();

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new();
        }
        catch (Exception)
        {
            // A corrupt file falls back to defaults rather than blocking startup.
        }
        return new();
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
    }
}

/// <summary>User-chosen names, keyed by effect number / layer index. Missing entries use defaults.</summary>
public sealed class DeviceNames
{
    public Dictionary<int, string> Effects { get; set; } = [];
    public Dictionary<int, string> Layers { get; set; } = [];
}
