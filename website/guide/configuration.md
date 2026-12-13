# 配置说明

配置文件位于用户文档目录：**`文档\FNSoftware\DevEnv\`**（`FNSoftware` 为软件提供商，`DevEnv` 为程序目录）。

程序运行缓存也在这里的 `AppData\` 子目录：`Components\`（Office / OCR / 语音组件）、`BundledResources\`（图标与内置模板）、`WebShell\`（Vue 单页缓存）、`WebView2\` 与 `SigXor\`（浏览器缓存和预览资源）、`Updates\`（更新暂存）以及 `crash.log` / `startup.log` / `updater.log`。程序不再向 `%LOCALAPPDATA%\DevEnv` 写数据；旧版本留下的该目录会在启动时自动迁入 `AppData\`。

旧版若仍在 `文档\FNSoftware\DevBox\`，首次启动会把 `data.json` / `icons` 迁入新目录。

## data.json

主程序业务数据与偏好（`Config` 段）都在这里，由程序维护。**不建议手动编辑**，除非备份后用于迁移或恢复。偏好设置示例：

```json
{
  "Config": {
    "TrayIcon": true,
    "SelfStarting": false,
    "BaseEnvPath": "D:\\ProgramBox\\env",
    "Language": "zh-CN",
    "DarkMode": false
  }
}
```

| 字段 | 类型 | 说明 |
|------|------|------|
| `TrayIcon` | bool | 启用托盘；主窗口按 `Esc` / `Win` 键收起后驻留托盘后台运行 |
| `SelfStarting` | bool | 是否开机自启（写入注册表 Run 项） |
| `BaseEnvPath` | string | 开发环境根目录 |
| `Language` | string | 界面语言，如 `zh-CN` |
| `DarkMode` | bool | 深色模式 |
| `ShowWindowHotkey` | string | 显示主窗口的全局组合键，默认 `Ctrl+Alt+D` |
| `ClipboardHotkey` | string | 全局打开熔岩剪贴板的组合键，默认 `Ctrl+Space` |
| `TranslatorHotkey` | string | 全局打开熔岩翻译的组合键，默认 `Alt+Space` |
| `AiChatHotkey` | string | 全局打开 AI 助手的组合键，默认 `Ctrl+Alt+I` |
| `DevServiceView` | string | 开发环境页的视图模式：`table`（表格）或 `card`（卡片），由页面「视图」菜单切换并自动保存 |

修改后重启应用生效。`SelfStarting` 开启/关闭会同步系统启动项。快捷键建议在「设置 → 快捷键」页修改，保存后立即重新注册；手工编辑 `data.json` 的快捷键字段后需重启。

### DevServiceList

「开发环境」页的服务列表，由界面添加 / 编辑 / 移除，也可在 data.json 中手工迁移。示例：

```json
{
  "DevServiceList": [
    {
      "Id": "5f0c1c2a8b3d4e5f",
      "Name": "前端开发服务器",
      "WorkingDirectory": "D:\\work\\web",
      "StartCommand": "npm run dev",
      "StopCommand": "",
      "ProcessName": "node"
    }
  ]
}
```

| 字段 | 类型 | 说明 |
|------|------|------|
| `Id` | string | 条目唯一标识；留空时会自动生成 |
| `Name` | string | 显示名称 |
| `WorkingDirectory` | string | 工作目录；留空时使用用户数据目录 |
| `StartCommand` | string | 启动命令，通过 `cmd /c` 执行 |
| `StopCommand` | string | 可选，停止命令；留空时直接结束进程树 |
| `ProcessName` | string | 可选，进程名（不含 `.exe`）；留空时会从启动命令推断，并按工作目录校验；npm / node / python 等共享进程建议手动填写 |

服务的标准输出与错误输出会实时写入 `文档\FNSoftware\DevEnv\logs\`，文件名形如 `<服务名>-<Id>.log`，每次启动重新写入；页面上的「日志」按钮打开同一份内容的实时日志视图。

同目录下的 `config.json` 属于熔岩环境模块（下载路径等），与主程序 `data.json` 分开。熔岩的镜像清单另存为同目录的 `mirrors_config.json`，可直接编辑，详见 [下载与环境](./lava/download.md#自定义镜像清单)。

AI 助手的站点偏好单独存放：`文档\FNSoftware\DevEnv\AiChat\config.json`，记录上次使用的站点与各站点上次访问地址，与主程序 `data.json` 分开。

首页系统监控的显示项与推送间隔存放在 `文档\FNSoftware\DevEnv\SystemMonitor\settings.json`；删除该文件或改坏后，首页会回到默认的 11 项全开与 1 秒推送。

迁移到新机器时：

1. 复制 `文档\FNSoftware\DevEnv\` 下的 `data.json`、`config.json`、`mirrors_config.json` 以及 `icons`（及熔岩的 `apps` / `cache` 如需保留）
2. 根据新机器路径调整 `BaseEnvPath` 与各条目的可执行文件路径

## 备份建议

定期备份 `文档\FNSoftware\DevEnv\` 下的 `data.json` 与 `config.json`。升级安装只需覆盖程序文件，用户数据不受影响。
