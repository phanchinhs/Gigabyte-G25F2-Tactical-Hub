using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace GigabyteG25F2Hub.Services;

public class DetectedMonitorInfo
{
    public int Index { get; set; }
    public string DeviceName { get; set; } = string.Empty;
    public string FriendlyName { get; set; } = "Display";
    public string ManufacturerCode { get; set; } = "PNP";
    public string ManufacturerBrand { get; set; } = "Standard Display";
    public string ResolutionText { get; set; } = "1920x1080";
    public int WidthPx { get; set; } = 1920;
    public int HeightPx { get; set; } = 1080;
    public int CurrentHz { get; set; } = 60;
    public int MaxHz { get; set; } = 60;
    public List<int> AvailableHz { get; set; } = new() { 60 };
    public bool IsPrimary { get; set; }
    public bool SupportsDdc { get; set; }
    public bool SupportsGpuLut { get; set; } = true;
    public bool HasPhysicalHandle { get; set; }
    public IntPtr PhysicalHandle { get; set; }

    public int Brightness { get; set; } = 50;
    public int Contrast { get; set; } = 50;
    public int BlackEqualizer { get; set; } = 10; // 0..20 (10 = neutral 1.0 gamma)
    public int LowBlueLight { get; set; } = 0;    // 0..10 (0 = off, 10 = warm eye-saver)
    public int Volume { get; set; } = 50;
    public int RedGain { get; set; } = 100;
    public int GreenGain { get; set; } = 100;
    public int BlueGain { get; set; } = 100;
    public bool SupportsRgbGain { get; set; }
    public bool SupportsVolume { get; set; }

    public string DisplayTitle =>
        $"#{Index + 1} {FriendlyName} ({ResolutionText} @ {CurrentHz}Hz){(IsPrimary ? " [Chính]" : "")}";

    public string CompatibilitySummary =>
        SupportsDdc
            ? "Tương thích Toàn diện (DDC/CI Phần cứng + GPU LUT + Overlay)"
            : "Tương thích Tốt (GPU Color LUT 0ms + Overlay 1:1)";
}

public sealed class MonitorDdcService : IDisposable
{
    public const byte VCP_BRIGHTNESS = 0x10;
    public const byte VCP_CONTRAST = 0x12;
    public const byte VCP_RED_GAIN = 0x16;
    public const byte VCP_GREEN_GAIN = 0x18;
    public const byte VCP_BLUE_GAIN = 0x1A;
    public const byte VCP_INPUT_SOURCE = 0x60;
    public const byte VCP_AUDIO_VOLUME = 0x62;

