# 首页系统监控参考

> AGENTS.md 的参考文档，覆盖首页系统监控的数据来源、采样节奏、bridge 方法与设置持久化。
> 通用硬性约定见 [AGENTS.md](../../AGENTS.md)。

## 结构

- `webui/src/pages/HomePage.vue`：首页仪表盘。顶部固定标题与刷新 / 显示项入口，下面按「概览 / 处理器 / 内存 / 网络 / 磁盘 / 显卡 / 进程与系统」分页；概览是四张指标卡加六格系统摘要，其余页签只放对应详情，默认 960 × 680 窗口不需要纵向滚动。页签用 `WindowsTabs`，显示项关闭后对应页签自动隐藏并回落到概览。页面底部不放假的数据来源 / 暂停说明条，这些信息属于抽屉或文档。
- `webui/src/components/monitor/GaugeRing.vue`、`Sparkline.vue`：环形进度与趋势线，只负责绘制，不采样。
- `webui/src/utils/monitor.ts`：字节 / 速率 / 运行时长 / GPU 显存等格式化，UI 不写死后端文案。
- `DevEnv.Core/SystemMonitor/Models`：`SystemMonitorSnapshot` 与 `SystemMonitorSettings`。
- `DevEnv.Core/SystemMonitor/Services/SystemMonitorService.cs`：采样入口；`SystemMonitorSettingsStore.cs` 负责配置读写；`SystemMonitorPdh.cs` 读取 PDH 计数器。
- `DevEnv.Core/SystemMonitor/Native/SystemMonitorNative.cs`：Win32 / NT / PDH 声明。
- `DevEnv/WebShell/SystemMonitorStream.cs`：推送泵。宿主侧唯一的采样循环，采完把快照作为 `monitor.snapshot` 事件推给 WebView。

## 数据来源

| 区块 | 来源 |
|------|------|
| CPU 总占用 / 用户 / 系统 | `GetSystemTimes` 差值；kernel 包含 idle，计算时扣除 |
| 每核负载 / 中断 | `NtQuerySystemInformation(SystemProcessorPerformanceInformation=8)` |
| 内存 / 提交 / 缓存 | `GlobalMemoryStatusEx` + `GetPerformanceInfo` |
| 系统盘 / 分区 | `DriveInfo` |
| 磁盘读写 / 活动率 / 延迟 | PDH `PhysicalDisk(_Total)` 英文计数器；第一次采集只建立基线 |
| 网络速率 / 包 / 错误 | `NetworkInterface.GetIPStatistics()` 汇总，网卡身份单独按物理网卡打分选择 |
| GPU | `nvidia-smi --query-gpu=...`；无 NVIDIA 显卡时返回 `null`，前端隐藏 |
| CPU 最忙 / 内存最大 | `NtQuerySystemInformation(SystemProcessInformation=5)`，每 2 秒一次 |
| 进程 / 线程 / 句柄 | `GetPerformanceInfo` |
| 运行时长 / 电池 | `Environment.TickCount64` + `GetSystemPowerStatus` |

## 采样规则

- **推送而不是轮询**：界面激活时调用一次 `monitor.stream.start`，由 `SystemMonitorStream` 在后台按间隔采样并把快照作为 `monitor.snapshot` 事件推出；界面**不要**再用 `setInterval` / `setTimeout` 逐秒调用 `monitor.snapshot`。项目里没有 HTTP / WebSocket 服务，C# → JS 的通道就是 `CoreWebView2.PostWebMessageAsJson`。
- 采样间隔来自设置，可在显示项抽屉改成 0.5 / 1 / 2 / 3 / 5 秒；改间隔走 `monitor.stream.stop` + `monitor.stream.start`，泵内同时把间隔夹到 500–10000ms。
- 每次采样仍在 `Task.Run` 里执行，推送泵不与 WebMessage 线程抢时间；单次采样抛异常只写节流日志（30 秒一条），循环继续。
- 后端用 `lock` 串行化采样；250ms 内重复调用直接返回上一份快照，避免多个入口同时触发昂贵查询。
- GPU 每 3 秒最多调用一次 `nvidia-smi`，进程快照每 2 秒最多一次，其余请求读缓存。
- 首页使用 `keep-alive`：`onDeactivated` 调 `monitor.stream.stop`，`onActivated` 重新开始推送；`visibilitychange` 隐藏时同样停止，回到可见立即恢复。窗口关闭 / bridge 释放时 `SystemMonitorStream.Dispose` 兜底。
- `monitor.snapshot` 仍然保留，只用于「刷新」按钮与自检的一次性取样。
- `NtQuerySystemInformation` 的处理器性能类要求缓冲区长度是结构体大小整数倍，扩容时必须向上取整，否则会一直返回 `STATUS_INFO_LENGTH_MISMATCH`（见 `RoundUp`）。

## 设置

- 显示项：处理器、内存、磁盘、显卡、其他分区、每核负载、网络、进程亮点、系统统计、系统细节、运行信息。
- 刷新频率：500–10000ms，默认 1000ms。
- 配置写入 `文档\FNSoftware\DevEnv\SystemMonitor\settings.json`（camelCase），损坏时回落到默认值；不写 `%LOCALAPPDATA%`。

## Bridge

| 方法 | 返回 |
|------|------|
| `monitor.snapshot` | `SystemMonitorSnapshot`，所有数值保持原始单位 |
| `monitor.stream.start` | `OperationResult`；参数 `{ intervalMs }`，开始 / 更新推送 |
| `monitor.stream.stop` | `OperationResult`；停止推送并释放采样循环 |
| `monitor.settings.get` | `SystemMonitorSettings` |
| `monitor.settings.save` | `OperationResult` |

推送事件名与前端 `EventMap` 的 `monitor.snapshot` 对齐；`WebShellBridge` 用 `PostEventSafe` 把推送切回 UI 线程。`SystemMonitorStream.Start` 幂等，重复调用只更新间隔，不会叠加循环。

## 自检

- `--webui-check` 验证首页渲染、CPU / 内存百分比、四张指标卡与显示项抽屉（11 个开关）；其中「系统监控宿主推送」用 500ms 间隔开流并订阅 `monitor.snapshot`，1.6 秒内至少要收到一次带 CPU 百分比的快照。
- `--webui-full-check` 额外调用 `monitor.snapshot`、`monitor.settings.get` 并保存一次设置，验证内存总量、进程计数与每核数组不为空。
- 单元测试：`SystemMonitorMathTests`、`SystemMonitorSettingsTests`、`SystemMonitorServiceTests`。`SystemMonitorServiceTests` 是原生接口冒烟测试，断言内存、磁盘、进程计数与每核数量。
