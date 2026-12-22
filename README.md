<p align="center">
  <img src="assets/brand/logo-flat-256.png" width="96" alt="燧岚工具箱 Logo">
</p>

<h1 align="center">燧岚工具箱</h1>

<p align="center">
  Windows 上的开发环境管理与效率工具箱：把服务启停、系统监控、网络诊断、文件处理和日常小工具收进同一个轻量桌面壳。
</p>

<p align="center">
  <a href="https://github.com/pengcunfu/devenv.cn/releases/latest"><img src="https://img.shields.io/github/v/release/pengcunfu/devenv.cn?label=release" alt="Release"></a>
  <a href="https://github.com/pengcunfu/devenv.cn/actions/workflows/release.yml"><img src="https://github.com/pengcunfu/devenv.cn/actions/workflows/release.yml/badge.svg" alt="Release workflow"></a>
  <a href="https://github.com/pengcunfu/devenv.cn/stargazers"><img src="https://img.shields.io/github/stars/pengcunfu/devenv.cn?style=flat" alt="Stars"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-Apache_2.0-blue.svg" alt="License: Apache 2.0"></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%2B%20x64-0078D4" alt="Platform">
  <img src="https://img.shields.io/badge/.NET-10-512BD4" alt=".NET 10">
</p>

---

燧岚工具箱（项目代号 DevEnv）是一个面向 Windows 的开源桌面工具集。产品显示名是 **燧岚工具箱**，程序集名、进程名与可执行文件为 `DevEnv`（`DevEnv.exe`），发布资产前缀为 `DevEnv`，官网与文档站为 **[devenv.cn](https://devenv.cn/)**。

界面由一个 WPF 薄宿主承载 **Vue 3 单页应用**（单个 WebView2），进程内通过 WebMessage JSON-RPC 调用 `DevEnv.Core` 服务层，没有本地 HTTP 服务。熔岩翻译使用独立窗口，截图 / OCR / 取色 / 语音浮层保持原生 WPF。

## 功能特性

### 开发环境与监控

- **开发环境工作区**：登记需要常驻的服务（名称、工作目录、启动 / 停止命令、进程名），一键启动 / 停止，实时日志落盘并支持回看；表格与卡片两种视图
- **首页系统监控**：CPU / 内存 / 系统盘 / GPU / 网络与每核负载实时仪表盘，含 60 次采样趋势、最忙进程、提交内存、磁盘读写与延迟、系统计数和运行时长；11 个显示区块与刷新频率可调
- **进程 / 服务 / 端口监控**：CPU 与内存排序、结束进程；Windows 服务启停与启动类型；端口占用定位并结束进程
- **网络监控与测速**：按进程查看连接与速率，测量延迟、下载与上传速度

### 系统维护

- **Hosts 文件编辑器**：文本 / 按条两种编辑方式，语法与冲突实时校验，按需 UAC 提权
- **断网修复**：只读诊断网卡、网关、外网、DNS、代理、Hosts 与劫持，修复项按需提权执行
- **ARP 防护**：检测 ARP 欺骗与网关 MAC 变化，支持静态绑定与基线重学
- **C 盘清理 / 启动项管理 / 右键菜单管理 / 系统信息 / WiFi 密码查看器**：常用维护操作集中到一个窗口

### 文件与文本工具

- **文件快速预览**：在资源管理器或桌面选中文件按空格预览，支持文本、代码、图片、SVG、PDF、音视频、字体、CSV、Markdown、网页、压缩包、二进制与 Office 文档；文件夹以 VS Code 风格双栏文件树浏览
- **文件解锁与粉碎**：基于 Restart Manager 解除占用；多遍随机覆盖后删除（不可恢复）
- **图像格式转换 / 文件哈希 / 文本对比 / 颜色工具 / JSON 格式化 / 编码工具箱**
- **WxNote 记事本**：轻量纯文本编辑，自动识别编码与换行符

### 媒体与效率

- **WxImage / WxMusic / WxVideo**：图片缩放拖动旋转、音乐播放列表与 LRC 歌词、视频播放与全屏
- **熔岩剪贴板**：文本与图片历史，`Ctrl+Space` 直达
- **熔岩翻译**：独立翻译窗口，`Alt+Space` 唤起并自动填充剪贴板文本
- **语音输入 / 截图 OCR / 取色**：原生浮层，模型按需下载
- **应用内更新**：检查版本、下载校验 SHA256、替换重启，失败自动回滚

## 下载与安装

从 [Releases](https://github.com/pengcunfu/devenv.cn/releases/latest) 下载最新版本：

| 方式 | 文件 | 说明 |
|------|------|------|
| 安装版（推荐） | `DevEnv-<ver>-win-x64-setup.exe` | 安装到 `%LOCALAPPDATA%\Programs\DevEnv`，无需管理员权限，创建「燧岚工具箱」与「DevEnv」两个开始菜单入口；卸载默认保留用户数据 |
| 便携版 | `DevEnv-<ver>-win-x64.zip` | 解压到任意可写目录，运行 `DevEnv.exe` |

系统要求：

- Windows 10 或 Windows 11（x64）
- [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)（安装程序会检测并提示）
- WebView2 Runtime（Windows 11 通常已内置）

Office 结构化预览、OCR 与语音引擎属于可选组件，首次使用或到「设置 → 服务与模型」按需下载，基础安装包保持精简。

## 快速上手

| 操作 | 快捷键 / 入口 |
|------|---------------|
| 显示主窗口 | 单击托盘图标、右键「显示主窗口」或 `Ctrl+Alt+D` |
| 熔岩剪贴板 | `Ctrl+Space` |
| 熔岩翻译 | `Alt+Space` |
| 文件快速预览 | 在资源管理器 / 桌面选中文件后按空格 |
| 设置 / 关于与帮助 | 主窗口菜单栏「设置」/「帮助」 |

快捷键均可在「设置 → 快捷键」中修改。完整使用说明见 [在线文档](https://devenv.cn/)。

用户数据保存在 `文档\FNSoftware\DevEnv\`（`data.json`、`config.json`、`logs\` 等），缓存、组件与 WebView2 配置在其中的 `AppData\` 子目录，升级与重装不会丢失。

## 技术栈

- **宿主**：.NET 10 + WPF（`WinExe`），托盘、全局热键、剪贴板监听、原生浮层与自更新
- **界面**：Vue 3 + Vite + TypeScript + Pinia + Element Plus，运行在单个 WebView2；`webui/dist` 按内容指纹嵌入 exe
- **服务层**：`DevEnv.Core` 普通类库，按功能分子目录，界面进程内直调
- **官网 / 文档**：Vue 3 + Vite + markdown-it，部署在 Cloudflare Pages

## 项目结构

| 路径 | 说明 |
|------|------|
| `DevEnv/` | WPF 宿主：主窗口、托盘、热键、原生浮层、翻译窗、更新器入口 |
| `DevEnv.Core/` | 应用服务层：环境、网络、进程、剪贴板、翻译、更新、可选组件 |
| `DevEnv.Tests/` | xunit 单元测试（只引用 `DevEnv.Core`） |
| `webui/` | 主界面的 Vue 单页应用与 24 个工具页面 |
| `website/` | 官网与文档站（devenv.cn） |
| `docs/` | 子项目说明文档 |
| `scripts/` | 发布、打包与版本校验脚本 |

## 从源码构建

前置条件：

- Windows 10 / 11 x64
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Node.js 20+ 与 npm
- GNU Make 与 Git for Windows（提供 `sh.exe`；Windows 下也可直接用 PowerShell 调用脚本）

```bash
git clone https://github.com/pengcunfu/devenv.cn.git
cd devenv.cn

make build     # 构建 webui 与整个解决方案（Release）
make run       # 以 Debug 增量编译并运行主程序，界面走 Vite 开发服务器（npm run dev）
make test      # 运行服务层单元测试
make verify    # 校验 VERSION / csproj / CHANGELOG 版本一致
```

开发调试时可指定启动页：

```bash
DEVENV_START_PAGE=lava make run          # 直接进入熔岩工作区
DEVENV_START_PAGE=network make run       # 直接进入网络监控
```

打包发布（需要 NSIS 3.x 与 PowerShell）：

```bash
make publish   # 框架依赖单文件发布到 publish/win-x64/
make package   # 便携 zip + NSIS 安装程序 + 组件包 + latest.json
```

发版由 `v*` 标签触发 GitHub Actions；提交标签前请让 `VERSION`、`DevEnv/DevEnv.csproj` 与 `CHANGELOG.md` 三处一致。详见 [版本发布指南](https://devenv.cn/guide/releases)。

## 测试与自检

- 单元测试：`make test`（xunit，覆盖服务层纯逻辑、序列化与文件 / 路径处理）
- 单页壳自检：`DevEnv.exe --webui-check %TEMP%\webui.txt`
- 完整自检：`DevEnv.exe --webui-full-check`

## 参与贡献

欢迎提交 [Issue](https://github.com/pengcunfu/devenv.cn/issues) 与 Pull Request。开始改动前请阅读 [AGENTS.md](AGENTS.md)，其中记录了项目结构、常用命令、硬性约定与 `docs/agents/` 参考文档索引。

- 提交信息使用中文，格式为「`类型: 标题`」加正文说明
- 服务层逻辑改动请补充单元测试
- 修改功能时同步更新 `CHANGELOG.md` 与 `website/guide/`
- 新功能按 `DevEnv.Core/<模块>` + `webui/src/tools/<模块>` 放置，不恢复独立进程或 WPF 界面

## 安全与隐私

- 所有用户数据保存在本机 `文档\FNSoftware\DevEnv\`，程序不收集、不上传使用数据
- 联网仅用于检查更新、下载可选组件，以及翻译窗口加载你选择的翻译站点
- Hosts 编辑、断网修复、ARP 静态绑定与部分右键菜单操作按需通过 UAC 提权，主程序保持普通权限
- **文件粉碎不可恢复**，操作前请确认目标路径；程序会拒绝磁盘根目录与系统关键目录

## 许可证

本项目采用 [Apache License 2.0](LICENSE) 开源。版权与第三方归属声明见 [NOTICE](NOTICE)。

---

如果这个项目对你有帮助，欢迎点一个 ⭐ Star，或到 [Issues](https://github.com/pengcunfu/devenv.cn/issues) 反馈问题与建议。也可以邮件联系：<contact@fireneb.com>。
