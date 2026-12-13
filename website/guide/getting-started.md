# 快速开始

## 下载与安装

1. 打开 [GitHub Releases](https://github.com/pengcunfu/devenv.cn/releases/latest)
2. 选择下载方式：
   - **安装版（推荐）**：`DevEnv-<ver>-win-x64-setup.exe`，按向导安装到当前用户目录（`%LOCALAPPDATA%\Programs\DevEnv`），无需管理员权限
   - **便携版**：`DevEnv-<ver>-win-x64.zip`，解压到任意可写目录（例如 `D:\Tools\DevEnv`）
3. 目标机安装 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)（程序不携带运行时；安装程序会检测并提示）
4. 从开始菜单、桌面快捷方式或解压目录运行 `DevEnv.exe`；开始菜单里同时有「燧岚开发盒子」与「DevEnv」两个入口，按任一名称搜索都能找到

> 当前版本 **v2.3.0**：[安装程序](https://github.com/pengcunfu/devenv.cn/releases/download/v2.3.0/DevEnv-2.3.0-win-x64-setup.exe) · [便携包](https://github.com/pengcunfu/devenv.cn/releases/download/v2.3.0/DevEnv-2.3.0-win-x64.zip)。

::: tip
安装版与便携版都支持应用内更新：打开主窗口菜单「帮助 → 关于与帮助」可检查并自动升级；Office 结构化预览、OCR 与语音引擎在第一次使用或「设置 → 服务与模型」中按需下载。
:::

## 运行

解压后运行 `DevEnv.exe`（进程名 `DevEnv`）。启动后直接显示**主窗口**——单个 WebView2 承载的 Vue 单页界面；收起后驻留托盘，可用单击托盘图标、右键「显示主窗口」或 `Ctrl+Alt+D` 重新打开，`Ctrl+Space` 显示主窗口并切到熔岩剪贴板页，`Alt+Space` 打开独立的熔岩翻译窗口。顶部菜单栏的「设置」进入设置页，「帮助 → 关于与帮助」进入关于页；开发环境与熔岩环境是主窗口的两个工作区，网络 / 进程 / 服务监控、端口管理、网络测速、系统工具与实用工具都是主窗口内的 SPA 路由，不会另开 WPF 工具窗。首次运行会在用户文档目录生成数据：

`文档\FNSoftware\DevEnv\`

| 文件 | 说明 |
|------|------|
| `data.json` | 主程序业务数据与偏好（托盘、自启等） |
| `config.json` | 熔岩环境模块配置 |
| `icons\` | 应用/网站图标缓存 |
| `logs\` | 开发环境服务的运行日志 |

::: tip
用户数据保存在文档目录，升级 / 重装不会丢失。
:::

## 界面概览

- **主窗口**：单击托盘、右键「显示主窗口」或 `Ctrl+Alt+D` 打开默认 960 × 680 DIP、水平垂直居中的主窗口（不使用 Windows 原生标题栏：左上角是程序图标与标题，右上角是最小化 / 最大化 / 关闭，和菜单栏在同一行；拖动标题栏移动窗口，双击切换最大化，仍可拖动边缘缩放，内容配色与 Windows 11 开始菜单一致并跟随系统浅 / 深色）。首页是系统监控仪表盘，显示 CPU、内存、系统盘、GPU、网络、每核负载、进程与运行信息，右上角「显示项」可调整区块与刷新频率。顶部菜单栏按分类收纳全部工具：最左侧「主页」回到监控首页，其后是「实用工具」与「系统工具」两个菜单，「实用工具」包含监控、窗口入口与 JSON / Hosts / 编码 / 图像 / WxImage / WxMusic / WxVideo / WxNote / WiFi 密码查看器等小工具，「系统工具」是 Windows 管理程序，点击菜单进入页面级工具目录，顶部页签切换分组，点击卡片打开对应功能；其后是「开发环境」「熔岩环境」两个一级菜单，点击直接进入对应工作区；熔岩页的「工具」下拉菜单提供应用目录 / 下载缓存 / 数据目录 / 环境变量 / 官方文档；单击卡片或菜单项切换到对应 SPA 路由，`Esc` 或 `Win` 键收起窗口
- **文件快速预览**：在资源管理器或桌面选中文件按空格预览；选中文件夹按空格会打开文件管理器，左侧是可展开的文件树，右侧显示选中文件的详情，适合快速浏览源码项目；支持上级目录、刷新与在资源管理器中打开，预览期间窗口去掉 Windows 原生标题栏，最小化、最大化 / 还原、关闭与拖动都由预览页自己的标题栏负责
- **托盘与全局热键**：单击托盘打开主窗口；`Ctrl+Space` 打开熔岩剪贴板、`Alt+Space` 打开熔岩翻译（并自动填充剪贴板文本）、`Ctrl+Alt+I` 打开 AI 助手；快捷键可在「设置 → 快捷键」统一修改
- **开发环境**：主窗口内容区即可配置、启停自定义后台服务并访问目录
- **熔岩环境**：从顶部「熔岩环境」一级菜单进入后即可管理绿色版进程、软件下载与镜像配置（见 [熔岩快速开始](./lava/getting-started.md)）
- **熔岩翻译**：独立的翻译窗口（自带 WebView2），按 `Alt+Space` 或从托盘右键菜单打开，打开时自动用剪贴板文本填充当前站点，顶部可切换站点（见 [翻译快速开始](./translator/getting-started.md)）
- **AI 助手**：独立的 AI 对话窗口（自带 WebView2），按 `Ctrl+Alt+I` 或从「实用工具 → 窗口入口」打开，顶部按国内 / 国际分组切换豆包、通义千问、DeepSeek、ChatGPT、Claude 等站点（见 [AI 助手快速开始](./ai-chat/getting-started.md)）
- **网络监控**：按进程查看连接与速率（见 [网络监控快速开始](./networkwatch/getting-started.md)）
- **端口管理 / 网络测速**：主窗口内的独立路由页面，从「实用工具 → 监控」进入
- **进程监控**：实时 CPU / 内存、搜索排序与结束进程（见 [进程监控快速开始](./processwatch/getting-started.md)）
- **服务监控**：Windows 服务启停、启动类型与依赖查看，替代系统服务面板（见 [服务监控快速开始](./servicewatch/getting-started.md)）
- **熔岩剪贴板**：主窗口内的文本 / 图片历史页，按 `Ctrl+Space` 或从托盘右键菜单显示主窗口并切到该页（见 [剪贴板快速开始](./clipboard/getting-started.md)）
- **设置**：从主窗口菜单栏的「设置」进入，包含常规选项、快捷键、语音与截屏、服务与模型四个页签
- **关于与帮助**：从主窗口菜单栏的「帮助 → 关于与帮助」进入，包含产品信息、检查更新与帮助文档入口

## 常见问题

**SmartScreen / 杀毒软件拦截？**  
未签名安装器可能被 Windows SmartScreen 提示，选择「仍要运行」即可；可添加信任或使用 [从源码构建](./build.md) 自行编译。

**需要 32 位版本？**  
当前 Release 仅提供 win-x64；如有需求可在 [Issues](https://github.com/pengcunfu/devenv.cn/issues) 中反馈。

## 下一步

- [功能概览](./features.md)
- [配置说明](./configuration.md)
- [版本发布](./releases.md)
- [开源协议](./license.md)
