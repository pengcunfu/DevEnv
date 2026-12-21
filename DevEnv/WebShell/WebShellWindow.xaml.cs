using System.ComponentModel;
using System.Diagnostics;
using System.IO;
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
    private bool _prewarmOffscreen;
    private bool _prewarmShowActivated = true;
    private bool _prewarmShowInTaskbar = true;
    private string? _pendingRoute;
    private string? _lastFailure;
    private IReadOnlyList<string> _previewPaths = [];
    private bool _previewMode;
    private bool _previewWasVisible;
    private bool _previewSavedTopmost;
    private bool _previewSmall;
    private Rect _previewSavedBounds;
    private Rect _previewSmallSavedBounds;
    private WindowState _previewSmallSavedState;
    private double _previewSmallSavedMinWidth;
    private double _previewSmallSavedMinHeight;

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
    }

    public event EventHandler? BridgeReady;

    internal WebShellBridge? Bridge => _bridge;

    internal WebResourceServer? FileServer => _resources;

    public bool IsBridgeReady => _bridge?.IsReady == true;

    public string? LastFailure => _lastFailure;

    public bool IsPreviewMode => _previewMode;

    public IReadOnlyList<string> PreviewPaths => _previewPaths;

    /// <summary>WebView2 控件本身是否可见（不是 CoreWebView2 surface 是否可截图）。</summary>
    public bool IsBrowserVisible => _browser.Visibility == Visibility.Visible;

    public IntPtr PreviewHandle => new WindowInteropHelper(this).Handle;

    /// <summary>进入预览模式：保存原几何/置顶状态，窗口按鼠标所在屏居中并置顶。</summary>
    public void ShowPreview(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
            return;

        // 启动预热期间（窗口在屏幕外可见等待首次打开）直接进入预览：按未显示处理。
        if (_prewarmOffscreen)
            EndPrewarmOffscreen(hide: true);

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

        // 预览页保留自己的工具条；窗口边框交给系统标题栏。
        SetRoute("/preview");
        _bridge?.PostPreviewOpen(_previewPaths);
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

        _previewSmallSavedState = WindowState;
        _previewSmallSavedBounds = new Rect(Left, Top, Width, Height);
        _previewSmallSavedMinWidth = MinWidth;
        _previewSmallSavedMinHeight = MinHeight;

        if (WindowState != WindowState.Normal)
            WindowState = WindowState.Normal;

        _previewSmall = true;
        // 小窗尺寸小于主窗口的最小尺寸限制（MinWidth / MinHeight），
        // 必须先放宽，否则 WPF 会把窗口夹回最小尺寸，小窗和右上角定位都不生效。
        MinWidth = 0;
        MinHeight = 0;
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
        if (WindowState != WindowState.Normal)
            WindowState = WindowState.Normal;
        if (!_previewSmallSavedBounds.IsEmpty)
        {
            Left = _previewSmallSavedBounds.Left;
            Top = _previewSmallSavedBounds.Top;
            Width = _previewSmallSavedBounds.Width;
            Height = _previewSmallSavedBounds.Height;
        }

        MinWidth = _previewSmallSavedMinWidth;
        MinHeight = _previewSmallSavedMinHeight;
        if (_previewSmallSavedState != WindowState.Normal)
            WindowState = _previewSmallSavedState;
    }

    /// <summary>退出预览模式：恢复原几何、置顶状态与可见性，并通知 SPA 返回。</summary>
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
        if (!_previewWasVisible)
            Hide();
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

    /// <summary>
    /// 在内存里完成一次布局与首帧。屏幕外保持可见直到首次打开（<see cref="ShowAndActivate"/>），
    /// 这样 WebView2 持续推进绘制，首次显示只是把已有内容的窗口挪到屏幕内，不会先闪旧帧或白屏。
    /// 标准标题栏窗口不支持 Opacity 透明（只有 AllowsTransparency 才生效），靠透明隐藏不可行。
    /// </summary>
    public void Prewarm()
    {
        if (_prewarmed || IsVisible)
            return;

        _prewarmed = true;
        bool showActivated = ShowActivated;
        bool showInTaskbar = ShowInTaskbar;
        try
        {
            ShowActivated = false;
            ShowInTaskbar = false;
            Left = SystemParameters.VirtualScreenLeft - Width - 200;
            Top = SystemParameters.VirtualScreenTop - Height - 200;
            Show();
            _prewarmShowActivated = showActivated;
            _prewarmShowInTaskbar = showInTaskbar;
            _prewarmOffscreen = true;
            UpdateLayout();
            Dispatcher.Invoke(new Action(() => { }), System.Windows.Threading.DispatcherPriority.Render);
        }
        catch
        {
            _prewarmOffscreen = false;
            ShowActivated = showActivated;
            ShowInTaskbar = showInTaskbar;
            Hide();
        }
    }

    private void EndPrewarmOffscreen(bool hide)
    {
        if (!_prewarmOffscreen)
            return;

        _prewarmOffscreen = false;
        ShowActivated = _prewarmShowActivated;
        ShowInTaskbar = _prewarmShowInTaskbar;
        if (hide)
            Hide();
    }

    public void ShowAndActivate()
    {
        if (_prewarmOffscreen)
        {
            // 预热窗口一直在屏幕外可见且内容已就绪：恢复任务栏与激活属性，挪到光标所在屏居中。
            EndPrewarmOffscreen(hide: false);
            CursorScreen.Center(this);
        }
        else if (!IsVisible)
        {
            CursorScreen.CenterIfHidden(this);
        }

        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;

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

            // 开发模式（DEVENV_WEBUI_URL 指向 Vite dev server）直接加载开发服务器，
            // 不解压嵌入的 webui/dist，也不再要求先构建 webui。
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DEVENV_WEBUI_URL")))
            {
                core.SetVirtualHostNameToFolderMapping(
                    AppHost,
                    WebUiAssets.Root,
                    CoreWebView2HostResourceAccessKind.Allow);
            }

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
        core.DocumentTitleChanged += OnDocumentTitleChanged;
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

    private void OnDocumentTitleChanged(object? sender, object e)
    {
        if (sender is CoreWebView2 core && !string.IsNullOrWhiteSpace(core.DocumentTitle))
            Title = core.DocumentTitle;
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
        // 预览模式下系统标题栏的关闭按钮等价于「关闭预览」：退出预览并恢复主界面。
        // 只是退出预览，窗口本身必须保留（隐藏到托盘 / 恢复主界面），所以取消这次真正关闭。
        if (_previewMode)
        {
            e.Cancel = true;
            ExitPreviewMode();
            return;
        }
        e.Cancel = true;
        Hide();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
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
}
