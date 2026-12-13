using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace GigabyteG25F2Hub.Services;

public sealed class GlobalHotkeyService : IDisposable
{
    private const int WM_HOTKEY = 0x0312;

    public const uint MOD_ALT = 0x0001;
    public const uint MOD_NOREPEAT = 0x4000;

    public const uint VK_F6 = 0x75;
    public const uint VK_F7 = 0x76;
    public const uint VK_F8 = 0x77;
    public const uint VK_F9 = 0x78;
    public const uint VK_F10 = 0x79;
    public const uint VK_Z = 0x5A;

    public const int HOTKEY_TOGGLE_OVERLAY = 9001;
    public const int HOTKEY_NEXT_PRESET = 9002;
    public const int HOTKEY_TOGGLE_HUB = 9003;
    public const int HOTKEY_TIMER_TOGGLE = 9004;
    public const int HOTKEY_COUNTER_INC = 9005;
    public const int HOTKEY_EAGLE_EYE = 9006;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    private IntPtr _hwnd;
    private HwndSource? _source;

    public event Action? ToggleOverlayRequested;
    public event Action? NextPresetRequested;
    public event Action? ToggleHubRequested;
    public event Action? TimerToggleRequested;
    public event Action? CounterIncrementRequested;
    public event Action? EagleEyeToggleRequested;

    public void Attach(Window window)
    {
        _hwnd = new WindowInteropHelper(window).Handle;
        _source = HwndSource.FromHwnd(_hwnd);
        _source?.AddHook(HwndHook);

        TryBind(HOTKEY_TIMER_TOGGLE, VK_F6);
        TryBind(HOTKEY_COUNTER_INC, VK_F7);
        TryBind(HOTKEY_TOGGLE_OVERLAY, VK_F8);
        TryBind(HOTKEY_NEXT_PRESET, VK_F9);
        TryBind(HOTKEY_TOGGLE_HUB, VK_F10);

        RegisterHotKey(_hwnd, HOTKEY_EAGLE_EYE, MOD_ALT | MOD_NOREPEAT, VK_Z);
    }

    private void TryBind(int id, uint vk)
    {
        if (!RegisterHotKey(_hwnd, id, MOD_NOREPEAT, vk))
        {
            RegisterHotKey(_hwnd, id, MOD_ALT | MOD_NOREPEAT, vk);
        }
    }

    private IntPtr HwndHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            switch (id)
            {
                case HOTKEY_TOGGLE_OVERLAY:
                    ToggleOverlayRequested?.Invoke();
                    handled = true;
                    break;
                case HOTKEY_NEXT_PRESET:
                    NextPresetRequested?.Invoke();
                    handled = true;
                    break;
                case HOTKEY_TOGGLE_HUB:
                    ToggleHubRequested?.Invoke();
                    handled = true;
                    break;
                case HOTKEY_TIMER_TOGGLE:
                    TimerToggleRequested?.Invoke();
                    handled = true;
                    break;
                case HOTKEY_COUNTER_INC:
                    CounterIncrementRequested?.Invoke();
                    handled = true;
                    break;
                case HOTKEY_EAGLE_EYE:
                    EagleEyeToggleRequested?.Invoke();
                    handled = true;
                    break;
            }
        }
        return IntPtr.Zero;
    }

    public void Dispose()
    {
        if (_hwnd != IntPtr.Zero)
        {
            UnregisterHotKey(_hwnd, HOTKEY_TOGGLE_OVERLAY);
            UnregisterHotKey(_hwnd, HOTKEY_NEXT_PRESET);
            UnregisterHotKey(_hwnd, HOTKEY_TOGGLE_HUB);
            UnregisterHotKey(_hwnd, HOTKEY_TIMER_TOGGLE);
            UnregisterHotKey(_hwnd, HOTKEY_COUNTER_INC);
            UnregisterHotKey(_hwnd, HOTKEY_EAGLE_EYE);
        }
        _source?.RemoveHook(HwndHook);
    }
}
