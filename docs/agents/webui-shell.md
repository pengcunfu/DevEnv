# Vue 单页壳（主窗口）参考

> AGENTS.md 的参考文档，覆盖主窗口壳、菜单与路由、工具页迁移、文件预览与前端自检。
> 通用硬性约定见 [AGENTS.md](../../AGENTS.md)。

## 入口与窗口

- 入口：托盘单击、「显示主窗口」、二次启动或 `Ctrl+Alt+D` → `WebShellHost.Open()` → `DevEnv/WebShell/WebShellWindow.xaml(.cs)`。
- 主界面是单个 WebView2 承载的 Vue SPA，使用 **WPF 默认窗口标题栏**（`WindowStyle="SingleBorderWindow"`）：程序图标、标题、最小化 / 最大化 / 关闭、拖动与边缘缩放全部由系统标题栏承担，预览模式（`#/preview`）同样保持系统标题栏。系统标题栏文字由 SPA 写入 `document.title`（格式 `燧岚工具箱 · 页面标题`，路由 `afterEach` 更新），`WebShellWindow` 监听 `DocumentTitleChanged` 同步到 `Title`。`MenuBar.vue` 只负责顶部菜单（菜单项与设置 / 帮助，不绘制品牌标识），**不要**再往菜单栏加窗口按钮或恢复无边框自绘标题栏（`FramelessWindowFrame` 已删除）；预览页头部只保留文件操作工具条（返回、上一个 / 下一个、小窗，不提供「旧预览窗」「关闭预览」按钮），按 `Esc` 或系统关闭按钮退出预览（`OnClosing` 里取消真正关闭并 `ExitPreviewMode()`，窗口保留复用）。
- 默认 960 × 680 DIP，首次显示经 `CursorScreen` 居中到鼠标所在显示器工作区，主界面非置顶，失焦不自动收起，`Esc` / Win 键 / 托盘退出才收起。
- 独立窗口只有两个例外：熔岩翻译 `Windows/TranslatorWindow`（`Alt+Space`）与 AI 助手 `Windows/AiChatWindow`（`Ctrl+Alt+I`）。熔岩剪贴板（`Ctrl+Space`）显示主窗口并切到 `#/clipboard`。
- **不要再恢复任何 WPF 启动器、工具窗、设置窗、关于窗或剪贴板窗**。

## 顶部菜单与工具目录

- 首页 `#/` 是系统监控仪表盘（`webui/src/pages/HomePage.vue`）：CPU / 内存 / 系统盘 / 网络四张指标卡、每核负载、提交内存、磁盘读写、GPU、进程亮点、系统计数与运行信息；60 次采样趋势线，显示项与刷新间隔可在右侧抽屉调整。采样走 `DevEnv.Core/SystemMonitor`，界面只用 `monitor.stream.start` / `monitor.stream.stop` 开关宿主推送并监听 `monitor.snapshot` 事件，不再逐秒轮询 bridge；离开首页或窗口隐藏立即停止推送，详见 [system-monitor.md](system-monitor.md)。
- 顶部菜单在 `webui/src/components/chrome/MenuBar.vue`：保留「实用工具」一个工具目录入口，点击进入 `#/catalog/utility` 页面级工具目录（`pages/ToolCatalogPage.vue`）；紧随其后是独立的「语音输入」一级菜单，直接进入 `#/tools/voice-input`，不再放在实用工具目录里。目录页页签按 `catalog.get` 返回的分组渲染「实用工具」（8）「系统维护」（13）「系统工具」（Windows 管理程序）；「监控」分类（网络 / 进程 / 服务监控、端口管理、网络测速）与从实用工具拆出的系统小工具都归入「系统维护」，窗口入口分类留在「实用工具」。点击卡片执行工具动作；**不再使用下拉浮层**。
- 其后是「开发环境」「熔岩环境」两个一级菜单（点击直接进入对应工作区路由），右侧是「设置」「帮助」。内容区、21 个工具、设置、关于、剪贴板页与文件预览都是 SPA 路由。
- 工具目录：C# 侧 `DevEnv/Infrastructure/ToolCatalog.cs` 的 `Groups`（`utility` / `maintenance`，`ShowInMenu` 决定是否在顶部菜单出按钮）供 bridge 的 `catalog.get` 使用，「系统工具」分组由 `WebShellBridge.BuildSystemGroup` 追加；前端菜单与懒加载路由在 `webui/src`。开发环境 / 熔岩环境固定为 `#/devenv` / `#/lava`。
- **新增工具**要同时更新：`ToolCatalog.Groups`（目录页签与菜单）、`WebShellBridge.MigratedToolRoutes`（id → 路由）、Vue 路由与页面，并在 `--webui-full-check` 里补一条工具页检查。`catalog.get` 对已迁移项返回 `action="route"` + `route`，`MenuBar` 直接 `router.push`。
- **不要再恢复 `ToolWindowHost`、`ToolWindow`、独立工具窗或 WPF 内容区**。工具页与 bridge 的映射见 `webui/src/tools/` 与 `WebShellBridge.MigratedToolRoutes`。

