using System.Runtime.InteropServices;

namespace GigabyteG25F2Hub.Services;

public enum DisplayScalingMode
{
    FullStretch = 0,   // DISPLAYCONFIG_SCALING_STRETCHED (3) - Stretches 1280x720 or 4:3 edge-to-edge across full screen!
    AspectRatio = 1,   // DISPLAYCONFIG_SCALING_ASPECTRATIOCENTEREDMAX (4) - Full height, preserves aspect ratio
    CenterNoScale = 2  // DISPLAYCONFIG_SCALING_CENTERED (2) - 1:1 unscaled centered box
}

public class DisplayResolutionMode
{
    public int Width { get; set; }
    public int Height { get; set; }
    public int MaxHz { get; set; }
    public string AspectRatio { get; set; } = "16:9";
    public string TagNote { get; set; } = string.Empty;

    public string Key => $"{Width}x{Height}";

    public string DisplayLabel =>
        string.IsNullOrWhiteSpace(TagNote)
            ? $"{Width} × {Height}  ({AspectRatio} · Tối đa {MaxHz}Hz)"
            : $"{Width} × {Height}  ({AspectRatio} — {TagNote} · {MaxHz}Hz)";
}

/// <summary>
/// Switches live monitor resolution & aspect ratio scaling using the modern Windows CCD API
/// (QueryDisplayConfig + SetDisplayConfig with DISPLAYCONFIG_SCALING_STRETCHED = 3).
/// Ensures non-native resolutions (like 1280x720 or 4:3 1280x960) stretch 100% FULL SCREEN
/// across the entire panel on Intel, NVIDIA, and AMD GPUs instead of shrinking into a centered box!
/// </summary>
public static class DisplayResolutionService
{
    private const int ENUM_CURRENT_SETTINGS = -1;

    private const uint DM_PELSWIDTH = 0x00080000;
    private const uint DM_PELSHEIGHT = 0x00100000;
    private const uint DM_DISPLAYFREQUENCY = 0x00400000;
    private const uint DM_DISPLAYFIXEDOUTPUT = 0x20000000;

    private const uint DMDFO_DEFAULT = 0;
    private const uint DMDFO_CENTER = 1;
    private const uint DMDFO_STRETCH = 2;
    private const uint CDS_UPDATEREGISTRY = 0x00000001;

    // Windows CCD (Connecting and Configuring Displays) constants
    private const uint QDC_ONLY_ACTIVE_PATHS = 0x00000002;
    private const uint DISPLAYCONFIG_MODE_INFO_TYPE_SOURCE = 1;
    private const uint DISPLAYCONFIG_MODE_INFO_TYPE_TARGET = 2;

    private const uint DISPLAYCONFIG_SCALING_IDENTITY = 1;
    private const uint DISPLAYCONFIG_SCALING_CENTERED = 2;
    private const uint DISPLAYCONFIG_SCALING_STRETCHED = 3;
    private const uint DISPLAYCONFIG_SCALING_ASPECTRATIOCENTEREDMAX = 4;

