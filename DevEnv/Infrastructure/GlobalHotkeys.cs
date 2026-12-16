using System.Runtime.InteropServices;
using DevEnv.Core.Input;

namespace DevEnv.Host.Infrastructure;

/// <summary>
/// 全局热键：显示窗口 / 熔岩剪贴板 / 熔岩翻译。组合键来自 data.json，可在「设置 → 快捷键」修改。
/// 纯 P/Invoke，与 UI 框架无关；WPF 下由 <c>HwndSource.AddHook</c> 接管 <c>WM_HOTKEY</c>。
/// </summary>
internal sealed class GlobalHotkeys : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const int IdShowWindow = 0xD0B0;
    private const int IdClipboard = 0x4C42;
    private const int IdTranslator = 0x4C43;
    private const int IdAiChat = 0x4C44;

    private const int WhKeyboardLl = 13;
    private const int WmKeyDown = 0x0100;
    private const int WmKeyUp = 0x0101;
    private const int WmSysKeyDown = 0x0104;
    private const int WmSysKeyUp = 0x0105;
    private const uint LlkhfInjected = 0x10;
    private const int VkLeftWin = 0x5B;
    private const int VkRightWin = 0x5C;

    /// <summary>仅自检使用：允许 SendInput / keybd_event 注入的按键进入钩子热键。</summary>
    private static readonly bool AllowInjectedHotkeys = string.Equals(
        Environment.GetEnvironmentVariable("DEVENV_ALLOW_INJECTED_HOTKEYS"),
        "1",
        StringComparison.Ordinal);

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    [StructLayout(LayoutKind.Sequential)]
    private struct KbdLlHookStruct
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    private IntPtr _hwnd;
    private string _showHotkey = "";
    private string _clipboardHotkey = "";
    private string _translatorHotkey = "";
    private string _aiChatHotkey = "";
    private bool _showOk;
    private bool _suspended;

    // AI 助手热键退回低级键盘钩子的状态（Win 修饰组合可能被系统占用，RegisterHotKey 会失败）
    private LowLevelKeyboardProc? _hookProc;
    private IntPtr _hookId;
    private HotkeyGesture _aiChatHookGesture;
    private bool _aiChatHookActive;
    private bool _aiChatHookEverInstalled;
    private bool _aiChatChordConsumed;
    private bool _suppressWinKeyUp;
    private bool _winDown;
    private long _lastHookEventTick;

    public event Action? ShowWindowPressed;
    public event Action? ClipboardPressed;
    public event Action? TranslatorPressed;
    public event Action? AiChatPressed;

    public GlobalHotkeys(IntPtr hwnd) => _hwnd = hwnd;

    public string ShowHotkey => _showHotkey;
    public string ClipboardHotkey => _clipboardHotkey;
    public string TranslatorHotkey => _translatorHotkey;
    public string AiChatHotkey => _aiChatHotkey;
    public bool ShowWindowRegistered => _showOk;
    public bool ClipboardRegistered { get; private set; }
    public bool TranslatorRegistered { get; private set; }
    public bool AiChatRegistered { get; private set; }

    /// <summary>窗口句柄重建后调用，把热键绑到新 hwnd。</summary>
    public void Rebind(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            return;
        UnregisterAll();
        _hwnd = hwnd;
    }

    public bool ApplyShowWindowHotkey(string? hotkey)
    {
        Unregister(IdShowWindow);
        _showHotkey = "";
        _showOk = false;
        if (_hwnd == IntPtr.Zero || _suspended || string.IsNullOrWhiteSpace(hotkey))
            return false;
        if (!HotkeyParser.TryParse(hotkey, out HotkeyGesture gesture)
            || !HotkeyValidator.Validate(gesture).IsValid)
        {
            return false;
        }

        // 不加 MOD_NOREPEAT：部分环境下会导致注册失败（沿用历史行为）
        _showOk = RegisterHotKey(_hwnd, IdShowWindow, (uint)gesture.Modifiers, (uint)gesture.VirtualKey);
        if (_showOk)
            _showHotkey = HotkeyParser.FormatCanonical(gesture);
        return _showOk;
    }

    /// <summary>全局唤起熔岩剪贴板。注册失败说明组合键已被其它程序占用或格式非法。</summary>
    public bool ApplyClipboardHotkey(string? hotkey)
    {
        Unregister(IdClipboard);
        _clipboardHotkey = "";
        ClipboardRegistered = false;
        if (_hwnd == IntPtr.Zero || _suspended || string.IsNullOrWhiteSpace(hotkey))
            return false;
        if (!HotkeyParser.TryParse(hotkey, out HotkeyGesture gesture)
            || !HotkeyValidator.Validate(gesture).IsValid)
        {
            return false;
        }

        ClipboardRegistered = RegisterHotKey(_hwnd, IdClipboard, (uint)gesture.Modifiers, (uint)gesture.VirtualKey);
        if (ClipboardRegistered)
            _clipboardHotkey = HotkeyParser.FormatCanonical(gesture);
        return ClipboardRegistered;
    }

    /// <summary>全局唤起熔岩翻译。注册失败说明组合键已被其它程序占用或格式非法。</summary>
    public bool ApplyTranslatorHotkey(string? hotkey)
    {
        Unregister(IdTranslator);
        _translatorHotkey = "";
        TranslatorRegistered = false;
        if (_hwnd == IntPtr.Zero || _suspended || string.IsNullOrWhiteSpace(hotkey))
            return false;
        if (!HotkeyParser.TryParse(hotkey, out HotkeyGesture gesture)
            || !HotkeyValidator.Validate(gesture).IsValid)
        {
            return false;
        }

        TranslatorRegistered = RegisterHotKey(_hwnd, IdTranslator, (uint)gesture.Modifiers, (uint)gesture.VirtualKey);
        if (TranslatorRegistered)
            _translatorHotkey = HotkeyParser.FormatCanonical(gesture);
        return TranslatorRegistered;
    }

    /// <summary>全局唤起 AI 助手。注册失败说明组合键已被其它程序占用或格式非法。</summary>
    public bool ApplyAiChatHotkey(string? hotkey)
    {
        Unregister(IdAiChat);
        UninstallAiChatHook();
        _aiChatHotkey = "";
        AiChatRegistered = false;
        if (_hwnd == IntPtr.Zero || _suspended || string.IsNullOrWhiteSpace(hotkey))
            return false;
        if (!HotkeyParser.TryParse(hotkey, out HotkeyGesture gesture)
            || !HotkeyValidator.Validate(gesture).IsValid)
        {
            return false;
        }

        AiChatRegistered = RegisterHotKey(_hwnd, IdAiChat, (uint)gesture.Modifiers, (uint)gesture.VirtualKey);
        if (!AiChatRegistered && gesture.Modifiers.HasFlag(HotkeyModifiers.Windows))
        {
            // Win 修饰的组合被系统占用时 RegisterHotKey 返回 1409，
            // 改由低级键盘钩子拦截，并吞掉随后的 Win 抬起避免弹出开始菜单。
            AiChatRegistered = InstallAiChatHook(gesture);
        }
        if (AiChatRegistered)
            _aiChatHotkey = HotkeyParser.FormatCanonical(gesture);
        return AiChatRegistered;
    }

    private bool InstallAiChatHook(HotkeyGesture gesture)
    {
        _hookProc ??= HookCallback;
        IntPtr hookId = SetWindowsHookEx(WhKeyboardLl, _hookProc, GetModuleHandle(null), 0);
        if (hookId == IntPtr.Zero)
            return false;

        // Win 键抬起会被吞掉，系统的异步按键状态可能停在按下；以钩子自己记录的抬起为准
        bool winDownNow = IsKeyDown(VkLeftWin) || IsKeyDown(VkRightWin);
        _winDown = _aiChatHookEverInstalled ? _winDown && winDownNow : winDownNow;
        _aiChatHookEverInstalled = true;
        _hookId = hookId;
        _aiChatHookGesture = gesture;
        _aiChatHookActive = true;
        _aiChatChordConsumed = false;
        _suppressWinKeyUp = false;
        return true;
    }

    /// <summary>
    /// 定时自检：Windows 在低级钩子回调超时（UI 线程被 WebView2 初始化等阻塞）时会静默卸载钩子，
    /// 且没有 API 能查询，只能周期性地重装恢复。
    /// </summary>
    public void ReinstallAiChatHook()
    {
        if (!_aiChatHookActive || _suspended)
            return;
        // 刚有按键（按住组合键、连续打字）时跳过，避免在按下与抬起之间换钩子
        if (Environment.TickCount64 - Volatile.Read(ref _lastHookEventTick) < 1000)
            return;
        UninstallAiChatHook();
        InstallAiChatHook(_aiChatHookGesture);
    }

    private void UninstallAiChatHook()
    {
        if (_hookId != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hookId);
            _hookId = IntPtr.Zero;
        }
        _aiChatHookActive = false;
        _aiChatChordConsumed = false;
        _suppressWinKeyUp = false;
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && lParam != IntPtr.Zero && _aiChatHookActive)
        {
            Volatile.Write(ref _lastHookEventTick, Environment.TickCount64);
            var data = Marshal.PtrToStructure<KbdLlHookStruct>(lParam);
            bool injected = (data.flags & LlkhfInjected) != 0;
            if (!injected || AllowInjectedHotkeys)
            {
                int msg = wParam.ToInt32();
                int vk = (int)data.vkCode;
                bool isDown = msg is WmKeyDown or WmSysKeyDown;
                bool isUp = msg is WmKeyUp or WmSysKeyUp;

                if (vk is VkLeftWin or VkRightWin)
                {
                    if (isDown)
                    {
                        _winDown = true;
                    }
                    else if (isUp)
                    {
                        _winDown = false;
                        // 组合键命中后吞掉 Win 抬起，否则系统会把 Win 单独抬起当成打开开始菜单
                        if (_suppressWinKeyUp)
                        {
                            _suppressWinKeyUp = false;
                            return (IntPtr)1;
                        }
                    }
                }

                if (vk == _aiChatHookGesture.VirtualKey)
                {
                    if (isDown)
                    {
                        if (!_aiChatChordConsumed && MatchesModifiers(_aiChatHookGesture.Modifiers))
                        {
                            _aiChatChordConsumed = true;
                            if (_aiChatHookGesture.Modifiers.HasFlag(HotkeyModifiers.Windows))
                                _suppressWinKeyUp = true;
                            try { AiChatPressed?.Invoke(); } catch { /* 回调异常不能冒泡到钩子 */ }
                            return (IntPtr)1;
                        }
                    }
                    else if (isUp && _aiChatChordConsumed)
                    {
                        // 抬起放行，避免系统按键状态卡在按下；单独抬起不会触发任何动作
                        _aiChatChordConsumed = false;
                    }
                }
            }
        }

        return CallNextHookEx(_hookId, nCode, wParam, lParam);
    }

    private bool MatchesModifiers(HotkeyModifiers modifiers)
    {
        bool ctrl = IsKeyDown(0x11) || IsKeyDown(0xA2) || IsKeyDown(0xA3);
        bool alt = IsKeyDown(0x12) || IsKeyDown(0xA4) || IsKeyDown(0xA5);
        bool shift = IsKeyDown(0x10) || IsKeyDown(0xA0) || IsKeyDown(0xA1);
        return ctrl == modifiers.HasFlag(HotkeyModifiers.Control)
            && alt == modifiers.HasFlag(HotkeyModifiers.Alt)
            && shift == modifiers.HasFlag(HotkeyModifiers.Shift)
            && _winDown == modifiers.HasFlag(HotkeyModifiers.Windows);
    }

    private static bool IsKeyDown(int virtualKey) => (GetAsyncKeyState(virtualKey) & 0x8000) != 0;

    /// <summary>录制快捷键期间注销全部热键，避免旧组合键抢先触发。</summary>
    public void Suspend()
    {
        _suspended = true;
        UnregisterAll();
    }

    /// <summary>结束挂起；调用方随后应重新应用当前配置的热键。</summary>
    public void Resume() => _suspended = false;

    /// <summary>挂到 <c>HwndSource.AddHook</c>；处理掉 WM_HOTKEY 并返回 true。</summary>
    public bool HandleMessage(int msg, IntPtr wParam)
    {
        if (msg != WmHotkey || _suspended)
            return false;
        var id = wParam.ToInt32();
        if (id == IdShowWindow)
        {
            ShowWindowPressed?.Invoke();
            return true;
        }
        if (id == IdClipboard)
        {
            ClipboardPressed?.Invoke();
            return true;
        }
        if (id == IdTranslator)
        {
            TranslatorPressed?.Invoke();
            return true;
        }
        if (id == IdAiChat)
        {
            AiChatPressed?.Invoke();
            return true;
        }
        return false;
    }

    public void Dispose() => UnregisterAll();

    private void UnregisterAll()
    {
        Unregister(IdShowWindow);
        Unregister(IdClipboard);
        Unregister(IdTranslator);
        Unregister(IdAiChat);
        UninstallAiChatHook();
        _showOk = false;
        ClipboardRegistered = false;
        TranslatorRegistered = false;
        AiChatRegistered = false;
    }

    private void Unregister(int id)
    {
        if (_hwnd != IntPtr.Zero)
            UnregisterHotKey(_hwnd, id);
    }
}