## WiFi 密码查看器

WxImage / WxMusic / WxVideo 三个媒体工具已移除（2.3.x），图片、音频、视频的查看与播放统一由空格预览（`#/preview`）承担，见下方「迁移状态」P5；JSON 格式化器、WxNote 记事本、文本对比也已移除（2.3.25）。WiFi 密码查看器仍是 SPA 路由（`#/tools/wifi-password`），界面在 `webui/src/tools/`，逻辑在 `DevEnv.Core`（WiFi 扫描 `Wifi/`、文本读写 `TextTools/`）与 bridge 的 `text.read` / `files.writeText`（文件预览歌词读取与 WiFi 密码导出复用）；音频视频文件通过 `files.local` 的 Range 响应交给 HTML5 `<audio>/<video>`。

不再有内嵌 C++ exe、`BundledTools` 或 `scripts/build-bundled-tools.ps1`；旧 `WiFiPasswordViewer/` 与 `WxMedia/` 目录已在迁移完成后删除。新增 / 删除这类工具要同时改 `ToolCatalog.UtilityDefinitions`、`WebShellBridge.MigratedToolRoutes`、Vue 路由与页面，并补 `--webui-full-check` 工具页检查。

## 窗口与启动行为

- **多屏跟鼠标**：主窗口、旧预览回退窗等在**首次显示**时经 `CursorScreen` 居中到鼠标所在显示器工作区，不要用 `SystemParameters.WorkArea`（只描述主屏）或 `CenterScreen`。已可见的窗口不要强行挪位置；有可见 Owner 的模态框继续 `CenterOwner`。
- **启动时预热**：`App.OnStartup` 在 `DispatcherPriority.ApplicationIdle` 调 `WebShellHost.PrewarmAsync()`，临时把窗口移到虚拟屏外并设 `ShowInTaskbar=false`、`ShowActivated=false`，**保持可见**直到 SPA 握手完成；`ShowAndActivate` 再把窗口挪回光标所在屏居中、恢复任务栏 / 激活属性并 `Activate()`。标准标题栏窗口不支持 `Window.Opacity` 透明，也不能预热后 `Hide()` 再 `Show()`（DWM / WebView2 会先露出旧帧或白屏，表现为启动闪一下）。**不要**给主窗口加 `Deactivated` 或窗口外点击钩子来自动隐藏。

## 快捷方式数据与开始菜单同步

- `data.json` 的 `LauncherLayout`、`NativeAtomList` / `FolderAtomList` / `WebAtomList` 仍保留，供旧数据兼容与开始菜单 / 快速访问同步使用，但界面已经全部移除，不要再恢复排序、分组、框选或添加按钮。
- `ShortcutService.EnsureStartMenuShortcuts` 仍可能在首次真实启动时后台补建受管开始菜单快捷方式。
- `StartMenuService` / `QuickAccessService` 的读写与对账逻辑保留在 `DevEnv.Core`，不再有 WPF 界面入口；Shell COM 必须在 STA 线程调用，读不到列表时跳过本次对账、绝不据此删数据。

