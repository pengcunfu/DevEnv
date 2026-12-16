using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DevEnv.Core;
using DevEnv.Core.AiChat.Models;
using DevEnv.Core.AiChat.Services;
using DevEnv.Core.Services;
using DevEnv.Host.Infrastructure;
using DevEnv.Host.WebView;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace DevEnv.Host.Windows;

/// <summary>
/// AI 助手独立窗：WPF 外壳 + 一个 WebView2。
/// 主窗口只承载 SPA，外部 AI 站点不能进主窗口；这里与熔岩翻译同构，
/// 切站用同一个 WebView 导航，关闭时释放浏览器控件。
/// </summary>
public partial class AiChatWindow : Window
{
    private static readonly string[] DangerousDownloadExtensions =
        [".exe", ".msi", ".bat", ".cmd", ".ps1", ".vbs", ".js"];

    private readonly WebView2 _browser = new();
    private readonly SemaphoreSlim _initGate = new(1, 1);
    private readonly DispatcherTimer _saveUrlTimer;
    private readonly Dictionary<string, SiteBadge> _badges = new(StringComparer.OrdinalIgnoreCase);

    private CoreWebView2Environment? _env;
    private bool _initialized;
    private bool _handlersWired;
    private bool _allowClose;
    private bool _suppressSiteChange;
    private bool _ready;
    private int _generation;
    private string? _loadedSiteId;
    private string? _pendingSiteId;
    private string? _pendingUrl;

    /// <summary>站点图标排条目：站点 + 两态品牌图标（普通灰度 / 选中彩色），资源在 AiChatIcons.xaml。</summary>
    private sealed record SiteBadge(AiChatSite Site, DrawingImage ActiveIcon, DrawingImage NormalIcon)
    {
        public string Name => Site.Name;
    }

    private List<SiteBadge> BuildBadges(string group)
    {
        List<SiteBadge> badges = AiChatCatalog.All
            .Where(site => site.Group == group)
            .Select(site =>
            {
                // 资源键 = "AiChatIcon" + Id 首字母大写 + Active/Normal，见 AiChatIcons.xaml。
                string key = char.ToUpperInvariant(site.Id[0]) + site.Id[1..];
                return new SiteBadge(
                    site,
                    (DrawingImage)FindResource($"AiChatIcon{key}Active"),
                    (DrawingImage)FindResource($"AiChatIcon{key}Normal"));
            })
            .ToList();
        foreach (SiteBadge badge in badges)
            _badges[badge.Site.Id] = badge;
        return badges;
    }

    public AiChatWindow()
    {        InitializeComponent();
        Width = LauncherGeometry.Width;
        Height = LauncherGeometry.Height;

        _browser.Visibility = Visibility.Collapsed;
        _browser.AllowExternalDrop = true;
        BrowserHost.Children.Add(_browser);

        DomesticList.ItemsSource = BuildBadges(AiChatCatalog.DomesticGroup);
        InternationalList.ItemsSource = BuildBadges(AiChatCatalog.InternationalGroup);
        _saveUrlTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(600),
        };
        _saveUrlTimer.Tick += (_, _) =>
        {
            _saveUrlTimer.Stop();
            FlushLastUrl();
        };

        SelectSite(CurrentSite(), suppressEvent: true);

        // 去掉原生标题栏，标题、站点图标排与窗口按钮都在同一行自绘；边缘缩放、
        // 贴边分屏与 Windows 11 圆角由宿主框体保留。
        WindowChromeController.Attach(this, MaximizeButton);

