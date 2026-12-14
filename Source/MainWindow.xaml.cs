using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using GigabyteG25F2Hub.Models;
using GigabyteG25F2Hub.Overlay;
using GigabyteG25F2Hub.Services;
using Microsoft.Win32;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;

namespace GigabyteG25F2Hub;

public partial class MainWindow : Window
{
    private const string StartupRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupValueName = "GigabyteG25F2Hub";

    private readonly CrosshairOverlayWindow _overlayWindow;
    private readonly TacticalHudOverlayWindow _hudWindow;
    private readonly EagleEyeOverlayWindow _eagleEyeWindow;
    private readonly GlobalHotkeyService _hotkeyService = new();
    private readonly MonitorDdcService _ddcService = new();
    private readonly DispatcherTimer _dashboardUiTimer;
    private System.Windows.Forms.NotifyIcon? _trayIcon;

    private AppSettingsData _settings = new();
    private CrosshairProfile _activeProfile = ValorantCodeParser.CreateValorantDefaults();
    private bool _suppressUiEvents;
    private bool _suppressMonitorEvents;
    private bool _suppressHudEvents;
    private bool _explicitExitRequested;
    private readonly bool _headlessMode;

    public MainWindow() : this(false)
    {
    }

    public MainWindow(bool headlessForScreenshots)
    {
        _headlessMode = headlessForScreenshots;
        InitializeComponent();

        _overlayWindow = new CrosshairOverlayWindow();
        _hudWindow = new TacticalHudOverlayWindow();
        _eagleEyeWindow = new EagleEyeOverlayWindow();

        _dashboardUiTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _dashboardUiTimer.Tick += (_, _) => RefreshDashboardTiles();

        Loaded += MainWindow_Loaded;
        SourceInitialized += MainWindow_SourceInitialized;
        Closing += MainWindow_Closing;
        Closed += MainWindow_Closed;
    }

    private void MainWindow_SourceInitialized(object? sender, EventArgs e)
    {
        if (_headlessMode) return;

        _hotkeyService.Attach(this);
        _hotkeyService.ToggleOverlayRequested += ToggleOverlayVisibility;
        _hotkeyService.NextPresetRequested += CycleNextPreset;
        _hotkeyService.ToggleHubRequested += ToggleHubWindow;
        _hotkeyService.TimerToggleRequested += () => _hudWindow.ToggleTimerStartPause();
        _hotkeyService.CounterIncrementRequested += IncrementCounterHotkey;
        _hotkeyService.EagleEyeToggleRequested += ToggleEagleEyeHotkey;
        _hotkeyService.ResolutionToggleRequested += ToggleGameAndNativeResolution;
    }

    private int _gammaKeepAliveCounter = 0;
    private bool _valorantWasRunning = false;
    private bool _switchedByAppSession = false;

    private void OnExternalGameFocusChanged()
    {
        _ddcService.ReapplyActiveGpuLuts();
    }

    private void OnSystemDisplaySettingsChanged(object? sender, EventArgs e)
    {
        // Wait briefly for Windows Screen.AllScreens bounds to settle after resolution change, then recenter overlays!
        Dispatcher.BeginInvoke(DispatcherPriority.Background, async () =>
        {
            await Task.Delay(180);
            FitMainWindowInsideWorkArea();
            LoadMonitorList();
            if (!_headlessMode)
            {
                _overlayWindow.UpdateCrosshair(_activeProfile, _settings.SelectedMonitorIndex);
            }
            PushHudUpdates();
        });
    }

    private void FitMainWindowInsideWorkArea()
    {
        if (_headlessMode || WindowState == WindowState.Maximized) return;
        var wa = SystemParameters.WorkArea;
        if (Width > wa.Width - 16) Width = Math.Max(MinWidth, wa.Width - 16);
        if (Height > wa.Height - 16) Height = Math.Max(MinHeight, wa.Height - 16);
        if (Left + Width > wa.Right) Left = Math.Max(wa.Left, wa.Right - Width);
        if (Top + Height > wa.Bottom) Top = Math.Max(wa.Top, wa.Bottom - Height);
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (!_headlessMode)
        {
            InitSystemTray();
            OverlayWin32Helper.StartForegroundListener();
            OverlayWin32Helper.ExternalForegroundWindowChanged += OnExternalGameFocusChanged;
            SystemEvents.DisplaySettingsChanged += OnSystemDisplaySettingsChanged;
        }

        _settings = _headlessMode
            ? new AppSettingsData
            {
                OverlayEnabled = true,
                Hud = new TacticalHudSettings { ShowRefreshRate = true, ShowTimer = true, ShowDashboard = true },
                Profiles = ValorantCodeParser.GetBuiltInPresets()
            }
            : ProfileStorageService.Load();

        if (_headlessMode && _settings.Profiles.Count > 0)
        {
            _settings.ActiveProfileId = _settings.Profiles[0].Id;
        }
        LoadMonitorList();
        BindProfilesList(_settings.ActiveProfileId);
        LoadHudSettingsIntoUi();
        RefreshAdminAndValorantStatus();
        RefreshDashboardTiles();
        _dashboardUiTimer.Start();

        if (!_headlessMode)
        {
            if (_settings.OverlayEnabled)
            {
                _overlayWindow.Show();
                _overlayWindow.UpdateCrosshair(_activeProfile, _settings.SelectedMonitorIndex);
            }
            PushHudUpdates();
        }
        UpdateOverlayButtonText();
    }

    private void InitSystemTray()
    {
        _trayIcon = new System.Windows.Forms.NotifyIcon
        {
            Text = "Gigabyte G25F 2 Tactical Hub v2.0",
            Icon = SystemIcons.Shield,
            Visible = true
        };

        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Mở Giao Diện Điều Khiển (F10)", null, (_, _) => Dispatcher.Invoke(ShowHubWindow));
        menu.Items.Add("Bật / Tắt Tâm Ngắm (F8)", null, (_, _) => Dispatcher.Invoke(ToggleOverlayVisibility));
        menu.Items.Add("Đổi Mẫu Tâm Kế Tiếp (F9)", null, (_, _) => Dispatcher.Invoke(CycleNextPreset));
        menu.Items.Add("Đổi Tỉ Lệ Màn Game 1280×720 ↔ Gốc (Alt+R)", null, (_, _) => Dispatcher.Invoke(ToggleGameAndNativeResolution));
        menu.Items.Add("Bật / Tắt Kính Ngắm Eagle Eye (Alt+Z)", null, (_, _) => Dispatcher.Invoke(ToggleEagleEyeHotkey));
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("Thoát hoàn toàn", null, (_, _) => Dispatcher.Invoke(() =>
        {
            _explicitExitRequested = true;
            Close();
        }));

        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.DoubleClick += (_, _) => Dispatcher.Invoke(ShowHubWindow);
    }

    public void SelectTabForScreenshot(int index)
    {
        switch (index)
        {
            case 0: NavBtnCrosshair_Click(this, new RoutedEventArgs()); break;
            case 1: NavBtnGameAssist_Click(this, new RoutedEventArgs()); break;
            case 2: NavBtnDashboard_Click(this, new RoutedEventArgs()); break;
            case 3: NavBtnMonitor_Click(this, new RoutedEventArgs()); break;
            case 4: NavBtnMultiMon_Click(this, new RoutedEventArgs()); break;
        }
    }

    // ==================== NAVIGATION ====================

