using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GigabyteG25F2Hub.Models;
using GigabyteG25F2Hub.Services;

namespace GigabyteG25F2Hub.Overlay;

public class CrosshairOverlayWindow : Window
{
    private const int VK_RBUTTON = 0x02;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private readonly System.Windows.Controls.Image _image;
    private readonly DispatcherTimer _topmostWatchdog;
    private readonly DispatcherTimer _dynamicTimer;
    private CrosshairProfile _currentProfile = ValorantCodeParser.CreateValorantDefaults();
    private int _monitorIndex = 0;
    private IntPtr _hwnd = IntPtr.Zero;
    private double _chromaHue = 0.0;
    private bool _hiddenByAds = false;

    public CrosshairOverlayWindow()
    {
        Title = "G25F2 Crosshair Overlay";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        IsHitTestVisible = false;
        Focusable = false;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        Width = CrosshairRenderer.BufferSize;
        Height = CrosshairRenderer.BufferSize;

        _image = new System.Windows.Controls.Image
        {
            Stretch = Stretch.Fill,
            SnapsToDevicePixels = true,
            UseLayoutRounding = true,
            IsHitTestVisible = false
        };
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.NearestNeighbor);
        Content = _image;

        SourceInitialized += OnSourceInitialized;

        // Fast 200ms Z-order watchdog — zero work unless an external window climbed above us
        _topmostWatchdog = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _topmostWatchdog.Tick += (_, _) =>
        {
            if (IsVisible && _hwnd != IntPtr.Zero)
                OverlayWin32Helper.EnsureTopOfZOrder(_hwnd);
        };
        _topmostWatchdog.Start();

        OverlayWin32Helper.ExternalForegroundWindowChanged += OnExternalForegroundChanged;

        _dynamicTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
        _dynamicTimer.Tick += OnDynamicTick;
    }

    private void OnExternalForegroundChanged()
    {
        if (!IsVisible || _hwnd == IntPtr.Zero) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Send, () =>
        {
            if (IsVisible && _hwnd != IntPtr.Zero)
                OverlayWin32Helper.EnsureTopOfZOrder(_hwnd, forceCycle: true);
        });
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        OverlayWin32Helper.ApplyOverlayExtendedStyles(_hwnd);
        RepositionToMonitorCenter();
        Redraw();
    }

    public void UpdateCrosshair(CrosshairProfile profile, int monitorIndex)
    {
        _currentProfile = profile;
        _monitorIndex = monitorIndex;

        bool needDynamicLoop = profile.HideOnRightClickAds || profile.RainbowChromaEnabled;
        if (needDynamicLoop && !_dynamicTimer.IsEnabled)
            _dynamicTimer.Start();
        else if (!needDynamicLoop && _dynamicTimer.IsEnabled)
        {
            _dynamicTimer.Stop();
            _hiddenByAds = false;
            _image.Opacity = 1.0;
        }

        RepositionToMonitorCenter();
        Redraw();
    }

    private void OnDynamicTick(object? sender, EventArgs e)
    {
        if (!IsVisible) return;

        if (_currentProfile.HideOnRightClickAds)
        {
            bool rmbDown = (GetAsyncKeyState(VK_RBUTTON) & 0x8000) != 0;
            if (rmbDown != _hiddenByAds)
            {
                _hiddenByAds = rmbDown;
                _image.Opacity = _hiddenByAds ? 0.0 : 1.0;
            }
        }
        else if (_hiddenByAds)
        {
            _hiddenByAds = false;
            _image.Opacity = 1.0;
        }

        if (_currentProfile.RainbowChromaEnabled && !_hiddenByAds)
        {
            _chromaHue = (_chromaHue + 3.0) % 360.0;
            _image.Source = CrosshairRenderer.RenderBitmap(_currentProfile, _chromaHue);
        }
    }

    public void RepositionToMonitorCenter()
    {
        if (_hwnd == IntPtr.Zero) return;

        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length == 0) return;

        int idx = Math.Clamp(_monitorIndex, 0, screens.Length - 1);
        var bounds = screens[idx].Bounds;

        int boxPx = CrosshairRenderer.BufferSize;
        int physCenterX = bounds.Left + (bounds.Width / 2) + _currentProfile.ScreenOffsetX;
        int physCenterY = bounds.Top + (bounds.Height / 2) + _currentProfile.ScreenOffsetY;

        int winLeftPx = physCenterX - (boxPx / 2);
        int winTopPx = physCenterY - (boxPx / 2);

        OverlayWin32Helper.ApplyOverlayExtendedStyles(_hwnd);
        OverlayWin32Helper.SetWindowPos(
            _hwnd,
            OverlayWin32Helper.HWND_TOPMOST,
            winLeftPx,
            winTopPx,
            boxPx,
            boxPx,
            OverlayWin32Helper.SWP_NOACTIVATE | (IsVisible ? OverlayWin32Helper.SWP_SHOWWINDOW : 0));

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Redraw);
    }

    private void Redraw()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var bmp = CrosshairRenderer.RenderBitmap(
            _currentProfile,
            _currentProfile.RainbowChromaEnabled ? _chromaHue : null);

        double scaleForCustomImg = !string.IsNullOrWhiteSpace(_currentProfile.CustomImagePath)
            ? Math.Clamp(_currentProfile.Scale, 0.25, 5.0)
            : 1.0;

        _image.Width = (bmp.PixelWidth * scaleForCustomImg) / dpi.DpiScaleX;
        _image.Height = (bmp.PixelHeight * scaleForCustomImg) / dpi.DpiScaleY;
        _image.Source = bmp;
    }

    protected override void OnClosed(EventArgs e)
    {
        OverlayWin32Helper.ExternalForegroundWindowChanged -= OnExternalForegroundChanged;
        _topmostWatchdog.Stop();
        _dynamicTimer.Stop();
        base.OnClosed(e);
    }
}