## DEVENV_START_PAGE 调试路由

`DEVENV_START_PAGE` 经 `WebShellHost.RouteForStartPage` 转到 SPA：

- `devenv` / `lava` 进入工作区；
- `network|processes|services|ports|speed|net-repair|arp-guard|hosts|hash|codec|file-tools|disk-cleaner|image|startup|context-menu|regex|batch-rename|color|sysinfo` 进入对应工具路由；
- `settings` / `about` 进入对应页面；
- `tools|builtin|utility` 进入 `#/catalog/utility` 工具目录页，`maintenance` / `system` 分别进入对应页签（旧 `builtin` 参数保留兼容，前端路由也重定向到 `#/catalog/utility`）。

旧壳探针 `--shortcuts-check` / `--windows-check` / `--settings-check` 已删除；参数仍被识别但只写一条“请使用 --webui-full-check”的报告并退出。

## 前端构建、嵌入与 bridge

- `webui/` 是 Vue 3 + Vite + TypeScript + Pinia + Element Plus 单页；`make build` 会先构建它，`DevEnv.csproj` 把 `webui/dist` 以 `LogicalName="webui/..."` 嵌入 exe，运行时由 `DevEnv/WebShell/WebUiAssets.cs` 按内容指纹解压到 `文档\FNSoftware\DevEnv\AppData\WebShell\WebUI\{hash}`。日常 `make run` 不构建 webui：`scripts/run-dev.ps1` 启动 `webui/` 的 Vite 开发服务器（`npm run dev`），通过 `DEVENV_WEBUI_URL` 让宿主加载它并跳过嵌入资源映射，前端改动热更新；`DEVENV_WEBUI_URL` 同时被 `WebShellWindow.BuildUrl` / `IsAppUri` 与 `WebShellBridge.IsTrustedOrigin` 认可为可信来源。
- 默认入口：从 2.0 起默认启动 Vue 单页壳；`--legacy-shell` 或 `DEVENV_SHELL=legacy` 回退旧 WPF 壳，`--webui` / `DEVENV_SHELL=web` 仍保留为显式强制。单页通过 `DevEnv/WebShell/WebShellBridge.cs` 的 WebMessage JSON-RPC 调用 `DevEnv.Core`，不恢复 HTTP API。
- 整个进程有两个常驻 WebView2：主窗口承载 SPA，熔岩翻译与 AI 助手两个独立窗承载外站（两者都用 WPF 默认窗口标题栏，标题随站点切换写入 `Title`；站点图标排放内容区顶部一行，国内 / 国际两组只用分隔线隔开、不显示文字标签；关闭窗口只隐藏并保留 WebView 页面（再次打开不重新加载），程序退出时才释放控件）。翻译站点目录在 `DevEnv.Core/Translator/Models/WebTranslateSite.cs` 的 `WebTranslateCatalog`，新增站点必须填 `Group` / `Badge` / `Color`（图标排显示短标识与品牌色圆点，`WebTranslateCatalogTests` 会校验）；两个图标列表共享单选语义。截图 / OCR / 取色 / 语音浮层保持原生。
- 设置三页签已迁到 Vue：`SettingsPage.vue` + `GeneralTab` / `HotkeysTab` / `ServiceTab`；语音输入（语音键、引擎 / 语言 / 行为、服务启停）在顶部菜单「语音输入」工具页 `VoiceInputToolPage.vue`；快捷键用宿主 `HotkeyCaptureService`（临时 `WH_KEYBOARD_LL`，录制期间 `HotkeyCaptureState` 挂起全局热键），服务 / 模型 / 组件操作走 `sigxor.*` bridge，下载与安装用后台任务 + 进度事件。
- 页签统一用 `components/ui/WindowsTabs.vue`（Windows 10 风格：选中项深色文字 + 蓝色下划线，悬停浅灰底，底部 1px 基线）。设置页、熔岩环境与各工具页都通过它渲染 `el-tab-pane`；**新页面不要再直接写 `el-tabs`**，也不要复制这套外观 CSS。