    private void SetActiveNav(System.Windows.Controls.Button activeBtn, UIElement activeView, string headerTitle)
    {
        ViewCrosshair.Visibility = Visibility.Collapsed;
        ViewGameAssist.Visibility = Visibility.Collapsed;
        ViewDashboard.Visibility = Visibility.Collapsed;
        ViewMonitor.Visibility = Visibility.Collapsed;
        ViewMultiMon.Visibility = Visibility.Collapsed;

        NavBtnCrosshair.Style = (Style)FindResource("SidebarNavBtn");
        NavBtnGameAssist.Style = (Style)FindResource("SidebarNavBtn");
        NavBtnDashboard.Style = (Style)FindResource("SidebarNavBtn");
        NavBtnMonitor.Style = (Style)FindResource("SidebarNavBtn");
        NavBtnMultiMon.Style = (Style)FindResource("SidebarNavBtn");

        activeView.Visibility = Visibility.Visible;
        activeBtn.Style = (Style)FindResource("SidebarNavBtnActive");
        TxtPageHeader.Text = headerTitle;
    }

    private void NavBtnCrosshair_Click(object sender, RoutedEventArgs e) =>
        SetActiveNav(NavBtnCrosshair, ViewCrosshair, "Tâm Ngắm Pixel-Perfect 1:1 & Mã Tâm Valorant");

    private void NavBtnGameAssist_Click(object sender, RoutedEventArgs e) =>
        SetActiveNav(NavBtnGameAssist, ViewGameAssist, "Hỗ Trợ Chiến Thuật Game Assist & Kính Ngắm Eagle Eye");

    private void NavBtnDashboard_Click(object sender, RoutedEventArgs e)
    {
        RefreshDashboardTiles();
        SetActiveNav(NavBtnDashboard, ViewDashboard, "Bảng Theo Dõi Phần Cứng — System Dashboard HUD");
    }

    private void NavBtnMonitor_Click(object sender, RoutedEventArgs e) =>
        SetActiveNav(NavBtnMonitor, ViewMonitor, "Điều Khiển Màn Hình OSD, Black Equalizer & Màu Sắc");

    private void NavBtnMultiMon_Click(object sender, RoutedEventArgs e) =>
        SetActiveNav(NavBtnMultiMon, ViewMultiMon, "Đa Màn Hình, Tần Số Quét (Hz) & Tối Ưu Game");

    // ==================== MONITOR DETECTION & COMPATIBILITY ====================

    private void LoadMonitorList()
    {
        _suppressMonitorEvents = true;
        var monitors = _ddcService.RefreshMonitors();
        CmbMonitors.ItemsSource = null;
        CmbMonitors.ItemsSource = monitors;
        ItemsDetectedMonitors.ItemsSource = null;
        ItemsDetectedMonitors.ItemsSource = monitors;

        int targetIdx = _settings.SelectedMonitorIndex;
        int g25Idx = monitors.FindIndex(m =>
            m.FriendlyName.Contains("G25F", StringComparison.OrdinalIgnoreCase) ||
            m.FriendlyName.Contains("GS25F", StringComparison.OrdinalIgnoreCase) ||
            m.ManufacturerBrand.Contains("GIGABYTE", StringComparison.OrdinalIgnoreCase));

        if (g25Idx >= 0 && targetIdx == 0)
        {
            targetIdx = g25Idx;
        }

        targetIdx = Math.Clamp(targetIdx, 0, Math.Max(0, monitors.Count - 1));
        _settings.SelectedMonitorIndex = targetIdx;

        if (monitors.Count > 0)
        {
            CmbMonitors.SelectedIndex = targetIdx;
            PopulateMonitorControls(monitors[targetIdx]);
        }
        _suppressMonitorEvents = false;
    }

    private void PopulateMonitorControls(DetectedMonitorInfo mon)
    {
        _suppressMonitorEvents = true;
        TxtDdcMonitorTitle.Text = $"{mon.FriendlyName} — {mon.ManufacturerBrand}";

        if (mon.SupportsDdc)
        {
            TxtDdcStatus.Text = "Đang kết nối: Phần cứng DDC/CI (HDMI/DP) + Black Equalizer GPU (0ms)";
            TxtDdcStatus.Foreground = (Brush)FindResource("StatusGreen");
        }
        else
        {
            TxtDdcStatus.Text = "Đang kết nối: GPU Hardware Color LUT tức thì (0ms) — Bật DDC/CI trên màn nếu muốn chỉnh đèn nền gốc";
            TxtDdcStatus.Foreground = (Brush)FindResource("AccentCyan");
        }

        SldMonBrightness.Value = mon.Brightness;
        LblMonBrightness.Text = $"{mon.Brightness}%";

        SldMonContrast.Value = mon.Contrast;
        LblMonContrast.Text = $"{mon.Contrast}%";

        SldMonBlackEq.Value = mon.BlackEqualizer;
        LblMonBlackEq.Text = mon.BlackEqualizer.ToString();

        SldMonLowBlue.Value = mon.LowBlueLight;
        LblMonLowBlue.Text = mon.LowBlueLight.ToString();

        SldMonVolume.Value = mon.Volume;
        LblMonVolume.Text = $"{mon.Volume}%";
        SldMonVolume.IsEnabled = mon.SupportsDdc;

        SldMonRed.Value = Math.Clamp(mon.RedGain, 30, 100);
        LblMonRed.Text = mon.RedGain.ToString();

        SldMonGreen.Value = Math.Clamp(mon.GreenGain, 30, 100);
        LblMonGreen.Text = mon.GreenGain.ToString();

        SldMonBlue.Value = Math.Clamp(mon.BlueGain, 30, 100);
        LblMonBlue.Text = mon.BlueGain.ToString();

        // Populate available refresh rates dropdown
        CmbRefreshRates.ItemsSource = mon.AvailableHz.Select(hz => $"{hz} Hz").ToList();
        int curHzIdx = mon.AvailableHz.IndexOf(mon.CurrentHz);
        CmbRefreshRates.SelectedIndex = curHzIdx >= 0 ? curHzIdx : 0;

        PopulateResolutionControls(mon);

        TileDisplayHzText.Text = $"{mon.CurrentHz} Hz";
        TileDisplayResText.Text = $"{mon.FriendlyName} · {mon.ResolutionText}";
        _suppressMonitorEvents = false;
    }

    private void PopulateResolutionControls(DetectedMonitorInfo mon)
    {
        var modes = DisplayResolutionService.GetSupportedResolutions(mon.DeviceName);
        if (modes.Count > 0)
        {
            // Remember the monitor's highest resolution as Native default (e.g. 1920x1080)
            var maxMode = modes[0];
            if (_settings.Hud.NativeResWidth < maxMode.Width)
            {
                _settings.Hud.NativeResWidth = maxMode.Width;
                _settings.Hud.NativeResHeight = maxMode.Height;
            }
        }

        CmbGameResolutions.ItemsSource = modes;
        var selectedMode = modes.FirstOrDefault(m =>
                               m.Width == _settings.Hud.GameResWidth && m.Height == _settings.Hud.GameResHeight)
                           ?? modes.FirstOrDefault(m => m.Width == 1280 && m.Height == 720)
                           ?? modes.FirstOrDefault();

        if (selectedMode != null)
        {
            CmbGameResolutions.SelectedItem = selectedMode;
        }

        string curAspect = DisplayResolutionService.ComputeAspectRatioString(mon.WidthPx, mon.HeightPx);
        TxtCurrentActiveResBadge.Text = $"Hiện tại: {mon.WidthPx} × {mon.HeightPx} ({curAspect} · {mon.CurrentHz}Hz)";
    }

    // ==================== CROSSHAIR STUDIO ====================

