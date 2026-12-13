using System.IO;
using System.Text.Json;
using GigabyteG25F2Hub.Models;

namespace GigabyteG25F2Hub.Services;

public class AppSettingsData
{
    public bool OverlayEnabled { get; set; } = true;
    public string ActiveProfileId { get; set; } = string.Empty;
    public int SelectedMonitorIndex { get; set; } = 0;
    public TacticalHudSettings Hud { get; set; } = new();
    public List<CrosshairProfile> Profiles { get; set; } = new();
}

public static class ProfileStorageService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true
    };

    private static string GetSettingsPath()
    {
        string localDir = Path.Combine(AppContext.BaseDirectory, "UserData");
        try
        {
            Directory.CreateDirectory(localDir);
            return Path.Combine(localDir, "g25f2_profiles.json");
        }
        catch
        {
            string appData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "GigabyteG25F2Hub");
            Directory.CreateDirectory(appData);
            return Path.Combine(appData, "g25f2_profiles.json");
        }
    }

    public static AppSettingsData Load()
    {
        string path = GetSettingsPath();
        if (File.Exists(path))
        {
            try
            {
                string json = File.ReadAllText(path);
                var data = JsonSerializer.Deserialize<AppSettingsData>(json, JsonOpts);
                if (data != null && data.Profiles.Count > 0)
                {
                    data.Hud ??= new TacticalHudSettings();
                    return data;
                }
            }
            catch
            {
            }
        }

        var defaults = new AppSettingsData
        {
            OverlayEnabled = true,
            Hud = new TacticalHudSettings(),
            Profiles = ValorantCodeParser.GetBuiltInPresets()
        };
        defaults.ActiveProfileId = defaults.Profiles[0].Id;
        Save(defaults);
        return defaults;
    }

    public static void Save(AppSettingsData data)
    {
        try
        {
            string path = GetSettingsPath();
            string json = JsonSerializer.Serialize(data, JsonOpts);
            File.WriteAllText(path, json);
        }
        catch
        {
        }
    }

    public static void ExportProfilesToFile(string path, IEnumerable<CrosshairProfile> profiles)
    {
        string json = JsonSerializer.Serialize(profiles.ToList(), JsonOpts);
        File.WriteAllText(path, json);
    }

    public static List<CrosshairProfile> ImportProfilesFromFile(string path)
    {
        string json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<List<CrosshairProfile>>(json, JsonOpts) ?? new List<CrosshairProfile>();
    }
}
