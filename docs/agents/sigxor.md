# SigXor 模块（文件快速预览 / 语音输入 / 截图 OCR 取色）

> AGENTS.md 的参考文档，覆盖 SigXor 模块的目录、基础设施、快捷键、预览能力与自检。
> 修改该模块前先读本文；通用硬性约定见 [AGENTS.md](../../AGENTS.md)。

## 目录与命名空间

原 SigXor 独立应用已并入本仓库，代码保留原结构但**命名空间与目录已改写**：

| 位置 | 内容 |
|------|------|
| `DevEnv.Core/SigXor/` | 纯逻辑：HexDocument、文件类型识别、编码检测、Office / RTF / ODF 解析、CSV 解析、Markdown 渲染、快捷键与屏幕几何。命名空间 `DevEnv.Core.SigXor.*` |
| `DevEnv/SigXor/` | WPF 界面与系统能力：预览浮窗、语音输入、截图 / OCR / 取色。命名空间 `DevEnv.Host.SigXor.*` |
| `DevEnv/SigXor/SigXorHost.cs` | **模块装配入口**。原 SigXor 的 `App` 已改造为此类：不再继承 `Application`、不再自带托盘 / 单实例 / 独立入口（这些统一由 `DevEnv.Host.App` 提供），只保留模块自己的接线与生命周期 |
| `DevEnv/SigXor/SigXorStyles.xaml` | 原 `App.xaml` 里的 `EngineToggle` 样式，已改为 `ResourceDictionary` 并入主 `App.xaml` |
| `DevEnv.Tests/` 根目录 | SigXor 的 12 个测试文件（`namespace DevEnv.Tests.SigXor`），与 DevEnv 原有测试同工程 |

## 基础设施与宿主接线

- **不要再引入第二套基础设施**。托盘、单实例、自启动、更新、异常日志一律用 DevEnv 现有的（`TrayIconHost`、`SingleInstance`、`AutostartHelper`、`CoreServices.Update` + `DevEnv.Core/Updates`）。SigXor 自带的 `TrayIconService` / `SingleInstanceService` / `Updater` / `App` / `Program` 是未接线的遗留代码，**已删除**，不要接回去；模块的更新窗口只能包装 `CoreServices.Update`。
- 模块要暴露能力给宿主，走 `DevEnv.Core.HostCallbacks`（`OnOpenFilePreview` / `OnOpenScreenshot` / `OnOpenSigXorSettings` / `OnOpenSigXorUpdate`），不要在 Core 里直接碰 UI。
- SigXor 的数据目录仍是 `文档\FNSoftware\SigXor`（与 DevEnv 的 `文档\FNSoftware\DevEnv` 并存），旧版 SigXor 配置与模型在首次启动时自动迁移。
- **开机自启只有一个开关**：DevEnv「设置 → 常规」里的 `SelfStarting`（data.json）是唯一事实来源，落盘到注册表 `HKCU\...\Run`。SigXor 的设置页里**不再有**同名勾选框（已并入宿主设置对话框），需要改自启就去宿主的「常规」页签。
- **设置全部在 Vue 设置页**：`webui/src/pages/SettingsPage.vue` 的平铺三页签「常规」「快捷键」「服务与模型」，数据经 bridge 的 `settings.*` / `sigxor.settings.*` / `sigxor.service.*` / `sigxor.component.*` / `sigxor.model.*` 读写。旧 WPF 设置窗、`SettingsDialogHost`、`HotkeysSettingsView` 与 SigXor 的三个设置视图已删除，不要再恢复。**「关于与帮助」是 SPA 的 `#/about` 路由**，从顶部菜单「帮助」进入。主窗口顶部菜单与状态栏都在 Vue 里（`MenuBar.vue` / `StatusBar.vue`），不要再造 WPF 菜单 / 设置框。
- **语音输入界面是顶部菜单「语音输入」工具页**（`webui/src/tools/VoiceInputToolPage.vue`，路由 `#/tools/voice-input`，不再放在实用工具目录里）：原设置页的语音引擎 / 语言 / 行为 / 长按阈值 / 输入延迟、语音输入键选择、语音服务状态与启停都合并到这里，不要再恢复设置里的「语音与截屏」页签、`VoiceTab.vue` 或 `ServiceTab` 的语音服务卡片。
- **快捷键统一在「设置 → 快捷键」**：显示主窗口 / 熔岩剪贴板 / 熔岩翻译 / AI 助手由 `GlobalHotkeys` 通过 `RegisterHotKey` 注册（`data.json` 的 `Config.ShowWindowHotkey` / `Config.ClipboardHotkey` / `Config.TranslatorHotkey` / `Config.AiChatHotkey`，默认 `Ctrl+Alt+D` / `Ctrl+Space` / `Alt+Space` / `Ctrl+Alt+I`）；`Ctrl+Space` 显示主窗口并切到 `#/clipboard`，`Alt+Space` 唤起独立翻译窗 `Windows/TranslatorWindow`，`Ctrl+Alt+I` 唤起独立 AI 助手窗 `Windows/AiChatWindow`（带 Win 修饰且被系统占用时用低级键盘钩子兜底）；语音输入键在「语音输入」工具页修改，截屏组合与文件预览打开 / 关闭键在「设置 → 快捷键」页修改。全局组合键用 `HotkeyRecorderBox` 录制，录制期间 `HotkeyCaptureState` 会挂起 `GlobalHotkeys`；常规页保存走 `SettingsService.SaveGeneral`，快捷键页走 `SaveHotkeys`，两者不得互相覆盖。