## 迁移状态（P2–P5）

- P2–P3 已迁移全部工具（表单 / 文件工具 + 进程 / 服务 / 网络 / 端口 / 测速 / 断网修复 / ARP + WiFi 密码查看器），页面在 `webui/src/tools/`，按路由懒加载。原 WxMedia 三件套（图片 / 音乐 / 视频）已并入文件预览并删除独立工具页；JSON 格式化器、WxNote 记事本、文本对比已删除。
- P3 已迁移开发环境（`#/devenv`，`DevEnvWorkspace.vue`）与熔岩环境（`#/lava`，`LavaWorkspace.vue`）；P4 已迁移剪贴板（`#/clipboard`），`Ctrl+Space`、托盘「熔岩剪贴板」与 bridge `clipboard.open` 都显示主窗口并切到该路由，**不要恢复 WPF `ClipboardWindow`**。
- P5 已迁移文件预览：空格预览 / 文件关联经 `ShellPreviewService` → `WebShellHost.ShowPreview` 复用主窗口进入 `#/preview`；Bridge 为 `preview.current/close/load/markdown/saveText/saveHex/toggleSmall/openLegacy`。
- 文本（可编辑保存）、图片（缩放拖动、旋转、1:1 实际大小、双击切换、全屏）、SVG、PDF、音视频、字体、CSV、Markdown（源码 / Markdig 渲染）、网页、压缩包、二进制（可编辑）、文件夹与 Office（`@vue-office/docx` / `excel` / `pptx`，字节走 `files.local`）都在 SPA 内完成；「小窗」由宿主保存几何后置顶缩到鼠标屏右上角，进入小窗前会临时放宽 `MinWidth` / `MinHeight` 并在还原时恢复（否则会被主窗口最小尺寸夹回）。音频是自绘播放卡（进度 / 音量、上一首 / 下一首走预览队列、播放完自动切下一个、读同名 `.lrc` 高亮当前行、空格播放暂停）；视频支持双击与按钮全屏、空格播放暂停；图片工具条提供缩放百分比、适应 / 1:1、左右旋 90° 与全屏，滚轮缩放、拖动、双击切换实际大小。
- 文件夹预览是 VS Code 风格的双栏布局：左侧 `webui/src/components/preview/FileTreeNode.vue` 递归文件树按需展开（每次展开用 `preview.load` 读取子目录，单目录最多渲染 500 项），右侧复用原有预览视图显示选中文件；树顶部提供上级 / 刷新 / 在资源管理器中打开（`shell.openFolder`）。旧 `office-preview.html/js` 仅供旧 WPF 回退。
- `files.local` 的 206 响应必须用限长流（`RangeReadStream`），WebView2 会读完整个传入的 Stream，不认 `Content-Length`。

## 自检

```bash
DevEnv.exe --webui-check %TEMP%\webui.txt
DevEnv.exe --webui-full-check %TEMP%\webui-full.txt
DevEnv.exe --aichat-check %TEMP%\aichat.txt
```

- `--webui-check` 覆盖窗口 / Bridge / 菜单 / 工具目录页 / 设置四页签 / 关于页 / 主题 / RPC / `files.local` Range / 翻译站点目录 / JS 未捕获错误。
- `--webui-full-check` 会额外初始化 SigXor，读取真实设置与服务状态、验证设置保存往返，用 `SendInput` 注入 `Ctrl+Alt+F10` 验证快捷键录制，并检查全部工具页、开发 / 熔岩工作区、剪贴板与文件预览（文本预览 / 保存、图片 / CSV / 二进制 / 压缩包 / PDF / SVG / 音频 / 字体 / Office / 文件夹类型，以及 Office 组件实际渲染），还有 `files.list` 文件夹列表、监控快照、断网适配器 / 历史、ARP 状态、系统工具图标地址与 AI 助手菜单入口（当前 128 项 PASS）。
- AI 窗口本身由 `--aichat-check` 单独覆盖。
