using System.Runtime.InteropServices;

namespace GigabyteG25F2Hub.Services;

public enum DisplayScalingMode
{
    FullStretch = 0,   // DMDFO_STRETCH (2) - Stretches 1280x720 or 4:3 across entire G25F2 panel with no black bars
    DriverDefault = 1, // DMDFO_DEFAULT (0)
    CenterNoScale = 2  // DMDFO_CENTER  (1)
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
/// Switches live monitor resolution & aspect ratio scaling (16:9 1280x720, 4:3 Stretched 1280x960 / 1024x768,
/// 5:4 1280x1024, Native 1920x1080) via Win32 ChangeDisplaySettingsEx while keeping maximum or active refresh rate.
/// </summary>
public static class DisplayResolutionService
{
    private const int ENUM_CURRENT_SETTINGS = -1;
    private const int ENUM_REGISTRY_SETTINGS = -2;

    private const uint DM_PELSWIDTH = 0x00080000;
    private const uint DM_PELSHEIGHT = 0x00100000;
    private const uint DM_DISPLAYFREQUENCY = 0x00400000;
    private const uint DM_DISPLAYFIXEDOUTPUT = 0x20000000;

    private const uint DMDFO_DEFAULT = 0;
    private const uint DMDFO_CENTER = 1;
    private const uint DMDFO_STRETCH = 2;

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

        var list = map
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

        return list;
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
        var dm = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };

        if (!EnumDisplaySettings(dev, ENUM_CURRENT_SETTINGS, ref dm))
        {
            message = "Không thể đọc cấu hình màn hình hiện tại.";
            return false;
        }

        // Determine highest supported Hz at target resolution (or match preferredHz if supported)
        int bestHz = FindBestRefreshRate(dev, targetWidth, targetHeight, preferredHz > 0 ? preferredHz : (int)dm.dmDisplayFrequency);

        dm.dmPelsWidth = (uint)targetWidth;
        dm.dmPelsHeight = (uint)targetHeight;
        dm.dmDisplayFrequency = (uint)bestHz;
        dm.dmDisplayFixedOutput = scaling switch
        {
            DisplayScalingMode.FullStretch => DMDFO_STRETCH,
            DisplayScalingMode.CenterNoScale => DMDFO_CENTER,
            _ => DMDFO_DEFAULT
        };
        dm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY | DM_DISPLAYFIXEDOUTPUT;

        int res = ChangeDisplaySettingsEx(dev, ref dm, IntPtr.Zero, 0, IntPtr.Zero);

        // Native resolutions (like 1920x1080) sometimes reject DM_DISPLAYFIXEDOUTPUT; retry cleanly without it
        if (res != 0)
        {
            dm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY;
            res = ChangeDisplaySettingsEx(dev, ref dm, IntPtr.Zero, 0, IntPtr.Zero);
        }

        if (res == 0)
        {
            string ratio = ComputeAspectRatioString(targetWidth, targetHeight);
            string scaleName = scaling switch
            {
                DisplayScalingMode.FullStretch => "Kéo giãn toàn màn",
                DisplayScalingMode.CenterNoScale => "Căn giữa",
                _ => "Chuẩn tỉ lệ"
            };
            message = $"Đã chuyển màn hình sang {targetWidth} × {targetHeight} ({ratio} · {bestHz}Hz · {scaleName})!";
            return true;
        }

        message = $"Driver GPU không hỗ trợ mức {targetWidth}×{targetHeight} trên màn này (Mã {res}).";
        return false;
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
        if (supported.Contains(preferredHz)) return preferredHz;
        return supported.Max();
    }

    public static string ComputeAspectRatioString(int w, int h)
    {
        if (w <= 0 || h <= 0) return "16:9";
        // Common exact & near-exact marketing aspect ratios (e.g. 1366x768 is 16:9)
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
