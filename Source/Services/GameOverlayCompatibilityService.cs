using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace GigabyteG25F2Hub.Services;

public class ValorantCompatibilityStatus
{
    public bool ValorantInstalled { get; set; }
    public string? ValorantExePath { get; set; }
    public int ConfigFilesFound { get; set; }
    public bool AnyExclusiveFullscreenConfig { get; set; }
    public bool DirectFlipDisabledForValorant { get; set; }
    public bool IsRunningAsAdmin { get; set; }
    public bool IsValorantCurrentlyRunning { get; set; }

    public bool IsFullyOptimized =>
        (!ValorantInstalled || (!AnyExclusiveFullscreenConfig && DirectFlipDisabledForValorant));
}

/// <summary>
/// 100% Anti-Cheat Safe compatibility helper for VALORANT and DirectX 11/12 games:
/// - Never touches game memory, DLLs, or binaries.
/// - Checks/updates standard Unreal Engine GameUserSettings.ini (FullscreenMode=1 Windowed Fullscreen) when game is closed.
/// - Configures Windows 11 per-app Graphics preference (SwapEffectUpgradeEnable=0) in HKCU\Software\Microsoft\DirectX\UserGpuPreferences
///   so Windows 11 DirectFlip ("Optimizations for windowed games") does not bypass DWM topmost overlays.
/// </summary>
public static class GameOverlayCompatibilityService
{
    private const string DirectXGpuPrefsKey = @"Software\Microsoft\DirectX\UserGpuPreferences";

    public static bool IsRunningAsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    public static bool TryRelaunchAsAdministrator()
    {
        try
        {
            string exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "GigabyteG25F2Hub.exe");
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = AppContext.BaseDirectory,
                UseShellExecute = true,
                Verb = "runas"
            };
            Process.Start(psi);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static ValorantCompatibilityStatus InspectValorantStatus()
    {
        var status = new ValorantCompatibilityStatus
        {
            IsRunningAsAdmin = IsRunningAsAdministrator(),
            IsValorantCurrentlyRunning = Process.GetProcessesByName("VALORANT-Win64-Shipping").Length > 0
        };

        status.ValorantExePath = LocateValorantExecutable();
        status.ValorantInstalled = !string.IsNullOrWhiteSpace(status.ValorantExePath) || Directory.Exists(GetValorantConfigRoot());

        if (!string.IsNullOrWhiteSpace(status.ValorantExePath))
        {
            status.DirectFlipDisabledForValorant = IsDirectFlipDisabledForExe(status.ValorantExePath);
        }

        var iniFiles = FindValorantConfigFiles();
        status.ConfigFilesFound = iniFiles.Count;

        foreach (string ini in iniFiles)
        {
            try
            {
                string[] lines = File.ReadAllLines(ini);
                bool hasExclusive = lines.Any(l =>
                    l.Trim().Equals("FullscreenMode=0", StringComparison.OrdinalIgnoreCase) ||
                    l.Trim().Equals("LastConfirmedFullscreenMode=0", StringComparison.OrdinalIgnoreCase) ||
                    l.Trim().Equals("PreferredFullscreenMode=0", StringComparison.OrdinalIgnoreCase));

                if (hasExclusive)
                {
                    status.AnyExclusiveFullscreenConfig = true;
                }
            }
            catch
            {
            }
        }

        return status;
    }

    /// <summary>
    /// Applies both Windows 11 DirectFlip per-app bypass AND Unreal Engine Windowed Fullscreen (FullscreenMode=1)
    /// across all VALORANT GameUserSettings.ini profiles.
    /// </summary>
    public static (bool Success, string Message) ApplyValorantOverlayFix(int nativeWidth = 1920, int nativeHeight = 1080)
    {
        if (Process.GetProcessesByName("VALORANT-Win64-Shipping").Length > 0)
        {
            return (false, "VALORANT đang chạy! Hãy thoát game VALORANT trước rồi bấm nút này (hoặc trong game chọn Hình ảnh -> Chế độ hiển thị -> Toàn màn hình cửa sổ).");
        }

        int updatedInis = 0;
        foreach (string ini in FindValorantConfigFiles())
        {
            if (TryPatchGameUserSettingsToWindowedFullscreen(ini, nativeWidth, nativeHeight))
            {
                updatedInis++;
            }
        }

        string? exePath = LocateValorantExecutable();
        bool directFlipFixed = false;
        if (!string.IsNullOrWhiteSpace(exePath))
        {
            directFlipFixed = DisableDirectFlipForExecutable(exePath);
        }

        var sb = new StringBuilder();
        sb.Append($"Đã tối ưu xong! ");
        if (updatedInis > 0)
            sb.Append($"Chuyển {updatedInis} hồ sơ cấu hình VALORANT sang 'Toàn màn hình cửa sổ' ({nativeWidth}x{nativeHeight}). ");
        if (directFlipFixed)
            sb.Append("Đã tắt DirectFlip (Optimizations for windowed games) cho VALORANT để Windows DWM luôn hiển thị tâm ngắm đè lên game.");

        return (true, sb.ToString().Trim());
    }

