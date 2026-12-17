# 主窗口、AI 助手与性能诊断参考

> AGENTS.md 的参考文档，覆盖主窗口的显示 / 托盘 / 开始菜单互斥、AI 助手独立窗与性能诊断。
> 通用硬性约定见 [AGENTS.md](../../AGENTS.md)。

## 主窗口与开始菜单

- **与开始菜单互斥**：开始菜单是置顶窗口，主窗口显示时会抢前台。老版本 Windows 由 `StartMenuExperienceHost` 承载，**新版 Windows 11（实测 build 26200）改由 `SearchHost` 承载**，窗口类仍是 `Windows.UI.Core.CoreWindow`、标题「搜索」；`ShellStartMenu` 两种宿主都要认。
- 打开主窗口前 `WebShellHost.Open` 经 `ShellStartMenu.DismissIfOpen()` 给开始菜单发 Esc（开始菜单在前台时直接发，否则先 `SetForegroundWindow`），并延迟约 120ms 再显示。
- 主窗口可见期间 `WinKeyDismissHook` 监听真实 Win 键按下（只监听不拦截，开始菜单照常弹出），先把自己的窗口收起，避免开始菜单被压在主窗口下面。Win 钩子只在可见期间安装，隐藏后卸载。
- 主窗口**不设 Owner**：从托盘（主窗隐藏）唤起时只允许出现主窗口本身，不把别的窗口一起拉出来。
- 启动行为：`App.OnStartup` 在 `ApplicationIdle` 预热后**直接显示主界面**；带 `DEVENV_START_PAGE` 调试路由时只打开目标路由。托盘单击 /「显示主窗口」/ `Ctrl+Alt+D` / 二次启动仍可唤出。
- 给窗口挂 Owner 前必须确认宿主窗口 `IsVisible`——owner 隐藏时 owned 窗口不会显示（模态框按此处理）。
- **单实例与开发模式**：正式实例（Release）由 `DevEnv/Infrastructure/SingleInstance.cs` 的互斥锁保证单实例，二次启动把命令行文件经命名管道转给主实例并唤醒主窗口；开发模式（`make run` / Debug / `DEVENV_DEV=1`，见 `DevEnv/Infrastructure/DevMode.cs`）跳过单实例，可与正式版并存。全局热键统一经 `DevMode.ShouldRegisterHotkeys()` 判断：正式实例总是注册；开发模式只在没有正式实例运行（`SingleInstance.IsPrimaryRunning()` 为 false）时注册 `RegisterHotKey` 与 SigXor 低级键盘钩子，与正式版并存时跳过以免两边同时响应。新增全局热键入口时要同样判断 `DevMode.ShouldRegisterHotkeys()`。
- 托盘入口：**单击托盘图标 = 显示主窗口**，与右键「显示主窗口」、`Ctrl+Alt+D`、二次启动一致；**熔岩翻译 / 熔岩剪贴板 / 文件快速预览 / 区域截图**仍在托盘右键；**不要**再加「启动器…」「启动语音服务」「停止语音服务」「语音与截屏设置…」（设置只在 SPA 设置页）。
- 与 SigXor 的 `GlobalHotkeyService` 是两个独立钩子，互不影响。

## AI 助手（独立窗口）

- 入口：顶部「实用工具 → 窗口入口 → AI 助手」或 `Ctrl+Alt+I`（`Config.AiChatHotkey`，默认值；`Win+Space` 与 Windows 键盘布局切换冲突，已不再作为默认键。若用户绑定的组合带 Win 修饰且被系统占用，`RegisterHotKey` 返回 1409 时由 `GlobalHotkeys` 的低级键盘钩子兜底，命中后吞掉按键与随后的 Win 抬起，避免弹出开始菜单；钩子与 SigXor 一样由 `DispatcherTimer` 每 2 秒自检重装，避免 UI 线程阻塞时被系统静默卸载后热键失效）；`Windows/AiChatWindow` 是独立 WPF 窗 + 独立 WebView2，和熔岩翻译同构。
- **不要把外部 AI 站点加载进主窗口 WebView2**：主窗口只承载 SPA，且挂着 `WebShellBridge`；AI 站点用自己的窗口，窗口不挂 bridge / host object。
- 单 WebView2 + 导航切站：站点图标排用品牌矢量图标（源 SVG 在 `DevEnv/Resources/icons/ai/<id>.svg`，WPF 几何在 `Windows/AiChatIcons.xaml`，普通灰度 / 选中彩色两态），不显示国内 / 国际文字标签，仅保留一条分隔线；点图标直接切站，切站会重新加载；按站点记住上次 URL（只存 origin + path，剥离 query），关闭窗口只隐藏并保留 WebView 页面（不导航 `about:blank`、不释放渲染进程），再次打开直接恢复上次站点与页面；页面与渲染进程只在程序退出时释放，登录态与磁盘缓存由共享 WebView2 用户数据目录（`文档\FNSoftware\DevEnv\AppData\WebView2`）持久化。
- 共享 `WebView2EnvironmentFactory`：Environment 进程内常驻，`Release` 不再在计数归零时置空（同一 UserDataFolder 不能并存两个 Environment）；`DEVENV_WEBVIEW2_USER_DATA_FOLDER` 可覆盖目录供探针使用。
- 站点目录：`DevEnv.Core/AiChat/Services/AiChatCatalog.cs`；新增站点改这里，登录域名（Google / 微软 / 讯飞通行证等）不要放进 `HostSuffixes`。配置在 `文档\FNSoftware\DevEnv\AiChat\config.json`。
- 自检：`DevEnv.exe --aichat-check %TEMP%\aichat.txt`（加载 about:blank，不访问外网）。

