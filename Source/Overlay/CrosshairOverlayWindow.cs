using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GigabyteG25F2Hub.Models;
using GigabyteG25F2Hub.Services;

namespace GigabyteG25F2Hub.Overlay;

/// <summary>
/// 1:1 Physical-Pixel Click-Through Crosshair Overlay Window.
/// Supports automatic hide while holding Right Mouse Button (ADS) and smooth 60fps Rainbow Chroma cycling.
/// </summary>
public class CrosshairOverlayWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_NOACTIVATE = 0x08000000;

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOSIZE = 0x0001;

    private const int VK_RBUTTON = 0x02;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private readonly System.Windows.Controls.Image _image;
    private readonly DispatcherTimer _topmostTimer;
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

        _topmostTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1.5) };
        _topmostTimer.Tick += (_, _) => EnsureTopmost();
        _topmostTimer.Start();

        _dynamicTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
        _dynamicTimer.Tick += OnDynamicTick;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        int exStyle = GetWindowLong(_hwnd, GWL_EXSTYLE);
        SetWindowLong(_hwnd, GWL_EXSTYLE,
            exStyle | WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);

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

        int boxPx = CrosshairRenderer.BufferSize; // 321 physical pixels (exact center index = 160)
        int physCenterX = bounds.Left + (bounds.Width / 2) + _currentProfile.ScreenOffsetX;
        int physCenterY = bounds.Top + (bounds.Height / 2) + _currentProfile.ScreenOffsetY;

        int winLeftPx = physCenterX - (boxPx / 2); // physCenterX - 160 -> pixel index 160 lands on physCenterX!
        int winTopPx = physCenterY - (boxPx / 2);

        SetWindowPos(
            _hwnd,
            HWND_TOPMOST,
            winLeftPx,
            winTopPx,
            boxPx,
            boxPx,
            SWP_NOACTIVATE | (IsVisible ? SWP_SHOWWINDOW : 0));

        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, Redraw);
    }

    private void Redraw()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var bmp = CrosshairRenderer.RenderBitmap(
            _currentProfile,
            _currentProfile.RainbowChromaEnabled ? _chromaHue : null);

        // Map bitmap 1:1 to physical screen pixels regardless of Windows DPI scaling
        double scaleForCustomImg = !string.IsNullOrWhiteSpace(_currentProfile.CustomImagePath)
            ? Math.Clamp(_currentProfile.Scale, 0.25, 5.0)
            : 1.0;

        _image.Width = (bmp.PixelWidth * scaleForCustomImg) / dpi.DpiScaleX;
        _image.Height = (bmp.PixelHeight * scaleForCustomImg) / dpi.DpiScaleY;
        _image.Source = bmp;
    }

    private void EnsureTopmost()
    {
        if (!IsVisible || _hwnd == IntPtr.Zero) return;
        SetWindowPos(_hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    protected override void OnClosed(EventArgs e)
    {
        _topmostTimer.Stop();
        _dynamicTimer.Stop();
        base.OnClosed(e);
    }
}
