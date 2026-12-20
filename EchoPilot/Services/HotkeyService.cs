using System.Runtime.InteropServices;
using System.Windows.Interop;
using WPF_MES.Shared;

namespace EchoPilot.Services;

/// <summary>
/// 全局热键服务：用 Win32 RegisterHotKey 注册，通过 WPF 窗口消息循环接收。
/// </summary>
public sealed class HotkeyService : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint uCode, uint uMapType);

    private const int WM_HOTKEY = 0x0312;
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_WIN = 0x0008;
    private const uint MAPVK_VK_TO_VSC = 0;

    private readonly Dictionary<int, Action> _actions = new();
    private HwndSource? _source;
    private IntPtr _hwnd;
    private int _nextId = 1;

    public event Action? ToggleCaptureRequested;
    public event Action? SwitchSourceRequested;

    public void Initialize(IntPtr hwnd)
    {
        _hwnd = hwnd;
        _source = HwndSource.FromHwnd(hwnd);
        _source?.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (_actions.TryGetValue(id, out var action))
            {
                action();
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    /// <summary>注册一个热键，返回 ID；失败抛异常（通常是被占用）。</summary>
    public int Register(string combo, Action onPressed)
    {
        if (!TryParse(combo, out uint modifiers, out uint vk))
            throw new ArgumentException($"热键格式无效: {combo}（示例 Ctrl+Alt+Space）");

        int id = _nextId++;
        if (_hwnd == IntPtr.Zero)
            throw new InvalidOperationException("热键服务尚未初始化窗口句柄。");

        if (!RegisterHotKey(_hwnd, id, modifiers, vk))
        {
            int err = Marshal.GetLastWin32Error();
            throw new InvalidOperationException($"注册热键 {combo} 失败（错误码 {err}，可能已被其他程序占用）。");
        }
        _actions[id] = onPressed;
        Logger.Info($"[Hotkey] 已注册 {combo}");
        return id;
    }

    public void UnregisterAll()
    {
        foreach (var id in _actions.Keys)
        {
            try { UnregisterHotKey(_hwnd, id); } catch { }
        }
        _actions.Clear();
    }

    /// <summary>安全地重新注册两个热键：先全部注销，再注册；失败时恢复旧组合。</summary>
    public bool ReRegister(string toggleCombo, string switchCombo, out string? error)
    {
        error = null;
        UnregisterAll();
        try
        {
            _toggleId = Register(toggleCombo, () => ToggleCaptureRequested?.Invoke());
            _switchId = Register(switchCombo, () => SwitchSourceRequested?.Invoke());
            _oldToggleCombo = toggleCombo;
            _oldSwitchCombo = switchCombo;
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            // 尝试恢复旧热键
            try
            {
                _actions.Clear();
                if (!string.IsNullOrWhiteSpace(_oldToggleCombo))
                    _toggleId = Register(_oldToggleCombo, () => ToggleCaptureRequested?.Invoke());
                if (!string.IsNullOrWhiteSpace(_oldSwitchCombo))
                    _switchId = Register(_oldSwitchCombo, () => SwitchSourceRequested?.Invoke());
            }
            catch { }
            return false;
        }
    }

    private int _toggleId;
    private int _switchId;
    private string _oldToggleCombo = string.Empty;
    private string _oldSwitchCombo = string.Empty;

    public void RegisterDefaults(string toggleCombo, string switchCombo)
    {
        _oldToggleCombo = toggleCombo;
        _oldSwitchCombo = switchCombo;
        _toggleId = Register(toggleCombo, () => ToggleCaptureRequested?.Invoke());
        _switchId = Register(switchCombo, () => SwitchSourceRequested?.Invoke());
    }

    public static bool TryParse(string combo, out uint modifiers, out uint vk)
    {
        modifiers = 0;
        vk = 0;
        if (string.IsNullOrWhiteSpace(combo)) return false;

        var parts = combo.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;

        string keyPart = parts[^1];
        for (int i = 0; i < parts.Length - 1; i++)
        {
            modifiers |= parts[i].ToLowerInvariant() switch
            {
                "ctrl" or "control" => MOD_CONTROL,
                "alt" => MOD_ALT,
                "shift" => MOD_SHIFT,
                "win" or "meta" => MOD_WIN,
                _ => 0,
            };
        }

        vk = ResolveVirtualKey(keyPart);
        return vk != 0;
    }

    private static uint ResolveVirtualKey(string key)
    {
        key = key.Trim().ToUpperInvariant();
        if (key.Length == 1 && char.IsLetterOrDigit(key[0]))
            return (uint)key[0]; // A-Z, 0-9

        return key switch
        {
            "SPACE" or "SPACEBAR" => 0x20,
            "ENTER" => 0x0D,
            "ESC" or "ESCAPE" => 0x1B,
            "TAB" => 0x09,
            "BACKSPACE" => 0x08,
            "INSERT" => 0x2D,
            "DELETE" or "DEL" => 0x2E,
            "HOME" => 0x24,
            "END" => 0x23,
            "PAGEUP" => 0x21,
            "PAGEDOWN" => 0x22,
            "UP" => 0x26,
            "DOWN" => 0x28,
            "LEFT" => 0x25,
            "RIGHT" => 0x27,
            "F1" => 0x70, "F2" => 0x71, "F3" => 0x72, "F4" => 0x73,
            "F5" => 0x74, "F6" => 0x75, "F7" => 0x76, "F8" => 0x77,
            "F9" => 0x78, "F10" => 0x79, "F11" => 0x7A, "F12" => 0x7B,
            _ => 0,
        };
    }

    public void Dispose()
    {
        UnregisterAll();
        if (_source is not null)
        {
            _source.RemoveHook(WndProc);
            _source = null;
        }
    }
}