## 性能与诊断

- **启动追踪**：`DEVENV_STARTUP_TRACE=1` 会把各启动阶段耗时、工作集 / 私有内存写入 `文档\FNSoftware\DevEnv\AppData\startup.log`（每次启动覆盖）。排查启动或内存问题先用它拿基线，不要靠肉眼猜。
- **全局热键宿主是消息窗口**：`EnsureHotkeyHost` 用 `HwndSource` + `HWND_MESSAGE`，不要改回隐藏的 WPF `Window`；后者会多一次窗口模板 / 合成器初始化，实测多约 130 ms。
- **全局热键跟随宿主生命周期**：主窗句柄就绪后注册，窗口关闭时释放；句柄重建时需 `Rebind` 补注册。热键挂在 `App` 启动时创建的**隐藏 HWND**（`_hotkeySource`）上，不依赖任何窗口。
- **剪贴板是事件驱动**：`ClipboardWatcher` 用 `AddClipboardFormatListener` / `WM_CLIPBOARDUPDATE`，事件路径保留 2 秒兜底轮询；大图 PNG 编码在线程池执行，编码完成后再回到 UI 线程触发 `Captured`。不要恢复 400 ms 常驻轮询或把编码放回 UI 线程。
- **启动器图标按显示尺寸解码**：`FilePathToImageConverter` 的 `ConverterParameter=96` 让 256px 缓存图标按 96px 解码，并按 48 MB / 512 项做 LRU。新增图标使用时不要传 `DecodePixelWidth` 之外的值，也不要去掉上限。
- **语音引擎空闲释放**：语音服务启动后连续 10 分钟无操作会释放模型（实测约 300 MB），下一次按语音键自动重新加载；按住不放时，加载完成后会继续进入录音。`DEVENV_VOICE_IDLE_SECONDS` 可把 10 分钟改成更短的时间用于自检，`DEVENV_DISABLE_VOICE_AUTOSTART=1` 可跳过启动预加载。
- **注入按键**：`DEVENV_ALLOW_INJECTED_HOTKEYS=1` 只用于自动化验证热键链路；默认忽略 `LLKHF_INJECTED`，避免程序自己注入文字时再次触发热键。

## WPF 界面约定

- **WPF 与 WinForms 同名类型必须显式别名**。`DevEnv.Host` 同时开了 `UseWPF` 与 `UseWindowsForms`（后者只为托盘与文件对话框），并已 `<Using Remove="System.Windows.Forms" />`；需要时写 `using Forms = System.Windows.Forms;`、`using WpfClipboard = System.Windows.Clipboard;`，**不要**裸写 `using System.Windows.Forms;`。
- **颜色一律走主题资源**。原生 WPF 界面（Hosts 编辑器、SigXor 浮层）颜色只能用 `Themes/Palette.*.xaml` 里的 key（控件样式已统一用 `DynamicResource`），不要在 XAML 里写死颜色；Vue 界面颜色走 `webui/src/styles/tokens.css` / `theme.css` 的 CSS 变量。原生菜单只用 `Menu*` 这组 key（`MenuForegroundBrush` / `MenuMutedBrush` / `MenuPopupBackgroundBrush` / `MenuPopupBorderBrush` / `MenuHoverBrush` / `MenuSeparatorBrush`），`Palette.Light/Dark` 必须同步定义同名 key。截图 / 取色 / 选区 / 语音浮窗的功能性黑白配色是例外。
- **页面级 XAML 异常是静默的**。视图加载失败不会弹窗，只会整页不显示；排查先看 `文档\FNSoftware\DevEnv\AppData\crash.log`。
- **样式不能跨兄弟类型 `BasedOn`**。WPF 只允许 `BasedOn` 自己或自己的基类；`CheckBox` 与 `RadioButton` 互不为基类，公共部分必须抽到 `ToggleButton` 基样式上。
- **WPF 菜单不能当主菜单**。`Themes/Controls.xaml` 的隐式 `Menu` 样式设了 `IsMainMenu="False"`：Alt 在本程序里是全局键（右 Alt 语音键，语音键也可配置成左 Alt），保留主菜单会让单独按一下 Alt 抬起时把键盘焦点从编辑框移到菜单栏，之后输入的字符被当成访问键吞掉。`Alt + 字母` 访问键不受影响；不要改成 `True`。Vue 菜单栏不依赖 WPF 菜单样式。