## 全局键盘钩子

- SigXor 用自己的 `GlobalHotkeyService`（`WH_KEYBOARD_LL`，处理预览键 / 关闭键 / 语音键 / 反引号），与 DevEnv 的 `RegisterHotKey` 体系**并存但不冲突**（前者管预览与语音，后者管显示窗口、熔岩剪贴板与熔岩翻译）。
- 多个 SigXor 功能共用一个钩子时靠 `GlobalHotkeyRouter` 的**优先级**排序：截图 300 > 语音 200 > 预览 100。
- 快捷键录制期间 `HotkeyCaptureState.IsCapturing` 为 true，路由直接放行按键，避免录制时触发截图 / 语音 / 预览。
- 钩子分发前用 `ShortcutDefinition.NormalizeModifierKey` 把通用 `VK_MENU` / `VK_CONTROL` / `VK_SHIFT` 按 `LLKHF_EXTENDED` 修正成左右专用码（右 Alt 语音键依赖这一点）。
- 语音键在引擎未运行时会自动启动 / 唤醒，不要改成只提示用户去设置页；加载期间已松开的单击记在 `_pendingToggleStart`，引擎就绪后直接进入录音；语音键按住期间按下其它键（右 Alt + 空格等组合键）要标记为 chord，松开时不得触发单击录音。
- 自动启动 / 唤醒加载期间不要重复发起 `WakeFromIdleAsync`（`_wakingFromIdle` 与 `_starting` 双重判断）：重复唤醒会递增 `_wakeToken`，首个启动完成后会误判为「被手动停止」并立刻 `StopService`，表现为刚按下语音键没反应。
- 语音键相关错误必须用 `NotifyError` 提示，不受 `Ui.ShowNotifications` 开关抑制；按了键完全没反馈时用户只会以为快捷键失效（例如没接麦克风、组件或模型缺失、引擎启动失败）。`AudioCapture.StartRecording` 在 `WaveIn.DeviceCount` 为 0 时抛出明确的「未检测到可用的录音设备」提示。

## 自检探针

SigXor 有 33 个 XAML（7 个窗口 + 15 个预览视图 + 7 个 WebView2 宿主，另有 3 个设置视图与 `SigXorStyles`），而 WPF 的 XAML 异常是静默的，靠肉眼点菜单不可靠。改动模块后跑：

```bash
DevEnv\bin\Release\net10.0-windows\DevEnv.exe --sigxor-check %TEMP%\sigxor.txt
```

三组探针：窗口 / 视图能否加载、预览内容能否渲染、深浅主题切换是否生效。单个探针也有独立开关：`--sigxor-smoke` / `--sigxor-preview-smoke` / `--sigxor-theme-smoke`。设置页的四个页签由 `--webui-check` 覆盖；旧的 `--settings-check` 已删除。

## 预览内容类型

**预览内容类型共 13 种**（`ContentKind`）：Text / Code / Image / Svg / Archive / Csv / Font / Document / Markdown / WebPage / Audio / Video / Pdf / Binary。新增类型要同时改 `DevEnv.Core/SigXor/FileTypeDetector.cs` 与 `DevEnv/SigXor/ViewModels/PreviewViewModel.cs` 的分发，并补一条预览探针用例。

## 文件夹预览

文件夹不进入 `ContentKind` 分发，`PreviewViewModel.LoadFolderAsync` 直接创建 `FolderContentViewModel`，由 `FolderView` 渲染目录导航（后退 / 前进 / 上级 / 刷新 / 路径输入 / 在资源管理器中打开）、文件列表与状态栏；双击或回车文件夹进入下级目录，双击或回车文件通过 `ShellPreviewViewModel.AppendFiles` 追加预览历史后打开，窗口左右箭头可以返回文件夹。`ShellPreviewWindow` 在焦点位于 `ListView` 时不拦截方向键，交给列表自己导航。`ShellPreviewWindow.xaml` 必须为 `FolderContentViewModel` 保留 `DataTemplate`（缺了会退化成 VM 的类名文本，`--sigxor-smoke` 有断言）。

## 空格预览与浏览历史

