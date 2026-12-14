using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using GigabyteG25F2Hub.Models;
using Color = System.Windows.Media.Color;
using FontFamily = System.Windows.Media.FontFamily;
using Orientation = System.Windows.Controls.Orientation;
using Rectangle = System.Windows.Shapes.Rectangle;

namespace GigabyteG25F2Hub.Overlay;

/// <summary>
/// Click-Through Gigabyte Game Assist & System Dashboard HUD Overlay:
/// - Refresh Rate Tracker (e.g. 200 Hz)
/// - Gaming Timer (Countdown / Count-Up objective & Spike timer)
/// - Gaming Counter (Kills / Rounds / Streaks)
/// - System Dashboard (Real-time CPU %, RAM GB/%, Clock, Display Mode)
/// - Multi-Monitor Bezel Alignment Marks
/// </summary>
public class TacticalHudOverlayWindow : Window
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

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint dwAffinity);

    // Lightweight zero-allocation Win32 CPU & RAM telemetry
    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME
    {
        public uint dwLowDateTime;
        public uint dwHighDateTime;
        public ulong ToUInt64() => ((ulong)dwHighDateTime << 32) | dwLowDateTime;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private class MEMORYSTATUSEX
    {
        public uint dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>();
        public uint dwMemoryLoad;
        public ulong ullTotalPhys;
        public ulong ullAvailPhys;
        public ulong ullTotalPageFile;
        public ulong ullAvailPageFile;
        public ulong ullTotalVirtual;
        public ulong ullAvailVirtual;
        public ulong ullAvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemTimes(out FILETIME lpIdleTime, out FILETIME lpKernelTime, out FILETIME lpUserTime);

    [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

    private readonly Grid _rootGrid;
    private readonly Border _hudCard;
    private readonly TextBlock _txtHzBadge;
    private readonly TextBlock _txtTimer;
    private readonly TextBlock _txtCounter;
    private readonly StackPanel _dashboardPanel;
    private readonly TextBlock _txtCpu;
    private readonly TextBlock _txtRam;
    private readonly TextBlock _txtClock;
    private readonly Canvas _alignmentCanvas;

    private readonly DispatcherTimer _tickTimer;
    private readonly DispatcherTimer _zOrderWatchdog;
    private TacticalHudSettings _settings = new();
    private int _monitorIndex = 0;
    private int _currentMonitorHz = 200;
    private string _currentResText = "1920x1080";
    private IntPtr _hwnd = IntPtr.Zero;

    // Timer state
    private bool _timerRunning = false;
    private int _timerElapsedSec = 0;
    private int _timerRemainingSec = 45;

    // CPU sampling state
    private ulong _prevIdle = 0;
    private ulong _prevTotal = 0;
    private double _lastCpuPercent = 0;

    public bool IsTimerRunning => _timerRunning;
    public event Action? TimerStateChanged;

    public TacticalHudOverlayWindow()
    {
        Title = "G25F2 Tactical HUD";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        IsHitTestVisible = false;
        Focusable = false;

        _rootGrid = new Grid { Background = System.Windows.Media.Brushes.Transparent };
        _alignmentCanvas = new Canvas { Background = System.Windows.Media.Brushes.Transparent, Visibility = Visibility.Collapsed };
        _rootGrid.Children.Add(_alignmentCanvas);

        var cardStack = new StackPanel { Orientation = Orientation.Vertical };

        _txtHzBadge = CreateHudText("200 Hz", 18, FontWeights.Bold, Color.FromRgb(255, 107, 0));
        _txtTimer = CreateHudText("TIMER  00:45", 15, FontWeights.SemiBold, Color.FromRgb(0, 229, 255));
        _txtCounter = CreateHudText("KILLS  0", 15, FontWeights.SemiBold, Color.FromRgb(240, 244, 248));

        _dashboardPanel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 4, 0, 0) };
        _txtCpu = CreateHudText("CPU   12%", 12.5, FontWeights.Medium, Color.FromRgb(16, 185, 129));
        _txtRam = CreateHudText("RAM   7.4 / 16.0 GB (46%)", 12.5, FontWeights.Medium, Color.FromRgb(154, 166, 184));
        _txtClock = CreateHudText("TIME  19:30:00", 12, FontWeights.Normal, Color.FromRgb(154, 166, 184));
        _dashboardPanel.Children.Add(_txtCpu);
        _dashboardPanel.Children.Add(_txtRam);
        _dashboardPanel.Children.Add(_txtClock);

        cardStack.Children.Add(_txtHzBadge);
        cardStack.Children.Add(_txtTimer);
        cardStack.Children.Add(_txtCounter);
        cardStack.Children.Add(_dashboardPanel);

        _hudCard = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(215, 11, 14, 19)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(180, 255, 107, 0)),
            BorderThickness = new Thickness(2, 0, 0, 0),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(12, 8, 14, 8),
            Margin = new Thickness(18),
            HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Child = cardStack
        };

        _rootGrid.Children.Add(_hudCard);
        Content = _rootGrid;

        SourceInitialized += OnSourceInitialized;
        SizeChanged += (_, _) => DrawAlignmentMarks();

        _tickTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _tickTimer.Tick += OnSecondTick;
        _tickTimer.Start();

        _zOrderWatchdog = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _zOrderWatchdog.Tick += (_, _) =>
        {
            if (IsVisible && _hwnd != IntPtr.Zero)
                OverlayWin32Helper.EnsureTopOfZOrder(_hwnd);
        };
        _zOrderWatchdog.Start();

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

    private static TextBlock CreateHudText(string text, double size, FontWeight weight, Color color)
    {
        return new TextBlock
        {
            Text = text,
            FontFamily = new FontFamily("Consolas"),
            FontSize = size,
            FontWeight = weight,
            Foreground = new SolidColorBrush(color),
            Margin = new Thickness(0, 2, 0, 2)
        };
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwnd = new WindowInteropHelper(this).Handle;
        OverlayWin32Helper.ApplyOverlayExtendedStyles(_hwnd);
        try { SetWindowDisplayAffinity(_hwnd, WDA_EXCLUDEFROMCAPTURE); } catch { }
        RepositionToMonitor();
    }

    public void ApplySettings(TacticalHudSettings settings, int monitorIndex, int monitorHz, string resText)
    {
        _settings = settings;
        _monitorIndex = monitorIndex;
        _currentMonitorHz = monitorHz > 0 ? monitorHz : 60;
        _currentResText = resText;

        if (!_timerRunning)
        {
            _timerRemainingSec = Math.Max(5, settings.TimerCountdownSeconds);
        }

        bool anyVisible = settings.ShowRefreshRate ||
                          settings.ShowTimer ||
                          settings.ShowCounter ||
                          settings.ShowDashboard ||
                          settings.ShowAlignmentGrid;

        if (!anyVisible)
        {
            if (IsVisible) Hide();
            return;
        }

        if (!IsVisible) Show();
        RepositionToMonitor();
        RefreshHudVisuals();
    }

    public void ToggleTimerStartPause()
    {
        _timerRunning = !_timerRunning;
        RefreshHudVisuals();
        TimerStateChanged?.Invoke();
    }

    public void ResetTimer()
    {
        _timerRunning = false;
        _timerElapsedSec = 0;
        _timerRemainingSec = Math.Max(5, _settings.TimerCountdownSeconds);
        RefreshHudVisuals();
        TimerStateChanged?.Invoke();
    }

    private void OnSecondTick(object? sender, EventArgs e)
    {
        if (!IsVisible) return;

        if (_timerRunning && _settings.ShowTimer)
        {
            if (_settings.TimerIsCountdown)
            {
                if (_timerRemainingSec > 0)
                    _timerRemainingSec--;
                else
                    _timerRunning = false;
            }
            else
            {
                _timerElapsedSec++;
            }
        }

        SampleCpuUsage();
        RefreshHudVisuals();
    }

    private void SampleCpuUsage()
    {
        if (!GetSystemTimes(out var idleFt, out var kernelFt, out var userFt)) return;
        ulong idle = idleFt.ToUInt64();
        ulong total = kernelFt.ToUInt64() + userFt.ToUInt64();

        if (_prevTotal != 0 && total > _prevTotal)
        {
            ulong totalDiff = total - _prevTotal;
            ulong idleDiff = idle - _prevIdle;
            double busy = 1.0 - ((double)idleDiff / totalDiff);
            _lastCpuPercent = Math.Clamp(busy * 100.0, 0.0, 100.0);
        }

        _prevIdle = idle;
        _prevTotal = total;
    }

    public (double CpuPercent, double RamUsedGb, double RamTotalGb, uint RamLoadPct) QueryLiveSystemMetrics()
    {
        SampleCpuUsage();
        var mem = new MEMORYSTATUSEX();
        if (GlobalMemoryStatusEx(mem))
        {
            double totalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
            double usedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / (1024.0 * 1024.0 * 1024.0);
            return (_lastCpuPercent, usedGb, totalGb, mem.dwMemoryLoad);
        }
        return (_lastCpuPercent, 0, 0, 0);
    }

    private void RefreshHudVisuals()
    {
        bool showCard = _settings.ShowRefreshRate || _settings.ShowTimer || _settings.ShowCounter || _settings.ShowDashboard;
        _hudCard.Visibility = showCard ? Visibility.Visible : Visibility.Collapsed;
        _hudCard.Opacity = Math.Clamp(_settings.HudOpacity, 0.25, 1.0);

        (_hudCard.HorizontalAlignment, _hudCard.VerticalAlignment) = _settings.HudCorner switch
        {
            1 => (System.Windows.HorizontalAlignment.Right, VerticalAlignment.Top),
            2 => (System.Windows.HorizontalAlignment.Left, VerticalAlignment.Bottom),
            3 => (System.Windows.HorizontalAlignment.Right, VerticalAlignment.Bottom),
            _ => (System.Windows.HorizontalAlignment.Left, VerticalAlignment.Top)
        };

        _txtHzBadge.Visibility = _settings.ShowRefreshRate ? Visibility.Visible : Visibility.Collapsed;
        _txtHzBadge.Text = $"{_currentMonitorHz} Hz  [{_currentResText}]";

        _txtTimer.Visibility = _settings.ShowTimer ? Visibility.Visible : Visibility.Collapsed;
        int sec = _settings.TimerIsCountdown ? _timerRemainingSec : _timerElapsedSec;
        string stateTag = _timerRunning ? "●" : "❚❚";
        _txtTimer.Text = $"TIMER {stateTag}  {sec / 60:00}:{sec % 60:00}";
        _txtTimer.Foreground = (_settings.TimerIsCountdown && sec <= 10)
            ? new SolidColorBrush(Color.FromRgb(248, 113, 113))
            : new SolidColorBrush(Color.FromRgb(0, 229, 255));

        _txtCounter.Visibility = _settings.ShowCounter ? Visibility.Visible : Visibility.Collapsed;
        string lbl = string.IsNullOrWhiteSpace(_settings.CounterLabel) ? "COUNT" : _settings.CounterLabel.Trim().ToUpperInvariant();
        _txtCounter.Text = $"{lbl}   {_settings.CounterValue}";

        _dashboardPanel.Visibility = _settings.ShowDashboard ? Visibility.Visible : Visibility.Collapsed;
        if (_settings.ShowDashboard)
        {
            _txtCpu.Visibility = _settings.DashShowCpu ? Visibility.Visible : Visibility.Collapsed;
            _txtCpu.Text = $"CPU    {_lastCpuPercent:0.0}%";

            _txtRam.Visibility = _settings.DashShowRam ? Visibility.Visible : Visibility.Collapsed;
            var mem = new MEMORYSTATUSEX();
            if (GlobalMemoryStatusEx(mem))
            {
                double totalGb = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                double usedGb = (mem.ullTotalPhys - mem.ullAvailPhys) / (1024.0 * 1024.0 * 1024.0);
                _txtRam.Text = $"RAM    {usedGb:0.0} / {totalGb:0.0} GB ({mem.dwMemoryLoad}%)";
            }

            _txtClock.Visibility = _settings.DashShowClock ? Visibility.Visible : Visibility.Collapsed;
            _txtClock.Text = $"CLOCK  {DateTime.Now:HH:mm:ss}";
        }

        _alignmentCanvas.Visibility = _settings.ShowAlignmentGrid ? Visibility.Visible : Visibility.Collapsed;
        if (_settings.ShowAlignmentGrid)
        {
            DrawAlignmentMarks();
        }
    }

    private void DrawAlignmentMarks()
    {
        _alignmentCanvas.Children.Clear();
        if (!_settings.ShowAlignmentGrid) return;

        double w = ActualWidth > 10 ? ActualWidth : Width;
        double h = ActualHeight > 10 ? ActualHeight : Height;
        var markBrush = new SolidColorBrush(Color.FromRgb(255, 107, 0));
        markBrush.Freeze();

        double[] ratios = { 0.25, 0.50, 0.75 };
        foreach (double r in ratios)
        {
            // Left & Right edge alignment ticks (for side-by-side dual/triple monitors)
            double y = Math.Round(h * r);
            AddTick(0, y - 1, 32, 3, markBrush);
            AddTick(w - 32, y - 1, 32, 3, markBrush);

            // Top & Bottom edge alignment ticks (for stacked monitors)
            double x = Math.Round(w * r);
            AddTick(x - 1, 0, 3, 32, markBrush);
            AddTick(x - 1, h - 32, 3, 32, markBrush);
        }
    }

    private void AddTick(double x, double y, double w, double h, System.Windows.Media.Brush brush)
    {
        var rect = new Rectangle { Width = w, Height = h, Fill = brush };
        Canvas.SetLeft(rect, x);
        Canvas.SetTop(rect, y);
        _alignmentCanvas.Children.Add(rect);
    }

    private void RepositionToMonitor()
    {
        if (_hwnd == IntPtr.Zero) return;
        var screens = System.Windows.Forms.Screen.AllScreens;
        if (screens.Length == 0) return;

        int idx = Math.Clamp(_monitorIndex, 0, screens.Length - 1);
        var b = screens[idx].Bounds;

        SetWindowPos(_hwnd, HWND_TOPMOST, b.Left, b.Top, b.Width, b.Height,
            SWP_NOACTIVATE | (IsVisible ? SWP_SHOWWINDOW : 0));
    }

    protected override void OnClosed(EventArgs e)
    {
        OverlayWin32Helper.ExternalForegroundWindowChanged -= OnExternalForegroundChanged;
        _zOrderWatchdog.Stop();
        _tickTimer.Stop();
        base.OnClosed(e);
    }
}