    private const uint SDC_USE_SUPPLIED_DISPLAY_CONFIG = 0x00000020;
    private const uint SDC_APPLY = 0x00000080;
    private const uint SDC_SAVE_TO_DATABASE = 0x00000200;
    private const uint SDC_ALLOW_CHANGES = 0x00000400;

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID
    {
        public uint LowPart;
        public int HighPart;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_SOURCE_INFO
    {
        public LUID adapterId;
        public uint id;
        public uint modeInfoIdx;
        public uint statusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_TARGET_INFO
    {
        public LUID adapterId;
        public uint id;
        public uint modeInfoIdx;
        public uint outputTechnology;
        public uint rotation;
        public uint scaling;
        public uint refreshRateNumerator;
        public uint refreshRateDenominator;
        public uint scanLineOrdering;
        public int targetAvailable;
        public uint statusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_INFO
    {
        public DISPLAYCONFIG_PATH_SOURCE_INFO sourceInfo;
        public DISPLAYCONFIG_PATH_TARGET_INFO targetInfo;
        public uint flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_MODE_INFO
    {
        public uint infoType;
        public uint id;
        public LUID adapterId;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 48)]
        public byte[] modeInfo;
    }

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(
        uint flags, out uint numPathArrayElements, out uint numModeInfoArrayElements);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(
        uint flags,
        ref uint numPathArrayElements,
        [Out] DISPLAYCONFIG_PATH_INFO[] pathArray,
        ref uint numModeInfoArrayElements,
        [Out] DISPLAYCONFIG_MODE_INFO[] modeInfoArray,
        IntPtr currentTopologyId);

    [DllImport("user32.dll")]
    private static extern int SetDisplayConfig(
        uint numPathArrayElements,
        [In] DISPLAYCONFIG_PATH_INFO[] pathArray,
        uint numModeInfoArrayElements,
        [In] DISPLAYCONFIG_MODE_INFO[] modeInfoArray,
        uint flags);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmDeviceName;
        public ushort dmSpecVersion;
        public ushort dmDriverVersion;
        public ushort dmSize;
        public ushort dmDriverExtra;
        public uint dmFields;
        public int dmPositionX;
        public int dmPositionY;
        public uint dmDisplayOrientation;
        public uint dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmFormName;
        public ushort dmLogPixels;
        public uint dmBitsPerPel;
        public uint dmPelsWidth;
        public uint dmPelsHeight;
        public uint dmDisplayFlags;
        public uint dmDisplayFrequency;
        public uint dmICMMethod;
        public uint dmICMIntent;
        public uint dmMediaType;
        public uint dmDitherType;
        public uint dmReserved1;
        public uint dmReserved2;
        public uint dmPanningWidth;
        public uint dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string? lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int ChangeDisplaySettingsEx(
        string? lpszDeviceName, ref DEVMODE lpDevMode, IntPtr hwnd, uint dwflags, IntPtr lParam);

    public static (int Width, int Height, int Hz) GetCurrentResolution(string? deviceName)
    {
        var dm = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };
        if (EnumDisplaySettings(string.IsNullOrWhiteSpace(deviceName) ? null : deviceName, ENUM_CURRENT_SETTINGS, ref dm))
        {
            return ((int)dm.dmPelsWidth, (int)dm.dmPelsHeight, (int)dm.dmDisplayFrequency);
        }
        return (1920, 1080, 60);
    }

    public static List<DisplayResolutionMode> GetSupportedResolutions(string? deviceName)
    {
        string? dev = string.IsNullOrWhiteSpace(deviceName) ? null : deviceName;
        var dm = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };
        var map = new Dictionary<(int W, int H), int>();

        int i = 0;
        while (EnumDisplaySettings(dev, i++, ref dm))
        {
            if (dm.dmBitsPerPel >= 32 && dm.dmPelsWidth >= 800 && dm.dmPelsHeight >= 600)
            {
                var key = ((int)dm.dmPelsWidth, (int)dm.dmPelsHeight);
                int hz = (int)dm.dmDisplayFrequency;
                if (!map.TryGetValue(key, out int prevHz) || hz > prevHz)
                {
                    map[key] = hz;
                }
            }
        }

        if (map.Count == 0)
        {
            map[(1920, 1080)] = 120;
            map[(1280, 720)] = 120;
        }

        int maxAreaW = map.Keys.Max(k => k.W);
        int maxAreaH = map.Keys.Where(k => k.W == maxAreaW).Max(k => k.H);

        return map
            .Select(kv => new DisplayResolutionMode
            {
                Width = kv.Key.W,
                Height = kv.Key.H,
                MaxHz = kv.Value,
                AspectRatio = ComputeAspectRatioString(kv.Key.W, kv.Key.H),
                TagNote = GetTacticalResolutionTag(kv.Key.W, kv.Key.H, maxAreaW, maxAreaH)
            })
            .OrderByDescending(m => m.Width * m.Height)
            .ThenByDescending(m => m.Width)
            .ToList();
    }

    public static bool TryApplyResolution(
        string? deviceName,
        int targetWidth,
        int targetHeight,
        DisplayScalingMode scaling,
        int preferredHz,
        out string message)
    {
        string? dev = string.IsNullOrWhiteSpace(deviceName) ? null : deviceName;
        int bestHz = FindBestRefreshRate(dev, targetWidth, targetHeight, preferredHz);

        // 1. Primary Method: Modern Windows CCD SetDisplayConfig with explicit GPU Full-Panel Scaling!
        // This guarantees 1280x720 and 4:3 Stretched fill 100% of the monitor on Intel UHD, NVIDIA, and AMD GPUs
        // instead of shrinking into a centered 1:1 box with black borders!
        if (TryApplyViaCcdDisplayConfig(dev, targetWidth, targetHeight, scaling))
        {
            string ratio = ComputeAspectRatioString(targetWidth, targetHeight);
            string scaleName = scaling switch
            {
                DisplayScalingMode.FullStretch => "Full màn hình 100% (Không viền đen)",
                DisplayScalingMode.CenterNoScale => "Căn giữa 1:1",
                _ => "Giữ tỉ lệ khung hình"
            };
            var (_, _, liveHz) = GetCurrentResolution(dev);
            message = $"Đã chuyển sang {targetWidth} × {targetHeight} ({ratio} · {(liveHz > 0 ? liveHz : bestHz)}Hz · {scaleName})!";
            return true;
        }

        // 2. Fallback Method: Pick exact enumerated DEVMODE matching desired dmDisplayFixedOutput + CDS_UPDATEREGISTRY
        uint desiredFixedOut = scaling switch
        {
            DisplayScalingMode.FullStretch => DMDFO_STRETCH,
            DisplayScalingMode.CenterNoScale => DMDFO_CENTER,
            _ => DMDFO_DEFAULT
        };

        var dm = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };
        DEVMODE? matchedDm = null;
        int idx = 0;
        while (EnumDisplaySettings(dev, idx++, ref dm))
        {
            if (dm.dmPelsWidth == targetWidth &&
                dm.dmPelsHeight == targetHeight &&
                dm.dmBitsPerPel == 32 &&
                dm.dmDisplayFrequency == bestHz &&
                dm.dmDisplayFixedOutput == desiredFixedOut)
            {
                matchedDm = dm;
                break;
            }
        }