    private void BindProfilesList(string selectId)
    {
        _suppressUiEvents = true;
        LstProfiles.ItemsSource = null;
        LstProfiles.ItemsSource = _settings.Profiles;

        var found = _settings.Profiles.FirstOrDefault(p => p.Id == selectId) ?? _settings.Profiles.First();
        LstProfiles.SelectedItem = found;
        _suppressUiEvents = false;

        LoadProfileIntoEditor(found);
    }

    private void LoadProfileIntoEditor(CrosshairProfile p)
    {
        _activeProfile = p;
        _settings.ActiveProfileId = p.Id;

        _suppressUiEvents = true;

        TxtProfileName.Text = p.Name;
        TxtValorantCode.Text = string.IsNullOrWhiteSpace(p.ValorantCode)
            ? ValorantCodeParser.ExportToValorantCode(p)
            : p.ValorantCode;
        TxtCustomHex.Text = p.ColorHex;

        ChkHideOnAds.IsChecked = p.HideOnRightClickAds;
        ChkRainbow.IsChecked = p.RainbowChromaEnabled;
        ChkTShape.IsChecked = p.TShape;
        ChkDiagonalX.IsChecked = p.DiagonalXEnabled;
        ChkCircle.IsChecked = p.CircleEnabled;

        ChkOutlines.IsChecked = p.OutlinesEnabled;
        SldOutlineThick.Value = p.OutlineThickness;
        SldOutlineOpacity.Value = p.OutlineOpacity;

        ChkCenterDot.IsChecked = p.CenterDotEnabled;
        SldDotThick.Value = p.CenterDotThickness;
        SldDotOpacity.Value = p.CenterDotOpacity;

        ChkInnerLines.IsChecked = p.InnerLinesEnabled;
        ChkInnerUnlinked.IsChecked = p.InnerUnlinkedLength;
        SldInnerThick.Value = p.InnerThickness;
        SldInnerLenH.Value = p.InnerLengthH;
        SldInnerLenV.Value = p.InnerLengthV;
        SldInnerLenV.IsEnabled = p.InnerUnlinkedLength;
        SldInnerOffset.Value = p.InnerOffset;
        SldInnerOpacity.Value = p.InnerOpacity;

        ChkOuterLines.IsChecked = p.OuterLinesEnabled;
        SldOuterThick.Value = p.OuterThickness;
        SldOuterLen.Value = p.OuterLengthH;
        SldOuterOffset.Value = p.OuterOffset;
        SldOuterOpacity.Value = p.OuterOpacity;

        SldCircleRadius.Value = p.CircleRadius;
        SldDiagLen.Value = p.DiagonalXLength;
        SldScale.Value = p.Scale;
        SldPosX.Value = p.ScreenOffsetX;
        SldPosY.Value = p.ScreenOffsetY;

        BtnClearPng.IsEnabled = !string.IsNullOrWhiteSpace(p.CustomImagePath);

        UpdateSliderLabels();
        _suppressUiEvents = false;

        PushCrosshairUpdate(regenerateCode: false);
    }

    private void UpdateSliderLabels()
    {
        LblOutlineThick.Text = SldOutlineThick.Value.ToString("0");
        LblOutlineOpacity.Text = SldOutlineOpacity.Value.ToString("0.00", CultureInfo.InvariantCulture);
        LblDotThick.Text = SldDotThick.Value.ToString("0");
        LblDotOpacity.Text = SldDotOpacity.Value.ToString("0.00", CultureInfo.InvariantCulture);

        LblInnerThick.Text = SldInnerThick.Value.ToString("0");
        LblInnerLenH.Text = SldInnerLenH.Value.ToString("0");
        LblInnerLenV.Text = SldInnerLenV.Value.ToString("0");
        LblInnerOffset.Text = SldInnerOffset.Value.ToString("0");
        LblInnerOpacity.Text = SldInnerOpacity.Value.ToString("0.00", CultureInfo.InvariantCulture);

        LblOuterThick.Text = SldOuterThick.Value.ToString("0");
        LblOuterLen.Text = SldOuterLen.Value.ToString("0");
        LblOuterOffset.Text = SldOuterOffset.Value.ToString("0");
        LblOuterOpacity.Text = SldOuterOpacity.Value.ToString("0.00", CultureInfo.InvariantCulture);

        LblCircleRadius.Text = SldCircleRadius.Value.ToString("0");
        LblDiagLen.Text = SldDiagLen.Value.ToString("0");
        LblScale.Text = $"{SldScale.Value:0.0}x";
        LblPosX.Text = $"{SldPosX.Value:0}";
        LblPosY.Text = $"{SldPosY.Value:0}";
    }

    private void ReadEditorIntoActiveProfile()
    {
        _activeProfile.HideOnRightClickAds = ChkHideOnAds.IsChecked == true;
        _activeProfile.RainbowChromaEnabled = ChkRainbow.IsChecked == true;
        _activeProfile.TShape = ChkTShape.IsChecked == true;
        _activeProfile.DiagonalXEnabled = ChkDiagonalX.IsChecked == true;
        _activeProfile.CircleEnabled = ChkCircle.IsChecked == true;

        _activeProfile.OutlinesEnabled = ChkOutlines.IsChecked == true;
        _activeProfile.OutlineThickness = SldOutlineThick.Value;
        _activeProfile.OutlineOpacity = SldOutlineOpacity.Value;

        _activeProfile.CenterDotEnabled = ChkCenterDot.IsChecked == true;
        _activeProfile.CenterDotThickness = SldDotThick.Value;
        _activeProfile.CenterDotOpacity = SldDotOpacity.Value;

        _activeProfile.InnerLinesEnabled = ChkInnerLines.IsChecked == true;
        _activeProfile.InnerUnlinkedLength = ChkInnerUnlinked.IsChecked == true;
        SldInnerLenV.IsEnabled = _activeProfile.InnerUnlinkedLength;

        _activeProfile.InnerThickness = SldInnerThick.Value;
        _activeProfile.InnerLengthH = SldInnerLenH.Value;
        if (!_activeProfile.InnerUnlinkedLength)
        {
            _suppressUiEvents = true;
            SldInnerLenV.Value = SldInnerLenH.Value;
            _suppressUiEvents = false;
        }
        _activeProfile.InnerLengthV = SldInnerLenV.Value;
        _activeProfile.InnerOffset = SldInnerOffset.Value;
        _activeProfile.InnerOpacity = SldInnerOpacity.Value;

        _activeProfile.OuterLinesEnabled = ChkOuterLines.IsChecked == true;
        _activeProfile.OuterThickness = SldOuterThick.Value;
        _activeProfile.OuterLengthH = SldOuterLen.Value;
        _activeProfile.OuterLengthV = SldOuterLen.Value;
        _activeProfile.OuterOffset = SldOuterOffset.Value;
        _activeProfile.OuterOpacity = SldOuterOpacity.Value;

        _activeProfile.CircleRadius = SldCircleRadius.Value;
        _activeProfile.DiagonalXLength = SldDiagLen.Value;
        _activeProfile.Scale = SldScale.Value;
        _activeProfile.ScreenOffsetX = (int)Math.Round(SldPosX.Value);
        _activeProfile.ScreenOffsetY = (int)Math.Round(SldPosY.Value);
    }

    private void PushCrosshairUpdate(bool regenerateCode)
    {
        if (regenerateCode)
        {
            _activeProfile.ValorantCode = ValorantCodeParser.ExportToValorantCode(_activeProfile);
            _suppressUiEvents = true;
            TxtValorantCode.Text = _activeProfile.ValorantCode;
            _suppressUiEvents = false;
        }

        RedrawPreview();
        if (!_headlessMode)
        {
            _overlayWindow.UpdateCrosshair(_activeProfile, _settings.SelectedMonitorIndex);
            ProfileStorageService.Save(_settings);
        }
    }