        Closed += (_, _) => DisposeBrowser();
    }

    /// <summary>点关闭只隐藏并释放 WebView；进程退出前需 <see cref="PrepareForExit"/> 放行。</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (_allowClose)
            return;
        e.Cancel = true;
        HideAndRelease();
    }

    public void PrepareForExit() => _allowClose = true;

    public void AttachEnvironment(CoreWebView2Environment env) => _env = env;

    #region 自绘标题栏

    private void OnTitleBarMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        WindowChromeController.OnTitleBarMouseDown(this, e);

    private void OnMinimizeClick(object sender, RoutedEventArgs e) =>
        WindowChromeController.Minimize(this);

    private void OnMaximizeClick(object sender, RoutedEventArgs e) =>
        WindowChromeController.ToggleMaximize(this);

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    #endregion

    #region 显示 / 应用

    public void ShowAndActivate()
    {
        if (!IsVisible || WindowState == WindowState.Minimized)
            CursorScreen.CenterIfHidden(this);
        if (!IsVisible)
            Show();
        if (WindowState == WindowState.Minimized)
            WindowState = WindowState.Normal;
        Activate();
    }

    public void HideAndRelease()
    {
        if (IsVisible)
            Hide();
        TearDown();
    }

    public async void Apply(AiChatRequest request)
    {
        // 初始化失败时没有状态栏可提示，静默失败与页面级 XAML 异常的处理一致。
        try
        {
            await ApplyCoreAsync(request);
        }
        catch
        {
            // 保持窗口当前状态不动。
        }
    }

    private async Task ApplyCoreAsync(AiChatRequest request)
    {
        if (!request.Visible)
        {
            HideAndRelease();
            return;
        }

        ShowAndActivate();

        if (!string.IsNullOrWhiteSpace(request.SiteId))
            CoreServices.AiChat.SetLastSiteId(request.SiteId);

        AiChatSite site = CurrentSite();
        SelectSite(site, suppressEvent: true);

        await EnsureReadyAsync();
        if (!_initialized)
            return;

        if (!string.IsNullOrWhiteSpace(request.Url)
            && Uri.TryCreate(request.Url, UriKind.Absolute, out Uri? requested)
            && site.MatchesHost(requested))
        {
            Navigate(requested, site);
            return;
        }

        if (IsSameLoaded(site))
            return;

        Navigate(CoreServices.AiChat.ResolveStartUrl(site.Id), site);
    }

    private static AiChatSite CurrentSite()
    {
        AiChatSite? site = AiChatCatalog.FindById(CoreServices.AiChat.GetLastSiteId());
        return site ?? AiChatCatalog.All[0];
    }

    private void SelectSite(AiChatSite site, bool suppressEvent)
    {
        bool previous = _suppressSiteChange;
        _suppressSiteChange = suppressEvent;
        try
        {
            ListBox target = site.Group == AiChatCatalog.DomesticGroup
                ? DomesticList
                : InternationalList;
            ListBox other = ReferenceEquals(target, DomesticList)
                ? InternationalList
                : DomesticList;

            // 两个列表共享单选语义：先清掉另一组，再选中目标组。
            other.SelectedItem = null;
            SiteBadge badge = _badges[site.Id];
            target.SelectedItem = badge;
            target.ScrollIntoView(badge);
        }
        finally
        {
            _suppressSiteChange = previous;
        }

        UpdateTitle(site);
    }

    private bool IsSameLoaded(AiChatSite site) =>
        _initialized
        && _ready
        && string.Equals(_loadedSiteId, site.Id, StringComparison.OrdinalIgnoreCase);

    private void UpdateTitle(AiChatSite site)
    {
        Title = $"AI 助手 · {site.Name}";
        TitleText.Text = Title;
        TitleText.ToolTip = Title;
    }

    #endregion

    #region 站点切换 / 导航

    private void OnSiteChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressSiteChange)
            return;
        if (sender is not ListBox list || list.SelectedItem is not SiteBadge badge)
            return;

        _ = SwitchSiteAsync(badge.Site);
    }

    private async Task SwitchSiteAsync(AiChatSite site)
    {
        // 初始化或导航失败时没有状态栏可提示，静默失败与页面级 XAML 异常的处理一致。
        try
        {
            CoreServices.AiChat.SetLastSiteId(site.Id);
            SelectSite(site, suppressEvent: true);
            if (!_initialized)
                return;

            await EnsureReadyAsync();
            if (!_initialized)
                return;

            Navigate(CoreServices.AiChat.ResolveStartUrl(site.Id), site);
        }
        catch
        {
            // 无法切站时保持当前页面不动。
        }
    }

    private void Navigate(Uri uri, AiChatSite site)
    {
        CoreWebView2? core = _browser.CoreWebView2;
        if (core is null)
            return;

        _ready = false;
        _loadedSiteId = site.Id;
        core.Navigate(uri.ToString());
    }

    /// <summary>后退 / 前进跨站时，按当前 host 反查站点并同步下拉框。</summary>
    private void SyncSiteFromSource(string? source)
    {
        if (!Uri.TryCreate(source, UriKind.Absolute, out Uri? uri))
            return;

        AiChatSite? site = AiChatCatalog.FindByHost(uri);
        if (site is null)
            return;
        if (string.Equals(site.Id, CurrentSite().Id, StringComparison.OrdinalIgnoreCase))
            return;

        CoreServices.AiChat.SetLastSiteId(site.Id);
        SelectSite(site, suppressEvent: true);
        _loadedSiteId = site.Id;
    }

    #endregion

    #region WebView2 生命周期

    private async Task EnsureReadyAsync()
    {
        if (_initialized)
            return;

        await _initGate.WaitAsync();
        try
        {
            if (_initialized)
                return;

            int generation = _generation;
            await InitializeCoreAsync(generation);
        }
        finally
        {
            _initGate.Release();
        }
    }

    private async Task InitializeCoreAsync(int generation)
    {
        _env ??= await WebView2EnvironmentFactory.GetSharedAsync();
        await _browser.EnsureCoreWebView2Async(_env);

        CoreWebView2 core = _browser.CoreWebView2
            ?? throw new InvalidOperationException("WebView2 核心未就绪");

        // 初始化期间窗口被关闭：不要再 AddRef / 显示，也不要把控件留在可见状态。
        if (generation != _generation)
        {
            _browser.Visibility = Visibility.Collapsed;
            try { core.Navigate("about:blank"); } catch { /* 窗口已销毁 */ }
            return;
        }

        if (!_handlersWired)
        {
            ConfigureCore(core);
            _handlersWired = true;
        }

        _initialized = true;
        WebView2EnvironmentFactory.AddRef();
        _browser.Visibility = Visibility.Visible;
        BrowserHost.Visibility = Visibility.Visible;
        Placeholder.Visibility = Visibility.Collapsed;
    }

    /// <summary>控件生命周期内只挂一次；TearDown 只卸内容，不销毁 CoreWebView2。</summary>
    private void ConfigureCore(CoreWebView2 core)
    {
        WebView2Ui.ConfigureShell(
            core,
#if DEBUG
            enableDevTools: true,
#else
            enableDevTools: string.Equals(
                Environment.GetEnvironmentVariable("DEVENV_WEBUI_DEVTOOLS"),
                "1",
                StringComparison.Ordinal),
#endif
            allowExternalDrop: true,
            customNativeMenu: true,
            contextMenuTarget: BrowserHost);

        core.NavigationStarting += OnNavigationStarting;
        core.NavigationCompleted += OnNavigationCompleted;
        core.SourceChanged += OnSourceChanged;
        core.HistoryChanged += OnHistoryChanged;
        core.NewWindowRequested += OnNewWindowRequested;
        core.WindowCloseRequested += OnWindowCloseRequested;
        core.DownloadStarting += OnDownloadStarting;
        core.PermissionRequested += OnPermissionRequested;
    }

    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(e.Uri)
            || string.Equals(e.Uri, "about:blank", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!Uri.TryCreate(e.Uri, UriKind.Absolute, out Uri? uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            e.Cancel = true;
            return;
        }

        if (_initialized)
            _ready = false;
    }

    private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (!_initialized)
            return;

        if (!e.IsSuccess)
        {
            _ready = false;
            return;
        }

        _ready = true;
        string? source = _browser.CoreWebView2?.Source;
        SyncSiteFromSource(source);
        RecordLastUrl(source, immediate: true);
    }

    private void OnSourceChanged(object? sender, CoreWebView2SourceChangedEventArgs e)
    {
        if (_initialized && sender is CoreWebView2 core)
            RecordLastUrl(core.Source, immediate: false);
    }

    private void OnHistoryChanged(object? sender, object e)
    {
        if (_initialized && sender is CoreWebView2 core)
            RecordLastUrl(core.Source, immediate: false);
    }

    private static void OnNewWindowRequested(object? sender, CoreWebView2NewWindowRequestedEventArgs e)
    {
        // http/https 交给 WebView2 默认新窗口，保留 OAuth / 扫码登录弹窗；
        // 其它 scheme 一律拒绝。若实测某站点弹窗打不开，再补共享环境的 Popup 窗口。
        if (Uri.TryCreate(e.Uri, UriKind.Absolute, out Uri? uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return;
        }

        e.Handled = true;
    }

    private void OnWindowCloseRequested(object? sender, object e)
    {
        Dispatcher.BeginInvoke(new Action(HideAndRelease));
    }

    private void OnDownloadStarting(object? sender, CoreWebView2DownloadStartingEventArgs e)
    {
        string extension = Path.GetExtension(e.ResultFilePath ?? "").ToLowerInvariant();
        if (!DangerousDownloadExtensions.Contains(extension))
            return;

        e.Cancel = true;
    }

    private void OnPermissionRequested(object? sender, CoreWebView2PermissionRequestedEventArgs e)
    {
        AiChatSite site = CurrentSite();
        bool allowMicrophone = e.PermissionKind == CoreWebView2PermissionKind.Microphone
            && Uri.TryCreate(e.Uri, UriKind.Absolute, out Uri? uri)
            && site.MatchesHost(uri);

        // 不假设运行时会自动弹权限框：麦克风只放给当前站点，其它一律拒绝。
        e.State = allowMicrophone
            ? CoreWebView2PermissionState.Allow
            : CoreWebView2PermissionState.Deny;
        e.Handled = true;
    }

    /// <summary>隐藏时卸内容并释放环境引用；控件本身保留，下次打开重新初始化。</summary>
    private void TearDown()
    {
        _generation++;
        _ready = false;
        _loadedSiteId = null;
        _saveUrlTimer.Stop();
        FlushLastUrl();

        if (!_initialized)
            return;

        _initialized = false;
        _browser.Visibility = Visibility.Collapsed;
        try { _browser.CoreWebView2?.Navigate("about:blank"); } catch { /* 窗口已销毁 */ }
        WebView2EnvironmentFactory.Release();
    }

    private void DisposeBrowser()
    {
        _saveUrlTimer.Stop();
        TearDown();
        try { _browser.Dispose(); } catch { /* 进程退出路径 */ }
    }

    #endregion

    #region 上次访问地址

    private void RecordLastUrl(string? source, bool immediate)
    {
        if (!Uri.TryCreate(source, UriKind.Absolute, out Uri? uri))
            return;

        AiChatSite? site = AiChatCatalog.FindByHost(uri);
        if (site is null || !site.MatchesHost(uri))
            return;

        _pendingSiteId = site.Id;
        _pendingUrl = uri.ToString();

        if (immediate)
        {
            _saveUrlTimer.Stop();
            FlushLastUrl();
            return;
        }

        _saveUrlTimer.Stop();
        _saveUrlTimer.Start();
    }

    private void FlushLastUrl()
    {
        if (string.IsNullOrEmpty(_pendingSiteId) || string.IsNullOrEmpty(_pendingUrl))
            return;

        CoreServices.AiChat.SetLastUrl(_pendingSiteId, _pendingUrl);
        _pendingSiteId = null;
        _pendingUrl = null;
    }

    #endregion

    #region 自检探针

    internal int SiteItemCount => DomesticList.Items.Count + InternationalList.Items.Count;

    internal bool IsWebViewReady => _initialized && _browser.CoreWebView2 is not null;

    internal Task PrepareForProbeAsync() => EnsureReadyAsync();

    internal void NavigateForProbe(string url) => _browser.CoreWebView2?.Navigate(url);

    internal string? CurrentSourceForProbe => _browser.CoreWebView2?.Source;

    internal Task<string> ExecuteScriptForProbeAsync(string script) =>
        _browser.CoreWebView2 is { } core
            ? core.ExecuteScriptAsync(script)
            : Task.FromResult("null");

    #endregion
}