        if (matchedDm == null)
        {
            var fallbackDm = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };
            if (!EnumDisplaySettings(dev, ENUM_CURRENT_SETTINGS, ref fallbackDm))
            {
                message = "Không đọc được cấu hình màn hình hiện tại.";
                return false;
            }
            fallbackDm.dmPelsWidth = (uint)targetWidth;
            fallbackDm.dmPelsHeight = (uint)targetHeight;
            fallbackDm.dmDisplayFrequency = (uint)bestHz;
            fallbackDm.dmDisplayFixedOutput = desiredFixedOut;
            fallbackDm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY | DM_DISPLAYFIXEDOUTPUT;
            matchedDm = fallbackDm;
        }

        var applyDm = matchedDm.Value;
        int res = ChangeDisplaySettingsEx(dev, ref applyDm, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
        if (res != 0)
        {
            applyDm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY;
            res = ChangeDisplaySettingsEx(dev, ref applyDm, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero);
        }

        if (res == 0)
        {
            // Enforce CCD scaling right after mode switch in case driver defaulted to centered
            TryEnforceCcdScalingOnly(dev, targetWidth, targetHeight, scaling);

            string ratio = ComputeAspectRatioString(targetWidth, targetHeight);
            message = $"Đã chuyển sang {targetWidth} × {targetHeight} ({ratio} · {bestHz}Hz)!";
            return true;
        }

        message = $"Driver GPU không hỗ trợ mức {targetWidth}×{targetHeight} (Mã {res}).";
        return false;
    }

    private static bool TryApplyViaCcdDisplayConfig(
        string? deviceName,
        int targetWidth,
        int targetHeight,
        DisplayScalingMode scaling)
    {
        try
        {
            // Find desktop origin (x, y) of target monitor to match its DISPLAYCONFIG_SOURCE_MODE
            int targetPosX = 0;
            int targetPosY = 0;
            var curDm = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };
            if (EnumDisplaySettings(deviceName, ENUM_CURRENT_SETTINGS, ref curDm))
            {
                targetPosX = curDm.dmPositionX;
                targetPosY = curDm.dmPositionY;
            }

            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out uint numPaths, out uint numModes) != 0 || numPaths == 0)
                return false;

            var paths = new DISPLAYCONFIG_PATH_INFO[numPaths];
            var modes = new DISPLAYCONFIG_MODE_INFO[numModes];
            if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref numPaths, paths, ref numModes, modes, IntPtr.Zero) != 0)
                return false;

            int matchedPathIdx = -1;
            for (int i = 0; i < numPaths; i++)
            {
                uint sIdx = paths[i].sourceInfo.modeInfoIdx;
                if (sIdx < numModes && modes[sIdx].infoType == DISPLAYCONFIG_MODE_INFO_TYPE_SOURCE)
                {
                    int sx = BitConverter.ToInt32(modes[sIdx].modeInfo, 12);
                    int sy = BitConverter.ToInt32(modes[sIdx].modeInfo, 16);
                    if (sx == targetPosX && sy == targetPosY)
                    {
                        matchedPathIdx = i;
                        break;
                    }
                }
            }

            if (matchedPathIdx < 0) matchedPathIdx = 0;

            uint srcModeIdx = paths[matchedPathIdx].sourceInfo.modeInfoIdx;
            uint tgtModeIdx = paths[matchedPathIdx].targetInfo.modeInfoIdx;
            if (srcModeIdx >= numModes) return false;

            // Read active panel signal resolution from DISPLAYCONFIG_TARGET_MODE (activeSize.cx at offset 24, activeSize.cy at offset 28)
            int activeSignalW = targetWidth;
            int activeSignalH = targetHeight;
            if (tgtModeIdx < numModes && modes[tgtModeIdx].infoType == DISPLAYCONFIG_MODE_INFO_TYPE_TARGET)
            {
                int aw = BitConverter.ToInt32(modes[tgtModeIdx].modeInfo, 24);
                int ah = BitConverter.ToInt32(modes[tgtModeIdx].modeInfo, 28);
                if (aw >= 800 && aw <= 16384 && ah >= 600 && ah <= 16384)
                {
                    activeSignalW = aw;
                    activeSignalH = ah;
                }
            }

            // Update DISPLAYCONFIG_SOURCE_MODE width & height
            Array.Copy(BitConverter.GetBytes(targetWidth), 0, modes[srcModeIdx].modeInfo, 0, 4);
            Array.Copy(BitConverter.GetBytes(targetHeight), 0, modes[srcModeIdx].modeInfo, 4, 4);

            bool isNativeMatch = (targetWidth == activeSignalW && targetHeight == activeSignalH);
            uint ccdScaling = isNativeMatch
                ? DISPLAYCONFIG_SCALING_IDENTITY
                : scaling switch
                {
                    DisplayScalingMode.FullStretch => DISPLAYCONFIG_SCALING_STRETCHED,
                    DisplayScalingMode.CenterNoScale => DISPLAYCONFIG_SCALING_CENTERED,
                    _ => DISPLAYCONFIG_SCALING_ASPECTRATIOCENTEREDMAX
                };

            paths[matchedPathIdx].targetInfo.scaling = ccdScaling;

            // Apply and persist scaling mode to Windows CCD database so it fills 100% full screen immediately!
            int status = SetDisplayConfig(
                numPaths,
                paths,
                numModes,
                modes,
                SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_ALLOW_CHANGES | SDC_SAVE_TO_DATABASE);

            if (status != 0)
            {
                status = SetDisplayConfig(
                    numPaths,
                    paths,
                    numModes,
                    modes,
                    SDC_APPLY | SDC_USE_SUPPLIED_DISPLAY_CONFIG | SDC_ALLOW_CHANGES);
            }

            return status == 0;
        }
        catch
        {
            return false;
        }
    }

    private static void TryEnforceCcdScalingOnly(
        string? deviceName,
        int targetWidth,
        int targetHeight,
        DisplayScalingMode scaling)
    {
        TryApplyViaCcdDisplayConfig(deviceName, targetWidth, targetHeight, scaling);
    }

    private static int FindBestRefreshRate(string? dev, int w, int h, int preferredHz)
    {
        var dm = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };
        var supported = new List<int>();
        int i = 0;
        while (EnumDisplaySettings(dev, i++, ref dm))
        {
            if (dm.dmPelsWidth == w && dm.dmPelsHeight == h && dm.dmBitsPerPel >= 32)
            {
                supported.Add((int)dm.dmDisplayFrequency);
            }
        }

        if (supported.Count == 0) return preferredHz > 0 ? preferredHz : 60;
        if (preferredHz > 0 && supported.Contains(preferredHz)) return preferredHz;
        return supported.Max();
    }

    public static string ComputeAspectRatioString(int w, int h)
    {
        if (w <= 0 || h <= 0) return "16:9";
        double r = (double)w / h;
        if (Math.Abs(r - (16.0 / 9.0)) < 0.02) return "16:9";
        if (Math.Abs(r - (16.0 / 10.0)) < 0.02) return "16:10";
        if (Math.Abs(r - (4.0 / 3.0)) < 0.02) return "4:3";
        if (Math.Abs(r - (5.0 / 4.0)) < 0.02) return "5:4";
        if (Math.Abs(r - (21.0 / 9.0)) < 0.04) return "21:9";

        int g = Gcd(w, h);
        return $"{w / g}:{h / g}";
    }

    private static string GetTacticalResolutionTag(int w, int h, int nativeW, int nativeH)
    {
        if (w == nativeW && h == nativeH) return "Độ phân giải Gốc";
        return (w, h) switch
        {
            (1280, 720) => "Valorant HD / Tăng FPS",
            (1600, 900) => "HD+ Cân bằng nét & FPS",
            (1366, 768) => "Widescreen nhẹ",
            (1440, 1080) => "Pro Stretched sắc nét",
            (1400, 1050) => "Stretched 4:3 nét cao",
            (1280, 960) => "Pro FPS Stretched",
            (1152, 864) => "Classic FPS Stretched",
            (1024, 768) => "Esports 4:3 cổ điển",
            (1280, 1024) => "Siêu giãn ngang 5:4",
            (1680, 1050) => "Esports 16:10",
            (1440, 900) => "Esports 16:10 nhẹ",
            _ => string.Empty
        };
    }

    private static int Gcd(int a, int b)
    {
        while (b != 0)
        {
            int t = b;
            b = a % b;
            a = t;
        }
        return Math.Max(1, a);
    }
}
