namespace GigabyteG25F2Hub.Models;

public class CrosshairProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Custom Crosshair";
    public string Category { get; set; } = "Valorant";
    public string ValorantCode { get; set; } = "0;P;c;5;h;0;0l;4;0o;2;0a;1;0f;0;1b;0";

    // Color (Valorant c: 0..8, u: RRGGBBAA)
    public int ColorIndex { get; set; } = 5;
    public string ColorHex { get; set; } = "#00FFFF";

    // Outlines (h, t, o)
    public bool OutlinesEnabled { get; set; } = false;
    public double OutlineThickness { get; set; } = 1;
    public double OutlineOpacity { get; set; } = 0.5;

    // Center Dot (d, z, a)
    public bool CenterDotEnabled { get; set; } = false;
    public double CenterDotThickness { get; set; } = 2;
    public double CenterDotOpacity { get; set; } = 1.0;

    // Inner Lines (0b, 0t, 0l, 0v, 0g, 0o, 0a)
    public bool InnerLinesEnabled { get; set; } = true;
    public double InnerThickness { get; set; } = 2;
    public double InnerLengthH { get; set; } = 4;
    public double InnerLengthV { get; set; } = 4;
    public bool InnerUnlinkedLength { get; set; } = false;
    public double InnerOffset { get; set; } = 2;
    public double InnerOpacity { get; set; } = 1.0;

    // Outer Lines (1b, 1t, 1l, 1v, 1g, 1o, 1a)
    public bool OuterLinesEnabled { get; set; } = false;
    public double OuterThickness { get; set; } = 2;
    public double OuterLengthH { get; set; } = 2;
    public double OuterLengthV { get; set; } = 2;
    public bool OuterUnlinkedLength { get; set; } = false;
    public double OuterOffset { get; set; } = 10;
    public double OuterOpacity { get; set; } = 0.35;

    // Extended Tactical Features (v2.0)
    public bool TShape { get; set; } = false;
    public bool DiagonalXEnabled { get; set; } = false;
    public double DiagonalXLength { get; set; } = 5;
    public double DiagonalXGap { get; set; } = 3;
    public bool CircleEnabled { get; set; } = false;
    public double CircleRadius { get; set; } = 8;
    public double CircleThickness { get; set; } = 1.5;
    public bool HideOnRightClickAds { get; set; } = false;
    public bool RainbowChromaEnabled { get; set; } = false;
    public double Scale { get; set; } = 1.0;
    public int ScreenOffsetX { get; set; } = 0;
    public int ScreenOffsetY { get; set; } = 0;
    public string? CustomImagePath { get; set; } = null;

    public CrosshairProfile Clone()
    {
        return (CrosshairProfile)MemberwiseClone();
    }
}

public class TacticalHudSettings
{
    // HUD Position: 0 = Top-Left, 1 = Top-Right, 2 = Bottom-Left, 3 = Bottom-Right
    public int HudCorner { get; set; } = 0;
    public double HudOpacity { get; set; } = 0.88;

    // Gigabyte Game Assist: Refresh Rate HUD
    public bool ShowRefreshRate { get; set; } = false;

    // Gigabyte Game Assist: Gaming Timer
    public bool ShowTimer { get; set; } = false;
    public bool TimerIsCountdown { get; set; } = true;
    public int TimerCountdownSeconds { get; set; } = 45; // e.g. Valorant Spike 45s!

    // Gigabyte Game Assist: Gaming Counter
    public bool ShowCounter { get; set; } = false;
    public int CounterValue { get; set; } = 0;
    public string CounterLabel { get; set; } = "KILLS";

    // Gigabyte Game Assist: Display Alignment Marks
    public bool ShowAlignmentGrid { get; set; } = false;

    // Gigabyte Eagle Eye: Center Sniper Magnifier
    public bool EagleEyeEnabled { get; set; } = false;
    public double EagleEyeZoom { get; set; } = 2.0; // 1.5x .. 4.0x
    public int EagleEyeSizePx { get; set; } = 220;
    public bool EagleEyeOnlyOnRightClick { get; set; } = false;

    // Gigabyte System Dashboard: Hardware Telemetry Overlay
    public bool ShowDashboard { get; set; } = false;
    public bool DashShowCpu { get; set; } = true;
    public bool DashShowRam { get; set; } = true;
    public bool DashShowGpuHz { get; set; } = true;
    public bool DashShowClock { get; set; } = true;

    // System Behavior
    public bool MinimizeToTrayOnClose { get; set; } = false;
    public bool AntiCheatSafeLockEagleEye { get; set; } = true;

    // Game Resolution & Aspect Ratio Switcher (Default: 1280x720 for Valorant!)
    public int GameResWidth { get; set; } = 1280;
    public int GameResHeight { get; set; } = 720;
    public int NativeResWidth { get; set; } = 1920;
    public int NativeResHeight { get; set; } = 1080;
    public int ScalingModeIndex { get; set; } = 0; // 0 = FullStretch (No black bars), 1 = Default Aspect, 2 = Centered
    public bool AutoSwitchResForValorant { get; set; } = false;
    public bool RestoreNativeResOnExit { get; set; } = true;
}