    /// <summary>
    /// Disables Windows 11 DirectFlip ("Optimizations for windowed games") for ANY chosen game .exe
    /// so DWM always composites topmost overlays above that game in Borderless/Windowed Fullscreen mode.
    /// </summary>
    public static bool DisableDirectFlipForExecutable(string exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return false;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(DirectXGpuPrefsKey, true);
            if (key == null) return false;

            string existing = key.GetValue(exePath)?.ToString() ?? string.Empty;
            var parts = existing
                .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(p => !p.StartsWith("SwapEffectUpgradeEnable=", StringComparison.OrdinalIgnoreCase))
                .ToList();

            parts.Add("SwapEffectUpgradeEnable=0");
            string newVal = string.Join(";", parts) + ";";
            key.SetValue(exePath, newVal, RegistryValueKind.String);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool IsDirectFlipDisabledForExe(string exePath)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(DirectXGpuPrefsKey, false);
            string val = key?.GetValue(exePath)?.ToString() ?? string.Empty;
            return val.Contains("SwapEffectUpgradeEnable=0", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static bool TryPatchGameUserSettingsToWindowedFullscreen(string iniPath, int nativeW, int nativeH)
    {
        try
        {
            var attrs = File.GetAttributes(iniPath);
            if ((attrs & FileAttributes.ReadOnly) != 0)
            {
                File.SetAttributes(iniPath, attrs & ~FileAttributes.ReadOnly);
            }

            var lines = File.ReadAllLines(iniPath).ToList();
            int sectionIdx = lines.FindIndex(l => l.Trim().Equals("[/Script/ShooterGame.ShooterGameUserSettings]", StringComparison.OrdinalIgnoreCase));
            if (sectionIdx < 0)
            {
                sectionIdx = lines.FindIndex(l => l.Trim().Equals("[/Script/Engine.GameUserSettings]", StringComparison.OrdinalIgnoreCase));
            }
            if (sectionIdx < 0) return false;

            int nextSectionIdx = lines.Count;
            for (int i = sectionIdx + 1; i < lines.Count; i++)
            {
                string t = lines[i].Trim();
                if (t.StartsWith('[') && t.EndsWith(']'))
                {
                    nextSectionIdx = i;
                    break;
                }
            }

            UpsertIniKey(lines, sectionIdx, ref nextSectionIdx, "FullscreenMode", "1");
            UpsertIniKey(lines, sectionIdx, ref nextSectionIdx, "LastConfirmedFullscreenMode", "1");
            UpsertIniKey(lines, sectionIdx, ref nextSectionIdx, "PreferredFullscreenMode", "1");
            UpsertIniKey(lines, sectionIdx, ref nextSectionIdx, "ResolutionSizeX", nativeW.ToString());
            UpsertIniKey(lines, sectionIdx, ref nextSectionIdx, "ResolutionSizeY", nativeH.ToString());
            UpsertIniKey(lines, sectionIdx, ref nextSectionIdx, "LastUserConfirmedResolutionSizeX", nativeW.ToString());
            UpsertIniKey(lines, sectionIdx, ref nextSectionIdx, "LastUserConfirmedResolutionSizeY", nativeH.ToString());
            UpsertIniKey(lines, sectionIdx, ref nextSectionIdx, "bShouldLetterbox", "False");
            UpsertIniKey(lines, sectionIdx, ref nextSectionIdx, "LastConfirmedShouldLetterbox", "False");

            File.WriteAllLines(iniPath, lines);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static void UpsertIniKey(List<string> lines, int sectionIdx, ref int nextSectionIdx, string key, string value)
    {
        string prefix = key + "=";
        for (int i = sectionIdx + 1; i < nextSectionIdx; i++)
        {
            if (lines[i].TrimStart().StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                lines[i] = $"{key}={value}";
                return;
            }
        }

        lines.Insert(nextSectionIdx, $"{key}={value}");
        nextSectionIdx++;
    }

    private static string GetValorantConfigRoot() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "VALORANT", "Saved", "Config");

    private static List<string> FindValorantConfigFiles()
    {
        var result = new List<string>();
        string root = GetValorantConfigRoot();
        if (!Directory.Exists(root)) return result;

        try
        {
            result.AddRange(Directory.GetFiles(root, "GameUserSettings.ini", SearchOption.AllDirectories));
        }
        catch
        {
        }
        return result;
    }

    public static string? LocateValorantExecutable()
    {
        // 1. Check standard RiotClientInstalls.json in C:\ProgramData\Riot Games
        try
        {
            string riotJson = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Riot Games",
                "RiotClientInstalls.json");

            if (File.Exists(riotJson))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(riotJson));
                if (doc.RootElement.TryGetProperty("rc_default", out var rcProp))
                {
                    string? rcPath = rcProp.GetString();
                    if (!string.IsNullOrWhiteSpace(rcPath))
                    {
                        string? riotRoot = Directory.GetParent(rcPath)?.Parent?.FullName;
                        if (!string.IsNullOrWhiteSpace(riotRoot))
                        {
                            string candidate = Path.Combine(riotRoot, "VALORANT", "live", "ShooterGame", "Binaries", "Win64", "VALORANT-Win64-Shipping.exe");
                            if (File.Exists(candidate)) return Path.GetFullPath(candidate);
                        }
                    }
                }
            }
        }
        catch
        {
        }

        // 2. Scan all fixed drives for :\Riot Games\VALORANT\live\ShooterGame\Binaries\Win64\VALORANT-Win64-Shipping.exe
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
        {
            string candidate = Path.Combine(drive.RootDirectory.FullName, "Riot Games", "VALORANT", "live", "ShooterGame", "Binaries", "Win64", "VALORANT-Win64-Shipping.exe");
            if (File.Exists(candidate)) return candidate;
        }

        return null;
    }
}