    public const uint INPUT_DISPLAYPORT = 15;
    public const uint INPUT_HDMI_1 = 17;
    public const uint INPUT_HDMI_2 = 18;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PHYSICAL_MONITOR
    {
        public IntPtr hPhysicalMonitor;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szPhysicalMonitorDescription;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int left;
        public int top;
        public int right;
        public int bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    private struct RAMP
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
        public ushort[] Red;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
        public ushort[] Green;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 256)]
        public ushort[] Blue;
    }

    // DEVMODE for querying & switching Refresh Rate (Hz) per monitor
    private const int ENUM_CURRENT_SETTINGS = -1;
    private const uint DM_PELSWIDTH = 0x00080000;
    private const uint DM_PELSHEIGHT = 0x00100000;
    private const uint DM_DISPLAYFREQUENCY = 0x00400000;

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

    private delegate bool MonitorEnumProc(IntPtr hMonitor, IntPtr hdcMonitor, ref RECT lprcMonitor, IntPtr dwData);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(
        IntPtr hdc, IntPtr lprcClip, MonitorEnumProc lpfnEnum, IntPtr dwData);

    [DllImport("user32.dll")]
    private static extern IntPtr GetDC(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateDC(string? lpszDriver, string lpszDevice, string? lpszOutput, IntPtr lpInitData);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(IntPtr hdc);

    [DllImport("gdi32.dll")]
    private static extern bool SetDeviceGammaRamp(IntPtr hDC, ref RAMP lpRamp);

    [DllImport("dxva2.dll", SetLastError = true)]
    private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(
        IntPtr hMonitor, out uint pdwNumberOfPhysicalMonitors);

    [DllImport("dxva2.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool GetPhysicalMonitorsFromHMONITOR(
        IntPtr hMonitor, uint dwPhysicalMonitorArraySize, [Out] PHYSICAL_MONITOR[] pPhysicalMonitorArray);

    [DllImport("dxva2.dll", SetLastError = true)]
    private static extern bool DestroyPhysicalMonitor(IntPtr hMonitor);

    [DllImport("dxva2.dll", SetLastError = true)]
    private static extern bool GetVCPFeatureAndVCPFeatureReply(
        IntPtr hMonitor, byte bVCPCode, IntPtr pvct, out uint pdwCurrentValue, out uint pdwMaximumValue);

    [DllImport("dxva2.dll", SetLastError = true)]
    private static extern bool SetVCPFeature(IntPtr hMonitor, byte bVCPCode, uint dwNewValue);

    private const uint QDC_ONLY_ACTIVE_PATHS = 0x00000002;
    private const int DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID { public uint LowPart; public int HighPart; }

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

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_DEVICE_INFO_HEADER
    {
        public int type;
        public uint size;
        public LUID adapterId;
        public uint id;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAYCONFIG_TARGET_DEVICE_NAME
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
        public uint flags;
        public uint outputTechnology;
        public ushort edidManufactureId;
        public ushort edidProductCodeId;
        public uint connectorInstance;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string monitorFriendlyDeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string monitorDevicePath;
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

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_TARGET_DEVICE_NAME requestPacket);

    private readonly List<DetectedMonitorInfo> _monitors = new();
    private readonly ConcurrentDictionary<(int MonIdx, byte Code), uint> _pendingWrites = new();
    private readonly SemaphoreSlim _workerSignal = new(0);
    private readonly CancellationTokenSource _cts = new();

    public IReadOnlyList<DetectedMonitorInfo> Monitors => _monitors;

    public MonitorDdcService()
    {
        _ = Task.Run(ProcessPendingWritesLoopAsync);
    }

    public List<DetectedMonitorInfo> RefreshMonitors()
    {
        ReleaseHandles();
        _monitors.Clear();

        var edidEntries = QueryEdidTargets();
        var screens = System.Windows.Forms.Screen.AllScreens;
        var rawHMonitors = new List<(IntPtr HMon, RECT Rect)>();

        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr hMon, IntPtr _, ref RECT rc, IntPtr _) =>
        {
            rawHMonitors.Add((hMon, rc));
            return true;
        }, IntPtr.Zero);

        for (int i = 0; i < screens.Length; i++)
        {
            var scr = screens[i];
            string friendly = i < edidEntries.Count && !string.IsNullOrWhiteSpace(edidEntries[i].Name)
                ? edidEntries[i].Name
                : $"Display {i + 1}";
            string mfgCode = i < edidEntries.Count ? edidEntries[i].MfgCode : "PNP";

            var (curHz, availHz) = QueryRefreshRates(scr.DeviceName, scr.Bounds.Width, scr.Bounds.Height);

            var info = new DetectedMonitorInfo
            {
                Index = i,
                DeviceName = scr.DeviceName,
                FriendlyName = friendly,
                ManufacturerCode = mfgCode,
                ManufacturerBrand = MapBrandFromEdidCode(mfgCode, friendly),
                WidthPx = scr.Bounds.Width,
                HeightPx = scr.Bounds.Height,
                ResolutionText = $"{scr.Bounds.Width}x{scr.Bounds.Height}",
                CurrentHz = curHz,
                MaxHz = availHz.Count > 0 ? availHz.Max() : curHz,
                AvailableHz = availHz,
                IsPrimary = scr.Primary,
                Brightness = 50,
                Contrast = 50,
                BlackEqualizer = 10,
                LowBlueLight = 0
            };

            var matched = rawHMonitors.FirstOrDefault(m =>
                m.Rect.left == scr.Bounds.Left && m.Rect.top == scr.Bounds.Top);

            if (matched.HMon != IntPtr.Zero &&
                GetNumberOfPhysicalMonitorsFromHMONITOR(matched.HMon, out uint count) &&
                count > 0)
            {
                var arr = new PHYSICAL_MONITOR[count];
                if (GetPhysicalMonitorsFromHMONITOR(matched.HMon, count, arr))
                {
                    info.HasPhysicalHandle = true;
                    info.PhysicalHandle = arr[0].hPhysicalMonitor;

                    for (int k = 1; k < arr.Length; k++)
                    {
                        DestroyPhysicalMonitor(arr[k].hPhysicalMonitor);
                    }

                    if (GetVCPFeatureAndVCPFeatureReply(info.PhysicalHandle, VCP_BRIGHTNESS, IntPtr.Zero, out uint curB, out uint maxB) && maxB > 0)
                    {
                        info.SupportsDdc = true;
                        info.Brightness = (int)Math.Clamp(curB, 0, 100);
                    }

                    if (info.SupportsDdc &&
                        GetVCPFeatureAndVCPFeatureReply(info.PhysicalHandle, VCP_CONTRAST, IntPtr.Zero, out uint curC, out _))
                    {
                        info.Contrast = (int)Math.Clamp(curC, 0, 100);
                    }

                    if (info.SupportsDdc &&
                        GetVCPFeatureAndVCPFeatureReply(info.PhysicalHandle, VCP_AUDIO_VOLUME, IntPtr.Zero, out uint curV, out uint maxV) && maxV > 0)
                    {
                        info.SupportsVolume = true;
                        info.Volume = (int)Math.Clamp(curV, 0, 100);
                    }

                    if (info.SupportsDdc &&
                        GetVCPFeatureAndVCPFeatureReply(info.PhysicalHandle, VCP_RED_GAIN, IntPtr.Zero, out uint rG, out uint rMax) && rMax > 0)
                    {
                        info.SupportsRgbGain = true;
                        info.RedGain = (int)Math.Clamp(rG, 0, 100);
                        if (GetVCPFeatureAndVCPFeatureReply(info.PhysicalHandle, VCP_GREEN_GAIN, IntPtr.Zero, out uint gG, out _))
                            info.GreenGain = (int)Math.Clamp(gG, 0, 100);
                        if (GetVCPFeatureAndVCPFeatureReply(info.PhysicalHandle, VCP_BLUE_GAIN, IntPtr.Zero, out uint bG, out _))
                            info.BlueGain = (int)Math.Clamp(bG, 0, 100);
                    }
                }
            }

            _monitors.Add(info);
        }

        return _monitors;
    }

    public bool TrySetMonitorRefreshRate(int monitorIndex, int targetHz, out string message)
    {
        message = string.Empty;
        if (monitorIndex < 0 || monitorIndex >= _monitors.Count)
        {
            message = "Không tìm thấy màn hình.";
            return false;
        }

        var mon = _monitors[monitorIndex];
        var dm = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };
        if (!EnumDisplaySettings(mon.DeviceName, ENUM_CURRENT_SETTINGS, ref dm))
        {
            message = "Không đọc được chế độ hiển thị hiện tại.";
            return false;
        }

        dm.dmDisplayFrequency = (uint)targetHz;
        dm.dmFields = DM_DISPLAYFREQUENCY | DM_PELSWIDTH | DM_PELSHEIGHT;

        int res = ChangeDisplaySettingsEx(mon.DeviceName, ref dm, IntPtr.Zero, 0, IntPtr.Zero);
        if (res == 0)
        {
            mon.CurrentHz = targetHz;
            message = $"Đã chuyển tần số quét của {mon.FriendlyName} sang {targetHz} Hz thành công!";
            return true;
        }

        message = $"Driver màn hình từ chối mức {targetHz} Hz (mã {res}).";
        return false;
    }

    private static (int CurrentHz, List<int> AvailableHz) QueryRefreshRates(string deviceName, int width, int height)
    {
        int current = 60;
        var set = new SortedSet<int>();
        try
        {
            var dm = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };
            if (EnumDisplaySettings(deviceName, ENUM_CURRENT_SETTINGS, ref dm) && dm.dmDisplayFrequency > 1)
            {
                current = (int)dm.dmDisplayFrequency;
                set.Add(current);
            }

            int modeIdx = 0;
            while (EnumDisplaySettings(deviceName, modeIdx++, ref dm))
            {
                if (dm.dmPelsWidth == width && dm.dmPelsHeight == height && dm.dmDisplayFrequency >= 50)
                {
                    set.Add((int)dm.dmDisplayFrequency);
                }
            }
        }
        catch
        {
        }

        if (set.Count == 0) set.Add(current);
        return (current, set.ToList());
    }

    public void ApplyDisplayAdjustments(
        int monitorIndex, int brightness, int contrast, int blackEq, int lowBlueLight, int rGain, int gGain, int bGain)
    {
        if (monitorIndex < 0 || monitorIndex >= _monitors.Count) return;
        var mon = _monitors[monitorIndex];

        mon.Brightness = Math.Clamp(brightness, 0, 100);
        mon.Contrast = Math.Clamp(contrast, 0, 100);
        mon.BlackEqualizer = Math.Clamp(blackEq, 0, 20);
        mon.LowBlueLight = Math.Clamp(lowBlueLight, 0, 10);
        mon.RedGain = Math.Clamp(rGain, 0, 100);
        mon.GreenGain = Math.Clamp(gGain, 0, 100);
        mon.BlueGain = Math.Clamp(bGain, 0, 100);

        // Apply Low Blue Light reduction multiplier
        int effectiveGreen = (int)Math.Round(mon.GreenGain * (1.0 - mon.LowBlueLight * 0.012));
        int effectiveBlue = (int)Math.Round(mon.BlueGain * (1.0 - mon.LowBlueLight * 0.032));

        if (mon.SupportsDdc)
        {
            QueueVcpWrite(monitorIndex, VCP_BRIGHTNESS, mon.Brightness);
            QueueVcpWrite(monitorIndex, VCP_CONTRAST, mon.Contrast);
            if (mon.SupportsRgbGain)
            {
                QueueVcpWrite(monitorIndex, VCP_RED_GAIN, mon.RedGain);
                QueueVcpWrite(monitorIndex, VCP_GREEN_GAIN, effectiveGreen);
                QueueVcpWrite(monitorIndex, VCP_BLUE_GAIN, effectiveBlue);
            }
            ApplyGpuGammaLut(mon.DeviceName, 50, 50, mon.BlackEqualizer, 100,
                mon.SupportsRgbGain ? 100 : effectiveGreen,
                mon.SupportsRgbGain ? 100 : effectiveBlue);
        }
        else
        {
            ApplyGpuGammaLut(mon.DeviceName, mon.Brightness, mon.Contrast, mon.BlackEqualizer,
                mon.RedGain, effectiveGreen, effectiveBlue);
        }
    }

    public void ResetGpuGammaLut(int monitorIndex)
    {
        if (monitorIndex < 0 || monitorIndex >= _monitors.Count) return;
        var mon = _monitors[monitorIndex];
        mon.Brightness = 50;
        mon.Contrast = 50;
        mon.BlackEqualizer = 10;
        mon.LowBlueLight = 0;
        mon.RedGain = 100;
        mon.GreenGain = 100;
        mon.BlueGain = 100;
        ApplyGpuGammaLut(mon.DeviceName, 50, 50, 10, 100, 100, 100);
    }

    /// <summary>
    /// Re-applies active non-neutral GPU Color / Black Equalizer LUTs after a DirectX game window takes focus
    /// (since DirectX games often reset the display gamma ramp on focus transition).
    /// </summary>
    public void ReapplyActiveGpuLuts()
    {
        foreach (var mon in _monitors)
        {
            bool hasCustomLut = mon.BlackEqualizer != 10 || mon.LowBlueLight != 0 ||
                                (!mon.SupportsDdc && (mon.Brightness != 50 || mon.Contrast != 50 ||
                                                      mon.RedGain != 100 || mon.GreenGain != 100 || mon.BlueGain != 100));
            if (!hasCustomLut) continue;

            int effectiveGreen = (int)Math.Round(mon.GreenGain * (1.0 - mon.LowBlueLight * 0.012));
            int effectiveBlue = (int)Math.Round(mon.BlueGain * (1.0 - mon.LowBlueLight * 0.032));

            if (mon.SupportsDdc)
            {
                ApplyGpuGammaLut(mon.DeviceName, 50, 50, mon.BlackEqualizer, 100,
                    mon.SupportsRgbGain ? 100 : effectiveGreen,
                    mon.SupportsRgbGain ? 100 : effectiveBlue);
            }
            else
            {
                ApplyGpuGammaLut(mon.DeviceName, mon.Brightness, mon.Contrast, mon.BlackEqualizer,
                    mon.RedGain, effectiveGreen, effectiveBlue);
            }
        }
    }

    private static void ApplyGpuGammaLut(string deviceName, int brightness, int contrast, int blackEq, int rGain, int gGain, int bGain)
    {
        var ramp = new RAMP
        {
            Red = new ushort[256],
            Green = new ushort[256],
            Blue = new ushort[256]
        };

        double bOffset = (brightness - 50) / 165.0;
        double cFactor = 0.55 + (contrast / 100.0) * 0.90;
        double gamma = Math.Pow(2.0, (10 - blackEq) / 14.0);

        double rScale = Math.Clamp(rGain / 100.0, 0.2, 1.0);
        double gScale = Math.Clamp(gGain / 100.0, 0.2, 1.0);
        double bScale = Math.Clamp(bGain / 100.0, 0.2, 1.0);

        for (int i = 0; i < 256; i++)
        {
            double norm = i / 255.0;
            double curved = Math.Pow(norm, gamma);
            double val = ((curved - 0.5) * cFactor) + 0.5 + bOffset;
            val = Math.Clamp(val, 0.0, 1.0);

            ramp.Red[i] = (ushort)Math.Clamp(Math.Round(val * rScale * 65535.0), 0, 65535);
            ramp.Green[i] = (ushort)Math.Clamp(Math.Round(val * gScale * 65535.0), 0, 65535);
            ramp.Blue[i] = (ushort)Math.Clamp(Math.Round(val * bScale * 65535.0), 0, 65535);
        }

        IntPtr hdc = IntPtr.Zero;
        bool createdDc = false;
        try
        {
            if (!string.IsNullOrWhiteSpace(deviceName))
            {
                hdc = CreateDC("DISPLAY", deviceName, null, IntPtr.Zero);
                createdDc = hdc != IntPtr.Zero;
            }
            if (hdc == IntPtr.Zero)
            {
                hdc = GetDC(IntPtr.Zero);
            }

            if (hdc != IntPtr.Zero)
            {
                SetDeviceGammaRamp(hdc, ref ramp);
            }
        }
        finally
        {
            if (hdc != IntPtr.Zero)
            {
                if (createdDc) DeleteDC(hdc);
                else ReleaseDC(IntPtr.Zero, hdc);
            }
        }
    }

    public void QueueVcpWrite(int monitorIndex, byte vcpCode, int value)
    {
        if (monitorIndex < 0 || monitorIndex >= _monitors.Count) return;
        var mon = _monitors[monitorIndex];
        if (!mon.HasPhysicalHandle) return;

        uint clamped = (uint)Math.Clamp(value, 0, 100);
        _pendingWrites[(monitorIndex, vcpCode)] = clamped;
        _workerSignal.Release();
    }

    private async Task ProcessPendingWritesLoopAsync()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                await _workerSignal.WaitAsync(_cts.Token);
                await Task.Delay(35, _cts.Token);

                foreach (var kv in _pendingWrites.ToArray())
                {
                    if (_pendingWrites.TryRemove(kv.Key, out uint targetVal))
                    {
                        if (kv.Key.MonIdx >= 0 && kv.Key.MonIdx < _monitors.Count)
                        {
                            var mon = _monitors[kv.Key.MonIdx];
                            if (mon.HasPhysicalHandle)
                            {
                                try
                                {
                                    SetVCPFeature(mon.PhysicalHandle, kv.Key.Code, targetVal);
                                    await Task.Delay(40, _cts.Token);
                                }
                                catch
                                {
                                }
                            }
                        }
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static List<(string Name, string MfgCode)> QueryEdidTargets()
    {
        var list = new List<(string, string)>();
        try
        {
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out uint pathCount, out uint modeCount) == 0)
            {
                var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
                var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
                if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero) == 0)
                {
                    for (int i = 0; i < pathCount; i++)
                    {
                        var targetName = new DISPLAYCONFIG_TARGET_DEVICE_NAME
                        {
                            header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                            {
                                type = DISPLAYCONFIG_DEVICE_INFO_GET_TARGET_NAME,
                                size = (uint)Marshal.SizeOf<DISPLAYCONFIG_TARGET_DEVICE_NAME>(),
                                adapterId = paths[i].targetInfo.adapterId,
                                id = paths[i].targetInfo.id
                            }
                        };
                        if (DisplayConfigGetDeviceInfo(ref targetName) == 0)
                        {
                            string mfg = DecodeEdidManufacturer(targetName.edidManufactureId);
                            string name = (targetName.monitorFriendlyDeviceName ?? string.Empty).Trim();
                            list.Add((name, mfg));
                        }
                    }
                }
            }
        }
        catch
        {
        }
        return list;
    }

    private static string DecodeEdidManufacturer(ushort rawBigEndian)
    {
        if (rawBigEndian == 0) return "PNP";
        ushort val = (ushort)(((rawBigEndian & 0xFF) << 8) | ((rawBigEndian >> 8) & 0xFF));
        int c1 = ((val >> 10) & 0x1F);
        int c2 = ((val >> 5) & 0x1F);
        int c3 = (val & 0x1F);
        if (c1 is < 1 or > 26 || c2 is < 1 or > 26 || c3 is < 1 or > 26) return "PNP";
        return new string(new[] { (char)('A' + c1 - 1), (char)('A' + c2 - 1), (char)('A' + c3 - 1) });
    }

    private static string MapBrandFromEdidCode(string code, string friendly)
    {
        if (friendly.Contains("G25F", StringComparison.OrdinalIgnoreCase) ||
            friendly.Contains("G24F", StringComparison.OrdinalIgnoreCase) ||
            friendly.Contains("G27", StringComparison.OrdinalIgnoreCase) ||
            friendly.Contains("M27", StringComparison.OrdinalIgnoreCase) ||
            friendly.Contains("AORUS", StringComparison.OrdinalIgnoreCase) ||
            code == "GBT")
            return "GIGABYTE / AORUS";

        return code switch
        {
            "ACI" or "AUS" => "ASUS",
            "GSM" => "LG Electronics",
            "SAM" => "Samsung",
            "AOC" => "AOC",
            "MSI" => "MSI",
            "DEL" => "Dell / Alienware",
            "BNQ" => "BenQ / ZOWIE",
            "ACR" => "Acer",
            "HWP" or "HPN" => "HP",
            "LEN" => "Lenovo",
            "VSC" => "ViewSonic",
            "PHL" => "Philips",
            "BOE" or "AUO" or "CMN" or "LGD" or "SHP" => "Màn hình Laptop tích hợp",
            _ => $"Màn hình chuẩn VESA ({code})"
        };
    }

    private void ReleaseHandles()
    {
        foreach (var m in _monitors)
        {
            if (m.HasPhysicalHandle)
            {
                try { DestroyPhysicalMonitor(m.PhysicalHandle); } catch { }
                m.HasPhysicalHandle = false;
                m.PhysicalHandle = IntPtr.Zero;
            }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        ReleaseHandles();
    }
}