- `DevEnv.Core/SigXor/PreviewHistory.cs` 在窗口打开期间去重保留预览过的文件，`ShellPreviewViewModel` 用它的 `MovePrevious` / `MoveNext` 提供 `Previous` / `Next`，标题栏左右箭头、`←` / `→` 与原来的 `↑` / `↓` 共用。
- 标题栏「小窗」按钮会保存当前几何后置顶并缩到屏幕右上角，点「还原」恢复大小与位置，小窗期间收起键盘提示与置顶按钮。
- 窗口已打开时在资源管理器或桌面换选文件再按空格会追加预览并保留原队列，选中项没变才按「再按一次空格关闭」处理（`ShellPreviewService._lastSelectionKey`）。
- 预览 / 关闭快捷键都是单键，`OnKeyPressed` 在 `Alt` / `Ctrl` / `Win` 按下时必须直接放行，否则低级键盘钩子会吞掉 `RegisterHotKey` 注册的 `Alt` + 空格（熔岩翻译）等组合键。
- 资源管理器选中项走 `ExplorerSelectionService`（Shell.Application）：Win11 多标签下同一 HWND 对应多个标签页对象，必须按 z 序找当前标签页的 `ShellTabWindowClass` 宿主，再用 `IShellBrowser.GetWindow` 匹配对应标签页，不能取第一个匹配项。
- 桌面选中项走 `DesktopSelectionService`（`SHELLDLL_DefView` 下的 `SysListView32`，跨进程读写 `LVITEM`，再按桌面目录回查省略的扩展名）；`InputFocusClassifier.IsDesktopClass` 判断 `Progman` / `WorkerW` / `SHELLDLL_DefView`。

## 资源与主题

- **webassets 是嵌入 exe 的资源**（`EmbeddedResource` + `LogicalName="webassets/..."`），运行时由 `DevEnv/SigXor/WebAssets.cs` 按内容指纹解压到 `文档\FNSoftware\DevEnv\AppData\SigXor\WebAssets\{指纹}`。**不要**改成复制到输出目录——WebView2 的虚拟主机映射只接受真实目录。
- **语法高亮配色跟随主题**（`SyntaxHighlightingService`）：深色主题用 VS Code Dark，浅色主题用 VS Code Light，`ThemeManager.ThemeChanged` 触发后重新注册定义，已打开的 `TextView` 重新取一次定义并刷新。`TextView` 的编辑器底色 / 前景 / 行号颜色必须走 `DynamicResource`（`SurfaceBrush` / `TextPrimaryBrush` / `TextMutedBrush`），**不要写死深色**，否则浅色主题下会是一块黑底。
- 文本预览支持 `Ctrl` + 鼠标滚轮缩放字号（`PreviewTextZoom`，8 到 72），缩放值在会话内沿用，新建文本 / Markdown / 网页源码视图时用 `PreviewTextZoom.Resolve(设置字号)` 取实际字号；在设置里保存新的默认字号后调用 `PreviewTextZoom.Reset()`。
- **Markdown 与本地网页预览默认进入源码视图**（`MarkdownContentViewModel.UseRendered` / `WebContentViewModel.UseRendered` 默认 false，渲染在工具条按需切换，Markdown 的 Markdig 也只在切到渲染时执行），不要把它改回默认渲染。其余界面颜色同样一律走 `DynamicResource`。
- **截图 / 取色 / 选区 / 语音浮窗里的黑白配色是功能性颜色**，必须保持不透明与高对比，不随主题变化（`scripts/theme-sigxor-xaml.ps1` 已把它们列为例外）。

## 截图浮层

- 选区遮罩 `RegionSelectorWindow` 必须是**非 `AllowsTransparency`** 的普通无边框窗口：透明窗口会强制 WPF 软件渲染全屏遮罩，拖选明显卡顿；选区外压暗靠四个半透明矩形叠在截图底图上实现，不依赖窗口透明。拖选中的鼠标移动经 `CompositionTarget.Rendering` 合并到每帧执行一次。
- 选区确认时先显示预览窗与工具条再关闭选区窗，避免中间露出未遮罩桌面；预览窗与工具条在选区窗显示后利用空闲时间只构造不显示（预建），省掉松手瞬间的 XAML 构建耗时。预建但从未 `Show()` 的窗口没有 HWND，清理时要跳过 `Close()`。
- 工具条 `ScreenshotToolbarWindow` 是深色胶囊 + 线性图标；它和选区 / 取色 / OCR / 语音浮窗的配色都是功能性颜色，不随主题切换（`scripts/theme-sigxor-xaml.ps1` 已列为例外）。

## 合并上游 SigXor 版本

`scripts/merge-sigxor.ps1`（搬运）+ `scripts/rewrite-sigxor-namespace.ps1`（改写命名空间）+ `scripts/verify-sigxor-merge.ps1`（逐字校验）。合并 SigXor 新版本后跑一次 verify，确认「除预期的宿主适配外与源仓库逐字一致」。
