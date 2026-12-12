using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using DevEnv.Core.Services;
using DevEnv.Host.Infrastructure;
using DevEnv.Host.SigXor.Services;
using DevEnv.Host.Themes;
using DevEnv.Host.WebView;
using Microsoft.Web.WebView2.Core;
using WpfClipboard = System.Windows.Clipboard;
using WebView2 = Microsoft.Web.WebView2.Wpf.WebView2;

namespace DevEnv.Host.WebShell;

/// <summary>
/// 产品主窗口（Vue 壳）：无原生标题栏 + 一个 WebView2。图标、标题、最小化 / 最大化 /
/// 关闭与拖动区都由 Vue 顶部菜单栏绘制（预览页有自己的一套）；工具窗、设置、关于、
/// 剪贴板、文件预览都在 SPA 内路由；熔岩翻译复用同一个 WebView2 加载翻译站，
/// 翻译页浮动条同样提供窗口按钮；截图 / OCR / 语音浮层保持原生。
/// </summary>
public partial class WebShellWindow : Window
{
    public const string AppHost = "devenv.local";
    public const string AppOrigin = "https://devenv.local";

    private readonly WebView2 _browser = new();
    private Task? _initializeTask;
    private WebShellBridge? _bridge;
    private WebResourceServer? _resources;
    private WinKeyDismissHook? _winKeyHook;
    private bool _initialized;
    private bool _environmentHeld;
    private bool _allowClose;
    private bool _prewarmed;
    private string? _pendingRoute;
    private string? _lastFailure;
    private IReadOnlyList<string> _previewPaths = [];
    private bool _previewMode;
    private bool _previewWasVisible;
    private bool _previewSavedTopmost;
    private bool _previewSmall;
    private Rect _previewSavedBounds;
    private Rect _previewSmallSavedBounds;
    private HwndSource? _frameSource;

    public WebShellWindow()
    {
        InitializeComponent();
        Width = LauncherGeometry.Width;
        Height = LauncherGeometry.Height;
        CursorScreen.Center(this);

        _browser.Visibility = Visibility.Collapsed;
        BrowserHost.Children.Add(_browser);

        // 与旧启动器一致：可见期间监听真实 Win 键按下，先把主窗口收起，
        // 让开始菜单正常浮出来；隐藏后立即卸载钩子。
        IsVisibleChanged += OnIsVisibleChanged;

        // 窗口句柄就绪后固定去掉原生标题栏：WebView 里的 Vue 顶部菜单栏负责标题、
        // 图标与窗口按钮，预览页复用同一套无边框几何。
        SourceInitialized += (_, _) =>
        {
            _frameSource = null;
            ApplyFramelessFrame();
        };

        StateChanged += OnWindowStateChanged;
    }

    public event EventHandler? BridgeReady;

    internal WebShellBridge? Bridge => _bridge;

    internal WebResourceServer? FileServer => _resources;

    public bool IsBridgeReady => _bridge?.IsReady == true;

    public string? LastFailure => _lastFailure;

    public bool IsPreviewMode => _previewMode;

    /// <summary>预览模式是否已去掉原生标题栏（由 Vue 绘制窗口按钮与拖拽区）。</summary>
    public bool IsPreviewFrameless => _previewMode;

    public IReadOnlyList<string> PreviewPaths => _previewPaths;

    /// <summary>WebView2 控件本身是否可见（不是 CoreWebView2 surface 是否可截图）。</summary>
    public bool IsBrowserVisible => _browser.Visibility == Visibility.Visible;

    public IntPtr PreviewHandle => new WindowInteropHelper(this).Handle;

    /// <summary>进入预览模式：保存原几何/置顶状态，窗口按鼠标所在屏居中并置顶。</summary>
    public void ShowPreview(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
            return;

        if (!_previewMode)
        {
            _previewMode = true;
            _previewSmall = false;
            _previewWasVisible = IsVisible;
            _previewSavedTopmost = Topmost;
            _previewSavedBounds = IsVisible ? new Rect(Left, Top, Width, Height) : Rect.Empty;
        }
        else if (_previewSmall)
        {
            ExitPreviewSmall();
        }

        _previewPaths = paths.ToList();
        Topmost = true;
        WindowState = WindowState.Normal;
        Width = LauncherGeometry.Width;
        Height = LauncherGeometry.Height;
        if (!IsVisible)
        {
            CursorScreen.Center(this);
            Show();
        }
        else
        {
            CursorScreen.Center(this);
            Activate();
        }

        // 预览页自带标题栏与窗口按钮，窗口本来就没有系统标题栏。
        SetRoute("/preview");
        _bridge?.PostPreviewOpen(_previewPaths);
        PostWindowState();
    }

