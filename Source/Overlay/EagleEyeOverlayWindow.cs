using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GigabyteG25F2Hub.Models;
using Color = System.Windows.Media.Color;

namespace GigabyteG25F2Hub.Overlay;

/// <summary>
/// Gigabyte "Eagle Eye" Digital Sniper Magnifier Overlay.
/// Uses Win32 WDA_EXCLUDEFROMCAPTURE so it magnifies the live center screen pixels cleanly
/// at 30+ FPS without recursively capturing itself.
/// </summary>
public class EagleEyeOverlayWindow : Window
{
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TRANSPARENT = 0x00000020;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int WS_EX_LAYERED = 0x00080000;
    private const int WS_EX_NOACTIVATE = 0x08000000;
    private const uint WDA_EXCLUDEFROMCAPTURE = 0x00000011;

    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_SHOWWINDOW = 0x0040;
    private const int VK_RBUTTON = 0x02;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private readonly Border _scopeBorder;
    private readonly System.Windows.Controls.Image _scopeImage;
    private readonly DispatcherTimer _captureTimer;

    private TacticalHudSettings _settings = new();
    private int _monitorIndex = 0;
    private IntPtr _hwnd = IntPtr.Zero;
    private WriteableBitmap? _wb;

    public EagleEyeOverlayWindow()
    {
        Title = "G25F2 Eagle Eye";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        IsHitTestVisible = false;
        Focusable = false;
        Width = 240;
        Height = 240;

        _scopeImage = new System.Windows.Controls.Image
        {
            Stretch = Stretch.Fill,
            IsHitTestVisible = false
        };
        RenderOptions.SetBitmapScalingMode(_scopeImage, BitmapScalingMode.NearestNeighbor);

        _scopeBorder = new Border
        {
            BorderBrush = new SolidColorBrush(Color.FromArgb(210, 255, 107, 0)),
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(8),
            ClipToBounds = true,
            Child = _scopeImage
        };

        Content = _scopeBorder;
        SourceInitialized += OnSourceInitialized;

        _captureTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _captureTimer.Tick += OnCaptureTick;
        OverlayWin32Helper.ExternalForegroundWindowChanged += OnExternalForegroundChanged;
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

        try { SetWindowDisplayAffinity(_hwnd, WDA_EXCLUDEFROMCAPTURE); } catch { }
        Reposition();
    }

    public void ApplySettings(TacticalHudSettings settings, int monitorIndex)
    {
        _settings = settings;
        _monitorIndex = monitorIndex;

        if (!settings.EagleEyeEnabled)
        {
            _captureTimer.Stop();
            if (IsVisible) Hide();
            return;
        }

        if (!IsVisible) Show();
        Reposition();
        if (!_captureTimer.IsEnabled) _captureTimer.Start();
    }

    private void Reposition()
    {
        if (_hwnd == IntPtr.Zero) return;
        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length == 0) return;

        int idx = Math.Clamp(_monitorIndex, 0, screens.Length - 1);
        var b = screens[idx].Bounds;

        int sizePx = Math.Clamp(_settings.EagleEyeSizePx, 120, 420);
        // Position scope cleanly above-right or dead-center depending on preference; Gigabyte Eagle Eye sits centered!
        int left = b.Left + (b.Width / 2) - (sizePx / 2);
        int top = b.Top + (b.Height / 2) - (sizePx / 2);

        SetWindowPos(_hwnd, HWND_TOPMOST, left, top, sizePx, sizePx,
            SWP_NOACTIVATE | (IsVisible ? SWP_SHOWWINDOW : 0));
    }

    private void OnCaptureTick(object? sender, EventArgs e)
    {
        if (!_settings.EagleEyeEnabled) return;
        if (_hwnd != IntPtr.Zero) OverlayWin32Helper.EnsureTopOfZOrder(_hwnd);

        if (_settings.EagleEyeOnlyOnRightClick)
        {
            bool rmb = (GetAsyncKeyState(VK_RBUTTON) & 0x8000) != 0;
            _scopeBorder.Opacity = rmb ? 1.0 : 0.0;
            if (!rmb) return;
        }
        else
        {
            _scopeBorder.Opacity = 1.0;
        }

        try
        {
            var screens = System.Windows.Forms.Screen.AllScreens;
            if (screens.Length == 0) return;
            int idx = Math.Clamp(_monitorIndex, 0, screens.Length - 1);
            var b = screens[idx].Bounds;

            double zoom = Math.Clamp(_settings.EagleEyeZoom, 1.2, 5.0);
            int dstSize = Math.Clamp(_settings.EagleEyeSizePx, 120, 420);
            int srcSize = Math.Max(24, (int)Math.Round(dstSize / zoom));

            int srcX = b.Left + (b.Width / 2) - (srcSize / 2);
            int srcY = b.Top + (b.Height / 2) - (srcSize / 2);

            using var srcBmp = new Bitmap(srcSize, srcSize, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(srcBmp))
            {
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.CopyFromScreen(srcX, srcY, 0, 0, new System.Drawing.Size(srcSize, srcSize), CopyPixelOperation.SourceCopy);
            }

            if (_wb == null || _wb.PixelWidth != srcSize || _wb.PixelHeight != srcSize)
            {
                _wb = new WriteableBitmap(srcSize, srcSize, 96, 96, PixelFormats.Pbgra32, null);
                _scopeImage.Source = _wb;
            }

            var data = srcBmp.LockBits(
                new System.Drawing.Rectangle(0, 0, srcSize, srcSize),
                ImageLockMode.ReadOnly,
                System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            try
            {
                _wb.WritePixels(new Int32Rect(0, 0, srcSize, srcSize), data.Scan0, data.Stride * srcSize, data.Stride);
            }
            finally
            {
                srcBmp.UnlockBits(data);
            }
        }
        catch
        {
            // Ignore transient desktop lock / UAC frames
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        OverlayWin32Helper.ExternalForegroundWindowChanged -= OnExternalForegroundChanged;
        _captureTimer.Stop();
        base.OnClosed(e);
    }
}
