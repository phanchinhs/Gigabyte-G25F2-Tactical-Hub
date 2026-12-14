using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace GigabyteG25F2Hub.Services;

/// <summary>
/// Dual-Engine Global Hotkey Service:
/// 1) Standard Win32 RegisterHotKey (WM_HOTKEY) for zero-overhead desktop use.
/// 2) Passive 35ms GetAsyncKeyState rising-edge poller (with 300ms deduplication cooldown)
///    so hotkeys still respond inside DirectX / RawInput games like VALORANT without using SetWindowsHookEx hooks.
/// </summary>
public sealed class GlobalHotkeyService : IDisposable
{
    private const int WM_HOTKEY = 0x0312;

    public const uint MOD_ALT = 0x0001;
    public const uint MOD_NOREPEAT = 0x4000;

    public const int VK_MENU = 0x12; // Alt key
    public const int VK_F6 = 0x75;
    public const int VK_F7 = 0x76;
    public const int VK_F8 = 0x77;
    public const int VK_F9 = 0x78;
    public const int VK_F10 = 0x79;
    public const int VK_Z = 0x5A;
    public const int VK_R = 0x52;

    public const int HOTKEY_TOGGLE_OVERLAY = 9001;
    public const int HOTKEY_NEXT_PRESET = 9002;
    public const int HOTKEY_TOGGLE_HUB = 9003;
    public const int HOTKEY_TIMER_TOGGLE = 9004;
    public const int HOTKEY_COUNTER_INC = 9005;
    public const int HOTKEY_EAGLE_EYE = 9006;
    public const int HOTKEY_RESOLUTION_TOGGLE = 9007;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private IntPtr _hwnd;
    private HwndSource? _source;
    private readonly DispatcherTimer _pollTimer;
    private readonly Dictionary<int, bool> _wasDown = new();
    private readonly Dictionary<int, long> _lastFiredTick = new();

    public event Action? ToggleOverlayRequested;
    public event Action? NextPresetRequested;
    public event Action? ToggleHubRequested;
    public event Action? TimerToggleRequested;
    public event Action? CounterIncrementRequested;
    public event Action? EagleEyeToggleRequested;
    public event Action? ResolutionToggleRequested;

    public GlobalHotkeyService()
    {
        _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
        _pollTimer.Tick += OnPollKeysTick;
    }

    public void Attach(Window window)
    {
        _hwnd = new WindowInteropHelper(window).Handle;
        _source = HwndSource.FromHwnd(_hwnd);
        _source?.AddHook(HwndHook);

        TryBind(HOTKEY_TIMER_TOGGLE, (uint)VK_F6);
        TryBind(HOTKEY_COUNTER_INC, (uint)VK_F7);
        TryBind(HOTKEY_TOGGLE_OVERLAY, (uint)VK_F8);
        TryBind(HOTKEY_NEXT_PRESET, (uint)VK_F9);
        TryBind(HOTKEY_TOGGLE_HUB, (uint)VK_F10);
        RegisterHotKey(_hwnd, HOTKEY_EAGLE_EYE, MOD_ALT | MOD_NOREPEAT, (uint)VK_Z);
        RegisterHotKey(_hwnd, HOTKEY_RESOLUTION_TOGGLE, MOD_ALT | MOD_NOREPEAT, (uint)VK_R);

        _pollTimer.Start();
    }

    private void TryBind(int id, uint vk)
    {
        if (!RegisterHotKey(_hwnd, id, MOD_NOREPEAT, vk))
        {
            RegisterHotKey(_hwnd, id, MOD_ALT | MOD_NOREPEAT, vk);
        }
    }

    private void OnPollKeysTick(object? sender, EventArgs e)
    {
        CheckPollKey(VK_F6, requireAlt: false, HOTKEY_TIMER_TOGGLE);
        CheckPollKey(VK_F7, requireAlt: false, HOTKEY_COUNTER_INC);
        CheckPollKey(VK_F8, requireAlt: false, HOTKEY_TOGGLE_OVERLAY);
        CheckPollKey(VK_F9, requireAlt: false, HOTKEY_NEXT_PRESET);
        CheckPollKey(VK_F10, requireAlt: false, HOTKEY_TOGGLE_HUB);
        CheckPollKey(VK_Z, requireAlt: true, HOTKEY_EAGLE_EYE);
        CheckPollKey(VK_R, requireAlt: true, HOTKEY_RESOLUTION_TOGGLE);
    }

    private void CheckPollKey(int vk, bool requireAlt, int hotkeyId)
    {
        bool isDown = (GetAsyncKeyState(vk) & 0x8000) != 0;
        if (requireAlt && ((GetAsyncKeyState(VK_MENU) & 0x8000) == 0))
        {
            isDown = false;
        }

        _wasDown.TryGetValue(hotkeyId, out bool prevDown);
        _wasDown[hotkeyId] = isDown;

        if (isDown && !prevDown)
        {
            FireHotkeyDeduplicated(hotkeyId);
        }
    }

    private IntPtr HwndHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            FireHotkeyDeduplicated(wParam.ToInt32());
            handled = true;
        }
        return IntPtr.Zero;
    }

    private void FireHotkeyDeduplicated(int id)
    {
        long now = Environment.TickCount64;
        if (_lastFiredTick.TryGetValue(id, out long prev) && (now - prev) < 300)
        {
            return; // Already fired via either WM_HOTKEY or GetAsyncKeyState within 300ms
        }
        _lastFiredTick[id] = now;

        switch (id)
        {
            case HOTKEY_TOGGLE_OVERLAY: ToggleOverlayRequested?.Invoke(); break;
            case HOTKEY_NEXT_PRESET: NextPresetRequested?.Invoke(); break;
            case HOTKEY_TOGGLE_HUB: ToggleHubRequested?.Invoke(); break;
            case HOTKEY_TIMER_TOGGLE: TimerToggleRequested?.Invoke(); break;
            case HOTKEY_COUNTER_INC: CounterIncrementRequested?.Invoke(); break;
            case HOTKEY_EAGLE_EYE: EagleEyeToggleRequested?.Invoke(); break;
            case HOTKEY_RESOLUTION_TOGGLE: ResolutionToggleRequested?.Invoke(); break;
        }
    }

    public void Dispose()
    {
        _pollTimer.Stop();
        if (_hwnd != IntPtr.Zero)
        {
            UnregisterHotKey(_hwnd, HOTKEY_TOGGLE_OVERLAY);
            UnregisterHotKey(_hwnd, HOTKEY_NEXT_PRESET);
            UnregisterHotKey(_hwnd, HOTKEY_TOGGLE_HUB);
            UnregisterHotKey(_hwnd, HOTKEY_TIMER_TOGGLE);
            UnregisterHotKey(_hwnd, HOTKEY_COUNTER_INC);
            UnregisterHotKey(_hwnd, HOTKEY_EAGLE_EYE);
            UnregisterHotKey(_hwnd, HOTKEY_RESOLUTION_TOGGLE);
        }
        _source?.RemoveHook(HwndHook);
    }
}