    /// <summary>预览小窗：保存当前几何，置顶缩到鼠标所在屏右上角；再次调用还原。</summary>
    public bool TogglePreviewSmall()
    {
        if (!_previewMode)
            return false;

        if (_previewSmall)
        {
            ExitPreviewSmall();
            return false;
        }

        if (WindowState != WindowState.Normal)
            WindowState = WindowState.Normal;
        _previewSmall = true;
        _previewSmallSavedBounds = new Rect(Left, Top, Width, Height);
        var area = CursorScreen.GetWorkAreaDip();
        double width = Math.Min(560, Math.Max(360, area.Width - 32));
        double height = Math.Min(420, Math.Max(260, area.Height - 32));
        Width = width;
        Height = height;
        Left = area.Left + area.Width - width - 16;
        Top = area.Top + 16;
        Topmost = true;
        return true;
    }

    private void ExitPreviewSmall()
    {
        if (!_previewSmall)
            return;

        _previewSmall = false;
        if (!_previewSmallSavedBounds.IsEmpty)
        {
            Left = _previewSmallSavedBounds.Left;
            Top = _previewSmallSavedBounds.Top;
            Width = _previewSmallSavedBounds.Width;
            Height = _previewSmallSavedBounds.Height;
        }
    }

    /// <summary>退出预览模式：恢复原几何、标题栏、置顶状态与可见性，并通知 SPA 返回。</summary>
    public void ExitPreviewMode()
    {
        if (!_previewMode)
            return;

        ExitPreviewSmall();
        _previewMode = false;
        if (WindowState != WindowState.Normal)
            WindowState = WindowState.Normal;
        Topmost = _previewSavedTopmost;
        if (!_previewSavedBounds.IsEmpty)
        {
            Left = _previewSavedBounds.Left;
            Top = _previewSavedBounds.Top;
            Width = _previewSavedBounds.Width;
            Height = _previewSavedBounds.Height;
        }

        _previewPaths = [];
        _bridge?.PostPreviewClosed();
        PostWindowState();
        if (!_previewWasVisible)
            Hide();
    }

    /// <summary>Vue 标题栏按钮：最小化主窗口。</summary>
    public void MinimizeWindow() => WindowState = WindowState.Minimized;

