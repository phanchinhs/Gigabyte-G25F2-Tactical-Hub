using System.Runtime.InteropServices;

namespace GigabyteG25F2Hub.Overlay;

/// <summary>
/// Shared Win32 Z-Order & Click-Through Topmost Enforcer for gaming overlays.
/// Ensures overlays stay strictly above Borderless / Windowed Fullscreen DirectX games (like VALORANT)
/// using explicit WS_EX_TOPMOST styles, GW_HWNDPREV burial detection, and passive EVENT_SYSTEM_FOREGROUND notifications.
/// </summary>
public static class OverlayWin32Helper
{
    public const int GWL_EXSTYLE = -20;
    public const int WS_EX_TOPMOST = 0x00000008;
    public const int WS_EX_TRANSPARENT = 0x00000020;
    public const int WS_EX_TOOLWINDOW = 0x00000080;
    public const int WS_EX_LAYERED = 0x00080000;
    public const int WS_EX_NOACTIVATE = 0x08000000;

    public static readonly IntPtr HWND_TOPMOST = new(-1);
    public static readonly IntPtr HWND_NOTOPMOST = new(-2);

    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_SHOWWINDOW = 0x0040;
    public const uint SWP_ASYNCWINDOWPOS = 0x4000;

    private const uint GW_HWNDPREV = 3;
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

    [DllImport("user32.dll", SetLastError = true)]
    public static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern int SetWindowLong(IntPtr hwnd, int index, int newStyle);

    [DllImport("user32.dll", SetLastError = true)]
    public static extern bool SetWindowPos(
        IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    private delegate void WinEventDelegate(
        IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(
        uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc,
        uint idProcess, uint idThread, uint dwFlags);

    [DllImport("user32.dll")]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    private static readonly uint CurrentPid = (uint)Environment.ProcessId;
    private static IntPtr _fgHook = IntPtr.Zero;
    private static WinEventDelegate? _pinnedProc;

    public static event Action? ExternalForegroundWindowChanged;

    public static void StartForegroundListener()
    {
        if (_fgHook != IntPtr.Zero) return;
        _pinnedProc = OnWinEvent;
        _fgHook = SetWinEventHook(
            EVENT_SYSTEM_FOREGROUND,
            EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero,
            _pinnedProc,
            0,
            0,
            WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
    }

    public static void StopForegroundListener()
    {
        if (_fgHook != IntPtr.Zero)
        {
            UnhookWinEvent(_fgHook);
            _fgHook = IntPtr.Zero;
        }
    }

    private static void OnWinEvent(
        IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
    {
        ExternalForegroundWindowChanged?.Invoke();
    }

    public static void ApplyOverlayExtendedStyles(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return;
        int exStyle = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE,
            exStyle | WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
    }

    /// <summary>
    /// Checks if any external window (such as a borderless fullscreen DirectX game) has climbed above
    /// this overlay in the Windows Z-order; if so, re-promotes the overlay to absolute top of HWND_TOPMOST.
    /// </summary>
    public static void EnsureTopOfZOrder(IntPtr hwnd, bool forceCycle = false)
    {
        if (hwnd == IntPtr.Zero) return;

        bool buriedByExternal = forceCycle;
        if (!buriedByExternal)
        {
            IntPtr cursor = GetWindow(hwnd, GW_HWNDPREV);
            int safety = 0;
            while (cursor != IntPtr.Zero && safety++ < 24)
            {
                GetWindowThreadProcessId(cursor, out uint pid);
                if (pid != 0 && pid != CurrentPid)
                {
                    buriedByExternal = true;
                    break;
                }
                cursor = GetWindow(cursor, GW_HWNDPREV);
            }
        }

        if (!buriedByExternal) return;

        // Re-assert extended styles in case DWM stripped WS_EX_TOPMOST during fullscreen mode switch
        ApplyOverlayExtendedStyles(hwnd);

        // Cycle NOTOPMOST -> TOPMOST so Windows DWM moves this HWND ahead of newly-focused topmost game windows
        SetWindowPos(hwnd, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
        SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }
}