    private void RedrawPreview()
    {
        var bmp = CrosshairRenderer.RenderBitmap(_activeProfile);
        PreviewImage.Source = bmp;
        bool zoom4x = ChkPreviewZoom.IsChecked == true;
        double factor = zoom4x ? 4.0 : 1.0;
        PreviewImage.Stretch = Stretch.Fill;
        PreviewImage.Width = bmp.PixelWidth * factor;
        PreviewImage.Height = bmp.PixelHeight * factor;
    }

    private void ChkPreviewZoom_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        RedrawPreview();
    }

    private void ShowFeedback(string message, bool isError = false)
    {
        TxtCodeFeedback.Text = message;
        TxtCodeFeedback.Foreground = isError
            ? new SolidColorBrush(Color.FromRgb(248, 113, 113))
            : (Brush)FindResource("StatusGreen");
    }

    // ==================== OVERLAY & WINDOW TOGGLES ====================

    private void BtnToggleOverlay_Click(object sender, RoutedEventArgs e) => ToggleOverlayVisibility();

    private void ToggleOverlayVisibility()
    {
        _settings.OverlayEnabled = !_settings.OverlayEnabled;
        if (!_headlessMode)
        {
            if (_settings.OverlayEnabled)
            {
                _overlayWindow.Show();
                _overlayWindow.UpdateCrosshair(_activeProfile, _settings.SelectedMonitorIndex);
            }
            else
            {
                _overlayWindow.Hide();
            }
        }
        UpdateOverlayButtonText();
        ProfileStorageService.Save(_settings);
    }

    private void UpdateOverlayButtonText()
    {
        if (_settings.OverlayEnabled)
        {
            BtnToggleOverlay.Content = "TÂM NGẮM: ĐANG BẬT (F8)";
            BtnToggleOverlay.Style = (Style)FindResource("PrimaryBtn");
        }
        else
        {
            BtnToggleOverlay.Content = "TÂM NGẮM: ĐANG TẮT (F8)";
            BtnToggleOverlay.Style = (Style)FindResource("SecondaryBtn");
        }
    }

    private void CycleNextPreset()
    {
        if (_settings.Profiles.Count == 0) return;
        int curIdx = _settings.Profiles.FindIndex(p => p.Id == _activeProfile.Id);
        int nextIdx = (curIdx + 1) % _settings.Profiles.Count;
        LstProfiles.SelectedIndex = nextIdx;
    }

    private void ToggleHubWindow()
    {
        if (IsVisible && WindowState != WindowState.Minimized)
            Hide();
        else
            ShowHubWindow();
    }

    private void ShowHubWindow()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void BtnMinimizeToTray_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        _trayIcon?.ShowBalloonTip(
            2000,
            "Gigabyte G25F 2 Tactical Hub",
            "Ứng dụng đang chạy dưới khay hệ thống. Nhấn F8 bật/tắt tâm hoặc F10 để mở lại.",
            System.Windows.Forms.ToolTipIcon.Info);
    }

    // ==================== VALORANT CODE & JSON IMPORT/EXPORT ====================

    private void TxtValorantCode_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ApplyValorantCodeToCurrent();
    }

    private void BtnApplyValorantCode_Click(object sender, RoutedEventArgs e) => ApplyValorantCodeToCurrent();

    private void ApplyValorantCodeToCurrent()
    {
        if (!ValorantCodeParser.TryParse(TxtValorantCode.Text, out var parsed, out string err))
        {
            ShowFeedback(err, isError: true);
            return;
        }

        parsed.Id = _activeProfile.Id;
        parsed.Name = _activeProfile.Name;
        parsed.Category = _activeProfile.Category;
        parsed.ScreenOffsetX = _activeProfile.ScreenOffsetX;
        parsed.ScreenOffsetY = _activeProfile.ScreenOffsetY;
        parsed.Scale = _activeProfile.Scale;
        parsed.HideOnRightClickAds = _activeProfile.HideOnRightClickAds;

        int idx = _settings.Profiles.FindIndex(p => p.Id == _activeProfile.Id);
        if (idx >= 0) _settings.Profiles[idx] = parsed;

        BindProfilesList(parsed.Id);
        ShowFeedback("Đã nạp mã tâm Valorant chuẩn 1:1!");
    }

    private void BtnAddFromValorantCode_Click(object sender, RoutedEventArgs e)
    {
        if (!ValorantCodeParser.TryParse(TxtValorantCode.Text, out var parsed, out string err))
        {
            ShowFeedback(err, isError: true);
            return;
        }

        int customNum = _settings.Profiles.Count(p => p.Category == "Mã Valorant Của Tôi") + 1;
        string requestedName = TxtProfileName.Text.Trim();
        if (string.IsNullOrWhiteSpace(requestedName) ||
            _settings.Profiles.Any(p => p.Name.Equals(requestedName, StringComparison.OrdinalIgnoreCase)))
        {
            requestedName = $"Valorant Custom #{customNum}";
        }

        parsed.Name = requestedName;
        parsed.Category = "Mã Valorant Của Tôi";
        _settings.Profiles.Insert(0, parsed);
        ProfileStorageService.Save(_settings);

        BindProfilesList(parsed.Id);
        ShowFeedback($"Đã lưu '{parsed.Name}' vào thư viện!");
    }

    private void BtnCopyValorantCode_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(TxtValorantCode.Text);
            ShowFeedback("Đã copy mã tâm Valorant!");
        }
        catch { }
    }

    private void BtnExportJson_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = "Xuất bộ sưu tập tâm ngắm ra file .JSON",
            Filter = "JSON Crosshair Pack (*.json)|*.json",
            FileName = "G25F2_Valorant_Crosshairs.json"
        };
        if (dlg.ShowDialog() == true)
        {
            ProfileStorageService.ExportProfilesToFile(dlg.FileName, _settings.Profiles);
            ShowFeedback("Đã xuất gói mẫu tâm thành công!");
        }
    }

    private void BtnImportJson_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Nhập bộ sưu tập tâm ngắm (.JSON)",
            Filter = "JSON Crosshair Pack (*.json)|*.json"
        };
        if (dlg.ShowDialog() == true)
        {
            try
            {
                var imported = ProfileStorageService.ImportProfilesFromFile(dlg.FileName);
                foreach (var item in imported)
                {
                    item.Id = Guid.NewGuid().ToString("N");
                    _settings.Profiles.Insert(0, item);
                }
                ProfileStorageService.Save(_settings);
                BindProfilesList(_settings.Profiles[0].Id);
                ShowFeedback($"Đã nhập thêm {imported.Count} mẫu tâm!");
            }
            catch
            {
                ShowFeedback("File JSON không đúng định dạng.", isError: true);
            }
        }
    }

    private void LstProfiles_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressUiEvents) return;
        if (LstProfiles.SelectedItem is CrosshairProfile selected)
        {
            LoadProfileIntoEditor(selected);
            ShowFeedback("");
        }
    }

    private void BtnRenameProfile_Click(object sender, RoutedEventArgs e)
    {
        string newName = TxtProfileName.Text.Trim();
        if (string.IsNullOrWhiteSpace(newName)) return;
        _activeProfile.Name = newName;
        ProfileStorageService.Save(_settings);
        BindProfilesList(_activeProfile.Id);
        ShowFeedback("Đã đổi tên mẫu tâm!");
    }

    private void BtnDuplicateProfile_Click(object sender, RoutedEventArgs e)
    {
        var copy = _activeProfile.Clone();
        copy.Id = Guid.NewGuid().ToString("N");
        copy.Name = _activeProfile.Name + " (Bản sao)";
        copy.Category = "Tùy chỉnh";
        _settings.Profiles.Insert(0, copy);
        ProfileStorageService.Save(_settings);
        BindProfilesList(copy.Id);
    }

    private void BtnDeleteProfile_Click(object sender, RoutedEventArgs e)
    {
        if (_settings.Profiles.Count <= 1)
        {
            ShowFeedback("Cần giữ ít nhất 1 mẫu tâm trong thư viện.", isError: true);
            return;
        }
        int idx = _settings.Profiles.FindIndex(p => p.Id == _activeProfile.Id);
        if (idx >= 0)
        {
            _settings.Profiles.RemoveAt(idx);
            ProfileStorageService.Save(_settings);
            int nextIdx = Math.Clamp(idx, 0, _settings.Profiles.Count - 1);
            BindProfilesList(_settings.Profiles[nextIdx].Id);
        }
    }

    private void OnParamChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressUiEvents || !IsLoaded) return;
        ReadEditorIntoActiveProfile();
        UpdateSliderLabels();
        PushCrosshairUpdate(regenerateCode: true);
    }

    private void OnSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressUiEvents || !IsLoaded) return;
        ReadEditorIntoActiveProfile();
        UpdateSliderLabels();
        PushCrosshairUpdate(regenerateCode: true);
    }

    private void BtnColorSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string hex)
            ApplyCustomHexColor(hex);
    }

    private void BtnApplyHex_Click(object sender, RoutedEventArgs e) => ApplyCustomHexColor(TxtCustomHex.Text);

    private void ApplyCustomHexColor(string rawHex)
    {
        string clean = rawHex.Trim();
        if (!clean.StartsWith('#')) clean = "#" + clean;
        if (clean.Length != 7)
        {
            ShowFeedback("Mã màu HEX cần đúng dạng #RRGGBB.", isError: true);
            return;
        }

        _activeProfile.ColorHex = clean.ToUpperInvariant();
        TxtCustomHex.Text = _activeProfile.ColorHex;
        PushCrosshairUpdate(regenerateCode: true);

        int idx = LstProfiles.SelectedIndex;
        _suppressUiEvents = true;
        LstProfiles.Items.Refresh();
        LstProfiles.SelectedIndex = idx;
        _suppressUiEvents = false;
    }

    private void BtnLoadPng_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Chọn ảnh tâm ngắm (.PNG nền trong suốt)",
            Filter = "PNG / Image Files (*.png;*.bmp;*.gif)|*.png;*.bmp;*.gif"
        };
        if (dlg.ShowDialog() == true)
        {
            _activeProfile.CustomImagePath = dlg.FileName;
            BtnClearPng.IsEnabled = true;
            PushCrosshairUpdate(regenerateCode: false);
            ShowFeedback("Đã nạp ảnh tâm PNG!");
        }
    }

    private void BtnClearPng_Click(object sender, RoutedEventArgs e)
    {
        _activeProfile.CustomImagePath = null;
        BtnClearPng.IsEnabled = false;
        PushCrosshairUpdate(regenerateCode: false);
    }

    private void BtnResetScreenOffset_Click(object sender, RoutedEventArgs e)
    {
        SldPosX.Value = 0;
        SldPosY.Value = 0;
    }

    private void BtnBgDark_Click(object sender, RoutedEventArgs e) =>
        PreviewBgBorder.Background = new SolidColorBrush(Color.FromRgb(24, 32, 44));

    private void BtnBgWall_Click(object sender, RoutedEventArgs e) =>
        PreviewBgBorder.Background = new SolidColorBrush(Color.FromRgb(142, 118, 92));

    private void BtnBgSky_Click(object sender, RoutedEventArgs e) =>
        PreviewBgBorder.Background = new SolidColorBrush(Color.FromRgb(148, 206, 238));

    private void BtnBgLight_Click(object sender, RoutedEventArgs e) =>
        PreviewBgBorder.Background = new SolidColorBrush(Color.FromRgb(238, 242, 246));

    // ==================== GAME ASSIST, EAGLE EYE & DASHBOARD ====================

    private void LoadHudSettingsIntoUi()
    {
        _suppressHudEvents = true;
        var h = _settings.Hud;

        ChkHudTimer.IsChecked = h.ShowTimer;
        ChkTimerCountdown.IsChecked = h.TimerIsCountdown;
        SldTimerSeconds.Value = Math.Clamp(h.TimerCountdownSeconds, 10, 600);
        LblTimerSeconds.Text = $"{h.TimerCountdownSeconds}s";

        ChkHudRefreshRate.IsChecked = h.ShowRefreshRate;
        ChkHudCounter.IsChecked = h.ShowCounter;
        ChkHudAlignment.IsChecked = h.ShowAlignmentGrid;
        TxtCounterLabel.Text = h.CounterLabel;
        CmbHudCorner.SelectedIndex = Math.Clamp(h.HudCorner, 0, 3);

        ChkAntiCheatSafeEagle.IsChecked = h.AntiCheatSafeLockEagleEye;
        ChkEagleEye.IsChecked = !h.AntiCheatSafeLockEagleEye && h.EagleEyeEnabled;
        ChkEagleEye.IsEnabled = !h.AntiCheatSafeLockEagleEye;
        ChkEagleEyeRmb.IsChecked = h.EagleEyeOnlyOnRightClick;
        ChkEagleEyeRmb.IsEnabled = !h.AntiCheatSafeLockEagleEye;
        SldEagleZoom.Value = Math.Clamp(h.EagleEyeZoom, 1.5, 4.0);
        LblEagleZoom.Text = $"{h.EagleEyeZoom:0.0}x";
        SldEagleSize.Value = Math.Clamp(h.EagleEyeSizePx, 140, 380);
        LblEagleSize.Text = $"{h.EagleEyeSizePx} px";

        ChkShowDashboard.IsChecked = h.ShowDashboard;
        ChkDashCpu.IsChecked = h.DashShowCpu;
        ChkDashRam.IsChecked = h.DashShowRam;
        ChkDashClock.IsChecked = h.DashShowClock;
        SldHudOpacity.Value = Math.Clamp(h.HudOpacity, 0.30, 1.0);
        LblHudOpacity.Text = $"{Math.Round(h.HudOpacity * 100)}%";

        CmbScalingMode.SelectedIndex = Math.Clamp(h.ScalingModeIndex, 0, 2);
        ChkAutoResValorant.IsChecked = h.AutoSwitchResForValorant;
        ChkRestoreResOnExit.IsChecked = h.RestoreNativeResOnExit;

        ChkCloseToTray.IsChecked = h.MinimizeToTrayOnClose;
        ChkRunAtStartup.IsChecked = IsStartupEnabled();
        _suppressHudEvents = false;
    }

    private void ReadUiIntoHudSettings()
    {
        var h = _settings.Hud;
        h.ShowTimer = ChkHudTimer.IsChecked == true;
        h.TimerIsCountdown = ChkTimerCountdown.IsChecked == true;
        h.TimerCountdownSeconds = (int)Math.Round(SldTimerSeconds.Value);
        LblTimerSeconds.Text = $"{h.TimerCountdownSeconds}s";

        h.ShowRefreshRate = ChkHudRefreshRate.IsChecked == true;
        h.ShowCounter = ChkHudCounter.IsChecked == true;
        h.ShowAlignmentGrid = ChkHudAlignment.IsChecked == true;
        h.CounterLabel = TxtCounterLabel.Text;
        h.HudCorner = Math.Max(0, CmbHudCorner.SelectedIndex);

        h.AntiCheatSafeLockEagleEye = ChkAntiCheatSafeEagle.IsChecked == true;
        ChkEagleEye.IsEnabled = !h.AntiCheatSafeLockEagleEye;
        ChkEagleEyeRmb.IsEnabled = !h.AntiCheatSafeLockEagleEye;
        if (h.AntiCheatSafeLockEagleEye)
        {
            _suppressHudEvents = true;
            ChkEagleEye.IsChecked = false;
            _suppressHudEvents = false;
            h.EagleEyeEnabled = false;
        }
        else
        {
            h.EagleEyeEnabled = ChkEagleEye.IsChecked == true;
        }

        h.EagleEyeOnlyOnRightClick = ChkEagleEyeRmb.IsChecked == true;
        h.EagleEyeZoom = SldEagleZoom.Value;
        LblEagleZoom.Text = $"{h.EagleEyeZoom:0.0}x";
        h.EagleEyeSizePx = (int)Math.Round(SldEagleSize.Value);
        LblEagleSize.Text = $"{h.EagleEyeSizePx} px";

        h.ShowDashboard = ChkShowDashboard.IsChecked == true;
        h.DashShowCpu = ChkDashCpu.IsChecked == true;
        h.DashShowRam = ChkDashRam.IsChecked == true;
        h.DashShowClock = ChkDashClock.IsChecked == true;
        h.HudOpacity = SldHudOpacity.Value;
        LblHudOpacity.Text = $"{Math.Round(h.HudOpacity * 100)}%";

        h.ScalingModeIndex = Math.Clamp(CmbScalingMode.SelectedIndex, 0, 2);
        h.AutoSwitchResForValorant = ChkAutoResValorant.IsChecked == true;
        h.RestoreNativeResOnExit = ChkRestoreResOnExit.IsChecked == true;

        h.MinimizeToTrayOnClose = ChkCloseToTray.IsChecked == true;
    }

    private void PushHudUpdates()
    {
        if (!_headlessMode)
        {
            var mons = _ddcService.Monitors;
            int idx = Math.Clamp(_settings.SelectedMonitorIndex, 0, Math.Max(0, mons.Count - 1));
            int hz = mons.Count > 0 ? mons[idx].CurrentHz : 60;
            string res = mons.Count > 0 ? mons[idx].ResolutionText : "1920x1080";

            _hudWindow.ApplySettings(_settings.Hud, idx, hz, res);
            _eagleEyeWindow.ApplySettings(_settings.Hud, idx);
        }
        ProfileStorageService.Save(_settings);
    }

    private void OnHudSettingChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressHudEvents || !IsLoaded) return;
        ReadUiIntoHudSettings();
        PushHudUpdates();
    }

    private void OnHudSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressHudEvents || !IsLoaded) return;
        ReadUiIntoHudSettings();
        PushHudUpdates();
    }

    private void CmbHudCorner_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressHudEvents || !IsLoaded) return;
        ReadUiIntoHudSettings();
        PushHudUpdates();
    }

    private void TxtCounterLabel_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressHudEvents || !IsLoaded) return;
        ReadUiIntoHudSettings();
        PushHudUpdates();
    }

    private void BtnTimerPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && int.TryParse(btn.Tag?.ToString(), out int sec))
        {
            SldTimerSeconds.Value = sec;
            _hudWindow.ResetTimer();
        }
    }

    private void BtnTimerStartPause_Click(object sender, RoutedEventArgs e)
    {
        if (!_settings.Hud.ShowTimer)
        {
            ChkHudTimer.IsChecked = true;
        }
        _hudWindow.ToggleTimerStartPause();
    }

    private void BtnTimerReset_Click(object sender, RoutedEventArgs e) => _hudWindow.ResetTimer();

    private void BtnCounterInc_Click(object sender, RoutedEventArgs e) => IncrementCounterHotkey();

    private void BtnCounterDec_Click(object sender, RoutedEventArgs e)
    {
        _settings.Hud.CounterValue = Math.Max(0, _settings.Hud.CounterValue - 1);
        PushHudUpdates();
    }

    private void BtnCounterReset_Click(object sender, RoutedEventArgs e)
    {
        _settings.Hud.CounterValue = 0;
        PushHudUpdates();
    }

    private void IncrementCounterHotkey()
    {
        if (!_settings.Hud.ShowCounter)
        {
            _suppressHudEvents = true;
            ChkHudCounter.IsChecked = true;
            _suppressHudEvents = false;
            _settings.Hud.ShowCounter = true;
        }
        _settings.Hud.CounterValue++;
        PushHudUpdates();
    }

    private void ToggleEagleEyeHotkey()
    {
        if (_settings.Hud.AntiCheatSafeLockEagleEye) return; // Locked for Anti-Cheat safety
        _settings.Hud.EagleEyeEnabled = !_settings.Hud.EagleEyeEnabled;
        _suppressHudEvents = true;
        ChkEagleEye.IsChecked = _settings.Hud.EagleEyeEnabled;
        _suppressHudEvents = false;
        PushHudUpdates();
    }

    private void RefreshDashboardTiles()
    {
        var (cpu, usedGb, totalGb, loadPct) = _hudWindow.QueryLiveSystemMetrics();
        TileCpuText.Text = $"{cpu:0.0}%";
        TileRamText.Text = $"{usedGb:0.0} / {totalGb:0.0} GB";
        TileRamSubText.Text = $"Đã sử dụng {loadPct}% bộ nhớ vật lý";

        if (!_headlessMode && (++_gammaKeepAliveCounter % 3 == 0))
        {
            _ddcService.ReapplyActiveGpuLuts();
            CheckAutoValorantResolutionSwitch();
        }
    }

    // ==================== GAME RESOLUTION & ASPECT RATIO SWITCHING ====================

    private string? GetActiveMonitorDeviceName(out int preferredHz)
    {
        var mons = _ddcService.Monitors;
        int idx = Math.Clamp(_settings.SelectedMonitorIndex, 0, Math.Max(0, mons.Count - 1));
        if (mons.Count > 0)
        {
            preferredHz = mons[idx].MaxHz;
            return mons[idx].DeviceName;
        }
        preferredHz = 120;
        return null;
    }

    private void ApplyTargetResolution(int width, int height, bool saveAsGameTarget)
    {
        if (saveAsGameTarget && !(width == _settings.Hud.NativeResWidth && height == _settings.Hud.NativeResHeight))
        {
            _settings.Hud.GameResWidth = width;
            _settings.Hud.GameResHeight = height;
            ProfileStorageService.Save(_settings);
        }

        string? dev = GetActiveMonitorDeviceName(out int prefHz);
        var scaling = (DisplayScalingMode)Math.Clamp(_settings.Hud.ScalingModeIndex, 0, 2);

        bool ok = DisplayResolutionService.TryApplyResolution(dev, width, height, scaling, prefHz, out string msg);
        if (ok)
        {
            _switchedByAppSession = !(width == _settings.Hud.NativeResWidth && height == _settings.Hud.NativeResHeight);
            LoadMonitorList();
            if (!_headlessMode)
            {
                _overlayWindow.UpdateCrosshair(_activeProfile, _settings.SelectedMonitorIndex);
                PushHudUpdates();
            }
        }

        TxtResSwitchFeedback.Text = msg;
        TxtResSwitchFeedback.Foreground = ok
            ? (Brush)FindResource("StatusGreen")
            : new SolidColorBrush(Color.FromRgb(248, 113, 113));
    }

    private void BtnQuickRes_Click(object sender, RoutedEventArgs e)
    {
        if (sender is System.Windows.Controls.Button btn && btn.Tag is string tag)
        {
            var parts = tag.Split('x');
            if (parts.Length == 2 && int.TryParse(parts[0], out int w) && int.TryParse(parts[1], out int h))
            {
                ApplyTargetResolution(w, h, saveAsGameTarget: true);
            }
        }
    }

    private void BtnApplySelectedRes_Click(object sender, RoutedEventArgs e)
    {
        if (CmbGameResolutions.SelectedItem is DisplayResolutionMode mode)
        {
            ApplyTargetResolution(mode.Width, mode.Height, saveAsGameTarget: true);
        }
    }

    private void BtnToggleGameNativeRes_Click(object sender, RoutedEventArgs e) => ToggleGameAndNativeResolution();

    private void BtnRestoreNativeRes_Click(object sender, RoutedEventArgs e)
    {
        ApplyTargetResolution(_settings.Hud.NativeResWidth, _settings.Hud.NativeResHeight, saveAsGameTarget: false);
    }

    private void ToggleGameAndNativeResolution()
    {
        if (CmbGameResolutions.SelectedItem is DisplayResolutionMode mode &&
            !(mode.Width == _settings.Hud.NativeResWidth && mode.Height == _settings.Hud.NativeResHeight))
        {
            _settings.Hud.GameResWidth = mode.Width;
            _settings.Hud.GameResHeight = mode.Height;
        }

        string? dev = GetActiveMonitorDeviceName(out _);
        var (curW, curH, _) = DisplayResolutionService.GetCurrentResolution(dev);

        bool currentlyAtGameRes = (curW == _settings.Hud.GameResWidth && curH == _settings.Hud.GameResHeight);
        if (currentlyAtGameRes)
        {
            ApplyTargetResolution(_settings.Hud.NativeResWidth, _settings.Hud.NativeResHeight, saveAsGameTarget: false);
        }
        else
        {
            ApplyTargetResolution(_settings.Hud.GameResWidth, _settings.Hud.GameResHeight, saveAsGameTarget: true);
        }
    }

    private void CmbScalingMode_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressHudEvents || !IsLoaded) return;
        ReadUiIntoHudSettings();
        ProfileStorageService.Save(_settings);
    }

    private void CheckAutoValorantResolutionSwitch()
    {
        if (!_settings.Hud.AutoSwitchResForValorant) return;

        bool valRunning = System.Diagnostics.Process.GetProcessesByName("VALORANT-Win64-Shipping").Length > 0;
        if (valRunning && !_valorantWasRunning)
        {
            _valorantWasRunning = true;
            ApplyTargetResolution(_settings.Hud.GameResWidth, _settings.Hud.GameResHeight, saveAsGameTarget: false);
        }
        else if (!valRunning && _valorantWasRunning)
        {
            _valorantWasRunning = false;
            ApplyTargetResolution(_settings.Hud.NativeResWidth, _settings.Hud.NativeResHeight, saveAsGameTarget: false);
        }
    }

    // ==================== VALORANT & ADMIN COMPATIBILITY ====================

    private void RefreshAdminAndValorantStatus()
    {
        var st = GameOverlayCompatibilityService.InspectValorantStatus();

        if (st.IsRunningAsAdmin)
        {
            BtnAdminElevate.Content = "Quyền: ADMIN ✓";
            BtnAdminElevate.Foreground = (Brush)FindResource("StatusGreen");
            BtnAdminElevate.IsEnabled = false;
            BtnAdminElevate.Opacity = 1.0;
        }
        else
        {
            BtnAdminElevate.Content = "Nâng quyền Admin";
            BtnAdminElevate.IsEnabled = true;
        }

        if (_headlessMode)
        {
            BannerValorantFix.Visibility = Visibility.Collapsed;
            TxtGameCompatSummary.Text = "VALORANT & Windows 11 DirectFlip: ĐÃ TỐI ƯU HIỂN THỊ (Toàn màn hình cửa sổ 1920x1080 + Tắt DirectFlip).";
            return;
        }

        if (st.ValorantInstalled && !st.IsFullyOptimized)
        {
            BannerValorantFix.Visibility = Visibility.Visible;
            TxtGameCompatSummary.Text =
                $"Phát hiện VALORANT chưa tối ưu lớp phủ (Fullscreen độc quyền = {(st.AnyExclusiveFullscreenConfig ? "Đang bật" : "Đã tắt")}, DirectFlip Bypass = {(st.DirectFlipDisabledForValorant ? "Đã bật" : "Chưa bật")}). Bấm nút bên dưới để sửa tự động!";
            TxtGameCompatSummary.Foreground = (Brush)FindResource("AccentOrange");
        }
        else if (st.ValorantInstalled)
        {
            BannerValorantFix.Visibility = Visibility.Collapsed;
            TxtGameCompatSummary.Text = "VALORANT đã được tối ưu hoàn chỉnh (Toàn màn hình cửa sổ + Tắt DirectFlip Windows 11) — Tâm ngắm & Phím tắt luôn hoạt động!";
            TxtGameCompatSummary.Foreground = (Brush)FindResource("StatusGreen");
        }
        else
        {
            BannerValorantFix.Visibility = Visibility.Collapsed;
            TxtGameCompatSummary.Text = "Hãy đặt chế độ hiển thị trong Game là 'Toàn màn hình cửa sổ' (Windowed Fullscreen) và chọn file .EXE game bên dưới nếu bị ẩn tâm.";
            TxtGameCompatSummary.Foreground = (Brush)FindResource("AccentCyan");
        }
    }

    private void BtnAdminElevate_Click(object sender, RoutedEventArgs e)
    {
        if (GameOverlayCompatibilityService.TryRelaunchAsAdministrator())
        {
            _explicitExitRequested = true;
            Close();
        }
    }

    private void BtnFixValorant_Click(object sender, RoutedEventArgs e)
    {
        int w = _settings.Hud.GameResWidth > 0 ? _settings.Hud.GameResWidth : 1280;
        int h = _settings.Hud.GameResHeight > 0 ? _settings.Hud.GameResHeight : 720;
        if (CmbGameResolutions.SelectedItem is DisplayResolutionMode selectedMode)
        {
            w = selectedMode.Width;
            h = selectedMode.Height;
        }

        var (ok, msg) = GameOverlayCompatibilityService.ApplyValorantOverlayFix(w, h);
        RefreshAdminAndValorantStatus();
        TxtGameCompatSummary.Text = msg;
        TxtGameCompatSummary.Foreground = ok
            ? (Brush)FindResource("StatusGreen")
            : new SolidColorBrush(Color.FromRgb(248, 113, 113));
        ShowFeedback(ok ? "Đã tối ưu hiển thị cho VALORANT!" : msg, isError: !ok);
    }

    private void BtnFixCustomGameExe_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Chọn file .EXE của Game cần hiển thị Tâm ngắm (CS2, Apex, PUBG...)",
            Filter = "Game Executable (*.exe)|*.exe"
        };
        if (dlg.ShowDialog() == true)
        {
            bool ok = GameOverlayCompatibilityService.DisableDirectFlipForExecutable(dlg.FileName);
            TxtGameCompatSummary.Text = ok
                ? $"Đã tắt DirectFlip cho '{Path.GetFileName(dlg.FileName)}'! Hãy nhớ để game ở chế độ Windowed Fullscreen (Không viền)."
                : "Không thể ghi cấu hình DirectX cho file này.";
            TxtGameCompatSummary.Foreground = ok
                ? (Brush)FindResource("StatusGreen")
                : new SolidColorBrush(Color.FromRgb(248, 113, 113));
        }
    }

    // ==================== MONITOR DISPLAY & REFRESH RATE ====================

    private void CmbMonitors_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressMonitorEvents) return;
        if (CmbMonitors.SelectedItem is DetectedMonitorInfo mon)
        {
            _settings.SelectedMonitorIndex = mon.Index;
            PopulateMonitorControls(mon);
            if (!_headlessMode)
            {
                _overlayWindow.UpdateCrosshair(_activeProfile, mon.Index);
            }
            PushHudUpdates();
        }
    }

    private void BtnRefreshMonitors_Click(object sender, RoutedEventArgs e) => LoadMonitorList();

    private void SldMonitorDisplay_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressMonitorEvents || !IsLoaded) return;
        PushMonitorDisplaySettings();
    }

    private void SldMonVolume_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressMonitorEvents || !IsLoaded) return;
        int val = (int)Math.Round(SldMonVolume.Value);
        LblMonVolume.Text = $"{val}%";
        _ddcService.QueueVcpWrite(_settings.SelectedMonitorIndex, MonitorDdcService.VCP_AUDIO_VOLUME, val);
    }

    private void SldMonRgb_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppressMonitorEvents || !IsLoaded) return;
        PushMonitorDisplaySettings();
    }

    private void PushMonitorDisplaySettings()
    {
        int b = (int)Math.Round(SldMonBrightness.Value);
        int c = (int)Math.Round(SldMonContrast.Value);
        int beq = (int)Math.Round(SldMonBlackEq.Value);
        int lbl = (int)Math.Round(SldMonLowBlue.Value);
        int r = (int)Math.Round(SldMonRed.Value);
        int g = (int)Math.Round(SldMonGreen.Value);
        int bl = (int)Math.Round(SldMonBlue.Value);

        LblMonBrightness.Text = $"{b}%";
        LblMonContrast.Text = $"{c}%";
        LblMonBlackEq.Text = beq.ToString();
        LblMonLowBlue.Text = lbl.ToString();
        LblMonRed.Text = r.ToString();
        LblMonGreen.Text = g.ToString();
        LblMonBlue.Text = bl.ToString();

        _ddcService.ApplyDisplayAdjustments(_settings.SelectedMonitorIndex, b, c, beq, lbl, r, g, bl);
    }

    private void ApplyMonitorPicturePreset(int brightness, int contrast, int blackEq, int lowBlue, int r, int g, int b)
    {
        _suppressMonitorEvents = true;
        SldMonBrightness.Value = brightness;
        SldMonContrast.Value = contrast;
        SldMonBlackEq.Value = blackEq;
        SldMonLowBlue.Value = lowBlue;
        SldMonRed.Value = r;
        SldMonGreen.Value = g;
        SldMonBlue.Value = b;
        _suppressMonitorEvents = false;
        PushMonitorDisplaySettings();
    }

    private void BtnResetMonitorColor_Click(object sender, RoutedEventArgs e)
    {
        ApplyMonitorPicturePreset(50, 50, 10, 0, 100, 100, 100);
        _ddcService.ResetGpuGammaLut(_settings.SelectedMonitorIndex);
    }

    private void BtnPresetFps_Click(object sender, RoutedEventArgs e) => ApplyMonitorPicturePreset(56, 58, 15, 0, 100, 99, 100);
    private void BtnPresetCs2_Click(object sender, RoutedEventArgs e) => ApplyMonitorPicturePreset(58, 64, 16, 0, 100, 100, 100);
    private void BtnPresetMoba_Click(object sender, RoutedEventArgs e) => ApplyMonitorPicturePreset(54, 60, 12, 0, 100, 100, 98);
    private void BtnPresetSrgb_Click(object sender, RoutedEventArgs e) => ApplyMonitorPicturePreset(50, 50, 10, 0, 100, 100, 100);
    private void BtnPresetCinema_Click(object sender, RoutedEventArgs e) => ApplyMonitorPicturePreset(52, 58, 10, 2, 100, 97, 95);
    private void BtnPresetNight_Click(object sender, RoutedEventArgs e) => ApplyMonitorPicturePreset(42, 46, 10, 7, 100, 94, 88);

    private void BtnInputDp_Click(object sender, RoutedEventArgs e) =>
        _ddcService.QueueVcpWrite(_settings.SelectedMonitorIndex, MonitorDdcService.VCP_INPUT_SOURCE, (int)MonitorDdcService.INPUT_DISPLAYPORT);

    private void BtnInputHdmi1_Click(object sender, RoutedEventArgs e) =>
        _ddcService.QueueVcpWrite(_settings.SelectedMonitorIndex, MonitorDdcService.VCP_INPUT_SOURCE, (int)MonitorDdcService.INPUT_HDMI_1);

    private void BtnInputHdmi2_Click(object sender, RoutedEventArgs e) =>
        _ddcService.QueueVcpWrite(_settings.SelectedMonitorIndex, MonitorDdcService.VCP_INPUT_SOURCE, (int)MonitorDdcService.INPUT_HDMI_2);

    private void BtnApplyHz_Click(object sender, RoutedEventArgs e)
    {
        if (CmbRefreshRates.SelectedItem is string s &&
            int.TryParse(s.Replace("Hz", "").Trim(), out int targetHz))
        {
            bool ok = _ddcService.TrySetMonitorRefreshRate(_settings.SelectedMonitorIndex, targetHz, out string msg);
            TxtHzFeedback.Text = msg;
            TxtHzFeedback.Foreground = ok
                ? (Brush)FindResource("StatusGreen")
                : new SolidColorBrush(Color.FromRgb(248, 113, 113));
            if (ok) LoadMonitorList();
        }
    }

    // ==================== WINDOWS STARTUP & LIFECYCLE ====================

    private static bool IsStartupEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRegKey, false);
            return key?.GetValue(StartupValueName) != null;
        }
        catch { return false; }
    }

    private void ChkRunAtStartup_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressHudEvents || !IsLoaded) return;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRegKey, true);
            if (key == null) return;
            if (ChkRunAtStartup.IsChecked == true)
            {
                string exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "GigabyteG25F2Hub.exe");
                key.SetValue(StartupValueName, $"\"{exePath}\"");
            }
            else
            {
                key.DeleteValue(StartupValueName, false);
            }
        }
        catch { }
    }

    private void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (!_headlessMode && !_explicitExitRequested && _settings.Hud.MinimizeToTrayOnClose)
        {
            e.Cancel = true;
            BtnMinimizeToTray_Click(this, new RoutedEventArgs());
        }
    }

    private void MainWindow_Closed(object? sender, EventArgs e)
    {
        if (!_headlessMode)
        {
            SystemEvents.DisplaySettingsChanged -= OnSystemDisplaySettingsChanged;
            if (_switchedByAppSession && _settings.Hud.RestoreNativeResOnExit)
            {
                string? dev = GetActiveMonitorDeviceName(out int prefHz);
                DisplayResolutionService.TryApplyResolution(
                    dev, _settings.Hud.NativeResWidth, _settings.Hud.NativeResHeight, DisplayScalingMode.DriverDefault, prefHz, out _);
            }
        }

        OverlayWin32Helper.ExternalForegroundWindowChanged -= OnExternalGameFocusChanged;
        OverlayWin32Helper.StopForegroundListener();
        _dashboardUiTimer.Stop();
        if (_trayIcon != null)
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        _hotkeyService.Dispose();
        _ddcService.Dispose();
        _overlayWindow.Close();
        _hudWindow.Close();
        _eagleEyeWindow.Close();
    }
}