    /// <summary>Vue 标题栏按钮：在最大化与还原之间切换，返回切换后的状态。</summary>
    public bool ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
        return WindowState == WindowState.Maximized;
    }

    /// <summary>
    /// Vue 标题栏拖拽：交回系统完成移动循环，保证跟手、支持贴边与最大化还原。
    /// 由 bridge 在 RPC 返回后调度，避免消息处理期间进入模态循环。
    /// </summary>
    public void BeginWindowDrag()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        ReleaseCapture();
        _ = SendMessage(hwnd, WM_NCLBUTTONDOWN, HTCAPTION, IntPtr.Zero);
    }

    /// <summary>Vue 标题栏按钮：关闭主窗口（托盘常驻，只收起；预览模式下退出预览）。</summary>
    public void CloseFromChrome()
    {
        if (_previewMode)
        {
            ExitPreviewMode();
            return;
        }

        Hide();
    }

    /// <summary>
    /// 固定使用无边框窗口：去掉 WS_CAPTION，保留 WS_THICKFRAME 以支持边缘缩放、
    /// 贴边分屏与 DWM 阴影。直接改窗口样式而不是 WindowStyle，避免 WPF 重建窗口
    /// 导致 WebView2 重新初始化。
    /// </summary>
    private void ApplyFramelessFrame()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
            return;

        int style = GetWindowLong(hwnd, GWL_STYLE);
        int frameless = (style & ~WS_CAPTION)
            | WS_THICKFRAME
            | WS_SYSMENU
            | WS_MINIMIZEBOX
            | WS_MAXIMIZEBOX;
        if (frameless != style)
        {
            _ = SetWindowLong(hwnd, GWL_STYLE, frameless);
            _ = SetWindowPos(
                hwnd,
                IntPtr.Zero,
                0,
                0,
                0,
                0,
                SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
        }

        // 客户区铺满窗口后 DWM 不再按系统默认给窗口切圆角，显式请求 Windows 11 圆角。
        TryApplyRoundedCorners(hwnd);
        EnsureFrameHook(hwnd);
    }

    /// <summary>Windows 11 上为无边框窗口恢复 DWM 圆角；旧系统不支持时静默跳过。</summary>
    private static void TryApplyRoundedCorners(IntPtr hwnd)
    {
        int preference = DWMWCP_ROUND;
        try
        {
            _ = DwmSetWindowAttribute(
                hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int));
        }
        catch (DllNotFoundException)
        {
            // Windows 10 之前没有 dwmapi 入口
        }
        catch (EntryPointNotFoundException)
        {
            // Windows 11 之前没有圆角属性
        }
    }

    /// <summary>
    /// 去掉 WS_CAPTION 后系统按整块屏幕最大化，会盖住任务栏；自己按工作区
    /// 修正 WM_GETMINMAXINFO，并保留 WS_THICKFRAME 的不可见边框。
    /// </summary>
    private void EnsureFrameHook(IntPtr hwnd)
    {
        if (_frameSource?.Handle == hwnd)
            return;

        ReleaseFrameHook();
        _frameSource = HwndSource.FromHwnd(hwnd);
        _frameSource?.AddHook(OnFrameMessage);
    }

    private void ReleaseFrameHook()
    {
        if (_frameSource is null)
            return;
        try
        {
            _frameSource.RemoveHook(OnFrameMessage);
        }
        catch
        {
            // 旧句柄已销毁
        }
        _frameSource = null;
    }

    private IntPtr OnFrameMessage(
        IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        // WS_THICKFRAME 会把窗口四周约 8px 划成非客户区，Vue 标题栏上方因此多出一条
        // 灰色留白。让客户区覆盖整个窗口，留白消失；边缘缩放改由 HitTestResize 负责，
        // 窗口阴影与贴边分屏不受影响。
        if (msg == WM_NCCALCSIZE)
        {
            if (wParam == IntPtr.Zero)
                return IntPtr.Zero;

            handled = true;
            return IntPtr.Zero;
        }

        // 客户区覆盖整个窗口后，边缘不再由系统当作缩放边框；自己返回缩放命中码，
        // 否则贴边拖动窗口大小时鼠标不会变成缩放光标。
        if (msg == WM_NCHITTEST)
        {
            handled = true;
            return (IntPtr)HitTestResize(hwnd, lParam);
        }

        if (msg != WM_GETMINMAXINFO)
            return IntPtr.Zero;

        try
        {
            IntPtr monitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (monitor == IntPtr.Zero)
                return IntPtr.Zero;

            var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(monitor, ref info))
                return IntPtr.Zero;

            // 客户区已覆盖整个窗口，最大化时直接对齐工作区，不再做边框补偿，
            // 否则标题栏会被推到屏幕外。
            var mmi = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            mmi.ptMaxPosition.X = info.rcWork.Left;
            mmi.ptMaxPosition.Y = info.rcWork.Top;
            mmi.ptMaxSize.X = info.rcWork.Right - info.rcWork.Left;
            mmi.ptMaxSize.Y = info.rcWork.Bottom - info.rcWork.Top;
            Marshal.StructureToPtr(mmi, lParam, false);
            handled = true;
        }
        catch
        {
            // 取不到监视器信息时保持系统默认最大化
        }

        return IntPtr.Zero;
    }

    /// <summary>屏幕坐标落在窗口四边缩放带内时返回对应 HT 命中码，其余交给客户区。</summary>
    private int HitTestResize(IntPtr hwnd, IntPtr lParam)
    {
        if (WindowState != WindowState.Normal)
            return HTCLIENT;

        long packed = lParam.ToInt64();
        int x = unchecked((short)(packed & 0xFFFF));
        int y = unchecked((short)((packed >> 16) & 0xFFFF));
        if (!GetWindowRect(hwnd, out RECT rect))
            return HTCLIENT;

        uint dpi = GetDpiForWindow(hwnd);
        int borderX = GetSystemMetricsForDpi(SM_CXSIZEFRAME, dpi)
            + GetSystemMetricsForDpi(SM_CXPADDEDBORDER, dpi);
        int borderY = GetSystemMetricsForDpi(SM_CYSIZEFRAME, dpi)
            + GetSystemMetricsForDpi(SM_CXPADDEDBORDER, dpi);
        bool left = x < rect.Left + borderX;
        bool right = x >= rect.Right - borderX;
        bool top = y < rect.Top + borderY;
        bool bottom = y >= rect.Bottom - borderY;

        return (top, bottom, left, right) switch
        {
            (true, _, true, _) => HTTOPLEFT,
            (true, _, _, true) => HTTOPRIGHT,
            (_, true, true, _) => HTBOTTOMLEFT,
            (_, true, _, true) => HTBOTTOMRIGHT,
            (true, _, _, _) => HTTOP,
            (_, true, _, _) => HTBOTTOM,
            (_, _, true, _) => HTLEFT,
            (_, _, _, true) => HTRIGHT,
            _ => HTCLIENT,
        };
    }

    private void OnWindowStateChanged(object? sender, EventArgs e) => PostWindowState();

    private void PostWindowState()
    {
        _bridge?.PostEvent("window.stateChanged", new
        {
            state = WindowState switch
            {
                WindowState.Minimized => "minimized",
                WindowState.Maximized => "maximized",
                _ => "normal",
            },
            maximized = WindowState == WindowState.Maximized,
        });
    }

    /// <summary>初始化 WebView2、映射 SPA 资源并导航。可重复调用。</summary>
    public Task InitializeAsync() => _initializeTask ??= InitializeCoreAsync();

    public async Task WaitUntilReadyAsync(TimeSpan timeout)
    {
        await InitializeAsync().ConfigureAwait(true);
        if (_bridge is null)
            throw new InvalidOperationException(_lastFailure ?? "WebView2 尚未初始化");
        await _bridge.Ready.WaitAsync(timeout).ConfigureAwait(true);
    }

    /// <summary>在内存里完成一次布局与首帧，之后 Show 不再临时创建。</summary>
    public void Prewarm()
    {
        if (_prewarmed || IsVisible)
            return;

        _prewarmed = true;
        bool showActivated = ShowActivated;
        try
        {
            ShowActivated = false;
            Opacity = 0;
            Show();
            UpdateLayout();
            Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.Render);
        }
        catch
        {
            // 预热失败不影响正常打开，只是首帧慢一点
        }
        finally
        {
            Hide();
            Opacity = 1;
            ShowActivated = showActivated;
        }
    }

    public void ShowAndActivate()
    {
        if (!IsVisible)
            CursorScreen.CenterIfHidden(this);
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;

        // 预热路径会把 Opacity 临时设为 0；显式复位，避免极端情况下窗口以透明状态显示。
        Opacity = 1;
        Show();
        Activate();
        try
        {
            WindowPlacement.ForceForeground(this);
        }
        catch
        {
            // 抢前台失败时保持普通激活即可
        }

        // WebView2 在隐藏预热后重新显示时偶尔不重绘，主动触发一次合成。
        _ = Dispatcher.BeginInvoke(new Action(() =>
        {
            InvalidateVisual();
            _browser.InvalidateVisual();
            UpdateLayout();
        }), System.Windows.Threading.DispatcherPriority.Render);
    }

    /// <summary>切换 SPA 路由（#/settings 等）。桥接未就绪时先记住，ready 后再执行。</summary>
    public void SetRoute(string? route)
    {
        if (string.IsNullOrWhiteSpace(route))
            return;

        string normalized = route.StartsWith('/') ? route : "/" + route;

        _pendingRoute = normalized;

        if (_bridge?.IsReady == true)
        {
            ExecuteSetRoute(normalized);
            _pendingRoute = null;
        }
        else if (_initialized && _browser.CoreWebView2 is not null)
        {
            // 页面已经加载但 handshake 尚未完成：先改 hash，SPA 会自己切路由
            string json = JsonSerializer.Serialize(normalized);
            _ = _browser.CoreWebView2.ExecuteScriptAsync($"location.hash = {json};");
        }
    }

    public async Task<string> ExecuteScriptAsync(string script)
    {
        await InitializeAsync().ConfigureAwait(true);
        CoreWebView2 core = _browser.CoreWebView2
            ?? throw new InvalidOperationException("WebView2 尚未初始化");
        return await core.ExecuteScriptAsync(script).ConfigureAwait(true);
    }

    /// <summary>自检用：把 WebView2 当前画面保存为 PNG。</summary>
    public async Task CapturePreviewAsync(string filePath)
    {
        await InitializeAsync().ConfigureAwait(true);
        CoreWebView2 core = _browser.CoreWebView2
            ?? throw new InvalidOperationException("WebView2 尚未初始化");
        await using FileStream stream = File.Create(filePath);
        await core.CapturePreviewAsync(
            CoreWebView2CapturePreviewImageFormat.Png, stream).ConfigureAwait(true);
    }

    /// <summary>退出流程放行关闭；平时关闭只隐藏到托盘。</summary>
    public void PrepareForExit() => _allowClose = true;

    /// <summary>启动失败时把原生错误面板显示出来，避免 WebView2 未就绪时只剩白窗。</summary>
    public void ShowStartupFailure(string title, string detail) => ShowFailure(title, detail);

    private async Task InitializeCoreAsync()
    {
        try
        {
            try
            {
                string? version = CoreWebView2Environment.GetAvailableBrowserVersionString();
                if (string.IsNullOrWhiteSpace(version))
                    throw new InvalidOperationException(
                        "缺少必要的系统组件。请点击「安装组件」，安装后重新启动。");
            }
            catch (Exception ex)
            {
                ShowFailure(
                    "缺少系统组件",
                    $"{ex.Message}\n\n请点击「安装组件」下载并安装必要的运行时后重试。");
                throw;
            }

            CoreWebView2Environment environment = await WebView2EnvironmentFactory.GetSharedAsync()
                .ConfigureAwait(true);
            Task ensureTask = _browser.EnsureCoreWebView2Async(environment);
            Task completed = await Task.WhenAny(ensureTask, Task.Delay(TimeSpan.FromSeconds(8)))
                .ConfigureAwait(true);
            if (!ReferenceEquals(completed, ensureTask))
            {
                throw new TimeoutException(
                    "界面初始化超时（8 秒）。可能有另一个 DevEnv 实例正在运行，"
                    + "或系统组件异常。请结束所有 DevEnv 进程后重试。");
            }
            await ensureTask.ConfigureAwait(true);

            CoreWebView2 core = _browser.CoreWebView2
                ?? throw new InvalidOperationException("界面核心未就绪");
            WebView2EnvironmentFactory.AddRef();
            _environmentHeld = true;

            ConfigureCore(core);

            _resources = new WebResourceServer(environment);
            _resources.Attach(core);

            _bridge = new WebShellBridge(core, this);
            _bridge.Attach();
            _ = _bridge.Ready.ContinueWith(
                _ => Dispatcher.BeginInvoke(new Action(OnBridgeReady)),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnRanToCompletion,
                TaskScheduler.Default);

            core.SetVirtualHostNameToFolderMapping(
                AppHost,
                WebUiAssets.Root,
                CoreWebView2HostResourceAccessKind.Allow);

            _initialized = true;
            _browser.Visibility = Visibility.Visible;
            BrowserHost.Visibility = Visibility.Visible;
            Placeholder.Visibility = Visibility.Collapsed;
            core.Navigate(BuildUrl(_pendingRoute));
        }
        catch (Exception ex)
        {
            ShowFailure("Vue 界面启动失败", ex);
            throw;
        }
    }

    private void ConfigureCore(CoreWebView2 core)
    {
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.AreDevToolsEnabled = Debugger.IsAttached
            || string.Equals(Environment.GetEnvironmentVariable("DEVENV_WEBUI_DEVTOOLS"), "1", StringComparison.Ordinal);
        core.Settings.AreDefaultContextMenusEnabled = true;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.IsPasswordAutosaveEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsSwipeNavigationEnabled = false;
        core.Settings.IsPinchZoomEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = true;

        core.NavigationStarting += OnNavigationStarting;
        core.NavigationCompleted += OnNavigationCompleted;
        core.NewWindowRequested += OnNewWindowRequested;
        core.ProcessFailed += OnProcessFailed;
        core.DownloadStarting += (_, e) => e.Cancel = true;
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(e.Uri)
            || string.Equals(e.Uri, "about:blank", StringComparison.OrdinalIgnoreCase))
            return;

        if (IsAppUri(e.Uri))
            return;

        // 外链一律交给默认浏览器，主 WebView 只承载 SPA。
        e.Cancel = true;
        TryOpenExternal(e.Uri);
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (e.IsSuccess)
        {
            // 导航成功时清掉上一次失败面板，刷新后界面能正常恢复。
            if (_lastFailure is not null)
            {
                _lastFailure = null;
                FailurePanel.Visibility = Visibility.Collapsed;
                BrowserHost.Visibility = Visibility.Visible;
                _browser.Visibility = Visibility.Visible;
            }
            return;
        }

        // 被新导航顶替时 Chromium 会报 ConnectionAborted / OperationCanceled，属于正常现象。
        if (e.WebErrorStatus is CoreWebView2WebErrorStatus.ConnectionAborted
            or CoreWebView2WebErrorStatus.OperationCanceled)
            return;
        if (_lastFailure is not null)
            return;
        ShowFailure("Vue 界面加载失败", $"WebErrorStatus: {e.WebErrorStatus}");
    }

    private static void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        e.Handled = true;
        TryOpenExternal(e.Uri);
    }

    private void OnProcessFailed(object? sender, CoreWebView2ProcessFailedEventArgs e)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                ShowFailure("Vue 界面引擎已退出", "WebView2 浏览器进程退出，请关闭后重试。");
        }));
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _ = InitializeAsync();
    }

    private void OnIsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible)
        {
            _winKeyHook ??= new WinKeyDismissHook(Dispatcher);
            _winKeyHook.WindowsKeyPressed -= OnWindowsKeyPressed;
            _winKeyHook.WindowsKeyPressed += OnWindowsKeyPressed;
            _winKeyHook.Install();
        }
        else
        {
            if (_winKeyHook is null)
                return;
            _winKeyHook.WindowsKeyPressed -= OnWindowsKeyPressed;
            _winKeyHook.Uninstall();
        }
    }

    private void OnWindowsKeyPressed()
    {
        // 只收起主窗口，不拦截 Win 键本身；开始菜单照常打开。
        Hide();
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_allowClose)
            return;
        e.Cancel = true;
        Hide();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        ReleaseFrameHook();

        _winKeyHook?.Dispose();
        _winKeyHook = null;

        _resources?.Dispose();
        _resources = null;

        _bridge?.Dispose();
        _bridge = null;

        try
        {
            _browser.Dispose();
        }
        catch
        {
            // 进程退出路径
        }

        if (_environmentHeld)
        {
            _environmentHeld = false;
            WebView2EnvironmentFactory.Release();
        }
    }

    private void OnBridgeReady()
    {
        BridgeReady?.Invoke(this, EventArgs.Empty);
        if (_previewMode && _previewPaths.Count > 0)
            _bridge?.PostPreviewOpen(_previewPaths);
        if (_pendingRoute is { } route)
        {
            ExecuteSetRoute(route);
            _pendingRoute = null;
        }
    }

    private void ExecuteSetRoute(string route)
    {
        if (_browser.CoreWebView2 is null)
            return;

        string json = JsonSerializer.Serialize(route);
        _ = _browser.CoreWebView2.ExecuteScriptAsync(
            $"window.__devenvSetRoute && window.__devenvSetRoute({json});");
    }

    private static string BuildUrl(string? route)
    {
        string? devUrl = Environment.GetEnvironmentVariable("DEVENV_WEBUI_URL");
        string baseUrl = string.IsNullOrWhiteSpace(devUrl)
            ? AppOrigin + "/index.html"
            : devUrl.TrimEnd('/');

        if (string.IsNullOrWhiteSpace(route))
            return baseUrl;
        return baseUrl + "#" + (route.StartsWith('/') ? route : "/" + route);
    }

    private static bool IsAppUri(string uri)
    {
        if (uri.StartsWith(AppOrigin, StringComparison.OrdinalIgnoreCase))
            return true;

        string? devUrl = Environment.GetEnvironmentVariable("DEVENV_WEBUI_URL");
        return !string.IsNullOrWhiteSpace(devUrl)
            && uri.StartsWith(devUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);
    }

    private static void TryOpenExternal(string? uri)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out Uri? target))
            return;
        if (target.Scheme is not ("http" or "https" or "mailto"))
            return;

        try
        {
            Process.Start(new ProcessStartInfo(target.AbsoluteUri) { UseShellExecute = true });
        }
        catch
        {
            // 默认浏览器打不开时忽略
        }
    }

    private void ShowFailure(string title, object detail)
    {
        string text = detail.ToString() ?? "";
        _lastFailure = $"{title}: {text}";
        WebShellBridge.LogError(_lastFailure, "WebShellWindow");
        try
        {
            FailureTitle.Text = title;
            FailureDetail.Text = text;
            FailurePanel.Visibility = Visibility.Visible;
            _browser.Visibility = Visibility.Collapsed;
            BrowserHost.Visibility = Visibility.Collapsed;
            Placeholder.Visibility = Visibility.Collapsed;
        }
        catch
        {
            // 窗口已销毁
        }
    }

    private void OnHideFailureWindow(object sender, RoutedEventArgs e) => Hide();

    private void OnCopyFailure(object sender, RoutedEventArgs e)
    {
        try
        {
            WpfClipboard.SetText(_lastFailure ?? "没有错误信息");
        }
        catch
        {
            // 剪贴板被占用
        }
    }

    private void OnOpenLogFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            string dir = DevEnv.Core.AppPaths.LocalDataDirectory;
            Directory.CreateDirectory(dir);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
        }
        catch
        {
            // ignore
        }
    }

    private void OnDownloadWebView2(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(
                "https://go.microsoft.com/fwlink/p/?LinkId=2124703")
            {
                UseShellExecute = true,
            });
        }
        catch
        {
            // 默认浏览器打不开时忽略
        }
    }

    private const int GWL_STYLE = -16;
    private const int WS_CAPTION = 0x00C00000;
    private const int WS_THICKFRAME = 0x00040000;
    private const int WS_SYSMENU = 0x00080000;
    private const int WS_MINIMIZEBOX = 0x00020000;
    private const int WS_MAXIMIZEBOX = 0x00010000;
    private const int SWP_NOSIZE = 0x0001;
    private const int SWP_NOMOVE = 0x0002;
    private const int SWP_NOZORDER = 0x0004;
    private const int SWP_NOACTIVATE = 0x0010;
    private const int SWP_FRAMECHANGED = 0x0020;
    private const int WM_NCLBUTTONDOWN = 0x00A1;
    private const int WM_NCCALCSIZE = 0x0083;
    private const int WM_NCHITTEST = 0x0084;
    private const int WM_GETMINMAXINFO = 0x0024;
    private const int HTCAPTION = 2;
    private const int HTCLIENT = 1;
    private const int HTLEFT = 10;
    private const int HTRIGHT = 11;
    private const int HTTOP = 12;
    private const int HTTOPLEFT = 13;
    private const int HTTOPRIGHT = 14;
    private const int HTBOTTOM = 15;
    private const int HTBOTTOMLEFT = 16;
    private const int HTBOTTOMRIGHT = 17;
    private const int SM_CXSIZEFRAME = 32;
    private const int SM_CYSIZEFRAME = 33;
    private const int SM_CXPADDEDBORDER = 92;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2;
    private const uint MONITOR_DEFAULTTONEAREST = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MINMAXINFO
    {
        public POINT ptReserved;
        public POINT ptMaxSize;
        public POINT ptMaxPosition;
        public POINT ptMinTrackSize;
        public POINT ptMaxTrackSize;
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(
        IntPtr hWnd,
        IntPtr hWndInsertAfter,
        int x,
        int y,
        int cx,
        int cy,
        uint uFlags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReleaseCapture();

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetricsForDpi(int nIndex, uint dpi);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
