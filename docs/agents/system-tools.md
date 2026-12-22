# 工具路由与系统维护参考

> AGENTS.md 的参考文档，覆盖 21 个工具的路由约定，以及右键菜单、断网修复、ARP 防护三个系统工具的实现约束。
> 通用硬性约定见 [AGENTS.md](../../AGENTS.md)。

## 工具路由

- 21 个工具全部是 SPA 路由（`#/tools/<id>`），按路由懒加载；设置、关于、剪贴板、预览同样是路由。顶部菜单保留「实用工具」目录入口与独立的「语音输入」一级菜单（直达 `#/tools/voice-input`，不在实用工具目录里）；实用工具目录进入 `#/catalog/utility`，页签切换「实用工具」（8）/「系统维护」（13）/「系统工具」（Windows 管理程序），「监控」分类（网络 / 进程 / 服务监控、端口管理、网络测速）与系统小工具都在「系统维护」下，窗口入口分类留在「实用工具」。
- **不要再恢复 `ToolWindowHost`、独立工具窗或 WPF 内容区**。工具页与 bridge 的映射见 `webui/src/tools/` 与 `WebShellBridge.MigratedToolRoutes`。
- 新增工具：在 `ToolCatalog`（菜单目录）、`WebShellBridge.MigratedToolRoutes`（id → 路由）与 `webui/src/router` 增加条目，并新建 Vue 页面；`--webui-full-check` 会自动检查所有已迁移工具页。
- `HostCallbacks.OnShowDevelopmentWindow` / `OnShowMonitorWindow` 仅作兼容：分别打开 `#/devenv` 与 `#/tools/network`。

## 右键菜单管理

右键菜单管理分「已有菜单」「自定义项」两页。

- 已有菜单读取 HKCR 的 `*` / `Directory` / `Directory\Background` / `DesktopBackground` / `AllFilesystemObjects` 下 `shell` 与 `shellex\ContextMenuHandlers`。
- 命令项通过 HKCU 影子键写 `LegacyDisable` 禁用；COM 扩展通过 `HKCU\Software\Microsoft\Windows\CurrentVersion\Shell Extensions\Blocked` 写 CLSID 禁用，均不需要管理员。
- 删除前用 `reg export` 备份到 `文档\FNSoftware\DevEnv\ContextMenu\backups\`；HKLM 项走提权子进程。
- 自定义项作用域是文件 / 文件夹 / 文件夹空白处 / 桌面，分别对应 `*` / `Directory` / `Directory\Background` / `DesktopBackground`；不要把桌面写成 `Directory\Background`。

## 断网修复（`net-repair`）

- 入口在工具目录的「系统维护」页签。
- 诊断（网卡 / 网关 / 外网 / DNS / 代理 / Hosts / 劫持）只读；修复按需提权：普通权限下由 `DevEnv.exe --network-repair-apply <请求文件>` 子进程执行 `netsh` / `powershell` / `sc.exe` 并回写 JSON 结果，主程序不整体提权。
- Hosts 清理先备份到 `文档\FNSoftware\DevEnv\NetworkRepair\hosts\`，历史在 `history.json`。
- Winsock / TCP-IP 重置需要在结果里标记「重启后生效」。
- 自检由 `--webui-full-check` 覆盖（适配器、历史与自动诊断）。

## ARP 防护（`arp-guard`）

- 入口在工具目录的「系统维护」页签，是自研的 ARP 欺骗检测与静态绑定防护。
- `DevEnv.Core/ArpGuard/{Models,Native,Services}` 用 `GetIpNetTable` 读取 IPv4 ARP 表，用 `CreateIpNetEntry` / `SetIpNetEntry` / `DeleteIpNetEntry` 写静态条目（需要管理员），用 `SendARP` 做网关探测与 /24 扫描。
- `ArpTableAnalyzer` 是纯逻辑，比对网关基线（`settings.json` 的 `Gateways`）与静态绑定，识别网关 MAC 变化、绑定被改写、同一 MAC 多 IP、组播 / 空 MAC 等。
- 监控由 `ArpGuardService` 的后台循环执行（随程序启动按 `AutoStart` 开启，只读不写）；写静态条目在普通权限下走 `DevEnv.exe --arp-guard-apply <请求文件>` 提权子进程，不做整程序提权。
- 网关 MAC 首次监控时自动记为基线（网关 MAC 同时对应其他 IP 时不记），路由器更换后用页面里的「重新学习网关基线」更新。
- 数据目录 `文档\FNSoftware\DevEnv\ArpGuard\`（`settings.json` / `events.json`）；托盘气泡经 `HostCallbacks.OnArpThreatDetected`。
- 只做轮询 ARP 表与静态绑定，不抓包、不装驱动，IPv4 专用。自检由 `--webui-full-check` 覆盖。
