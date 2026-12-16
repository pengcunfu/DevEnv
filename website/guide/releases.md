# 版本发布

燧岚开发盒子通过 [GitHub Releases](https://github.com/pengcunfu/devenv.cn/releases) 以 **便携 zip + 自研自更新** 分发 Windows 64 位版本。

::: tip 最新版本下载
当前版本 **v2.3.0**，仓库已公开。

- 最新版下载页：[github.com/pengcunfu/devenv.cn/releases/latest](https://github.com/pengcunfu/devenv.cn/releases/latest)
- v2.3.0 安装程序直达：[DevEnv-2.3.0-win-x64-setup.exe](https://github.com/pengcunfu/devenv.cn/releases/download/v2.3.0/DevEnv-2.3.0-win-x64-setup.exe)
- v2.3.0 便携包直达：[DevEnv-2.3.0-win-x64.zip](https://github.com/pengcunfu/devenv.cn/releases/download/v2.3.0/DevEnv-2.3.0-win-x64.zip)
:::

## 用户：如何安装与更新

### 首次安装

**安装版（推荐）**

1. 打开 [Releases](https://github.com/pengcunfu/devenv.cn/releases)
2. 下载 `DevEnv-<ver>-win-x64-setup.exe` 并运行
3. 按向导安装到当前用户目录（`%LOCALAPPDATA%\Programs\DevEnv`），无需管理员权限；可选择创建桌面快捷方式
4. 从开始菜单或桌面快捷方式启动燧岚开发盒子

安装程序会检测 .NET 10 Desktop Runtime，缺失时可一键打开下载页；卸载时默认保留 `文档\FNSoftware` 下的用户数据。

**便携版**

1. 打开 [Releases](https://github.com/pengcunfu/devenv.cn/releases)
2. 下载 `DevEnv-<ver>-win-x64.zip`
3. 解压到任意可写目录（例如 `D:\Tools\DevEnv`），运行 `DevEnv.exe`
4. 目标机需要安装 [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)；程序本身不携带运行时

> 旧版 Velopack 安装（`%LOCALAPPDATA%\DevEnv\current\`）不能原地升级到便携版，请下载新版 zip 做一次性迁移；旧安装的 `文档\FNSoftware\DevEnv` 用户数据会继续复用。

### 升级

- **应用内自动更新（推荐）**：打开主窗口菜单「帮助 → 关于与帮助」→「检查更新」，发现新版本后点「下载更新」，完成后点「重启并应用」。更新器下载新版 zip、校验 SHA256、退出旧进程后替换程序目录；新版启动失败会自动回滚到上一版本。
- **手动升级**：下载新版 zip，退出程序后解压覆盖原目录即可。

### 可选组件

基础包只带 Magick.NET 等核心依赖。Office 结构化预览、截图 OCR 与语音输入所需引擎在第一次使用或「设置 → 服务与模型」中按需下载：

| 组件 | 下载大小 | 安装后 | 用途 |
|------|------|------|------|
| Office 预览 | ~2 MB | ~8.5 MB | docx / xlsx / pptx 结构化解析 |
| OCR 引擎 | ~12 MB | ~30 MB | 截图 OCR（含 onnxruntime） |
| 语音引擎 | ~8 MB | ~21 MB | SenseVoice 语音输入（含 onnxruntime） |

模型文件（OCR ~30 MB、SenseVoice ~230 MB）仍单独下载到 `文档\FNSoftware\SigXor\Models`；组件安装在 `文档\FNSoftware\DevEnv\AppData\Components`。

用户数据保存在 `文档\FNSoftware\DevEnv\`，运行缓存、组件、日志与 WebView2 配置在它下面的 `AppData\` 子目录，升级不会丢失。

## 维护者：如何发版

版本以仓库内三处为**单一事实来源**，发版前必须一致：

| 文件 | 字段 |
|------|------|
| `VERSION` | 纯文本，如 `2.2.0` |
| `DevEnv/DevEnv.csproj` | `<Version>`、`<AssemblyVersion>`、`<FileVersion>`、`<InformationalVersion>` |
| `CHANGELOG.md` | `## [2.2.0] - YYYY-MM-DD` |

Git 标签格式为 **`v` + 上述版本号**（例如 `v2.2.0`）。Release 工作流会校验：标签 ↔ `VERSION` ↔ `csproj` ↔ `CHANGELOG`，任一不一致则构建失败。

### 1. 更新版本与日志

1. 将 `VERSION` 改为新版本号（如 `2.2.0`）
2. 同步 `DevEnv/DevEnv.csproj` 中所有版本属性（`AssemblyVersion` / `FileVersion` 一般为 `X.Y.Z.0`）
3. 在 `CHANGELOG.md` 增加 `## [2.2.0] - 日期` 并写好变更说明

### 2. 本地校验（推荐）

```powershell
.\scripts\verify-version.ps1 -Tag v2.2.0
```

### 3. 本地打包（可选）

```powershell
make package
```

产物在 `publish/release/`，**默认只有 NSIS 安装程序** `DevEnv-<ver>-win-x64-setup.exe`；中间发布与暂存目录在系统临时目录中自动清理。需要 NSIS 3.x（脚本会自动查找 `NSIS_DIR`、`D:\App\Package\NSIS3.11`、Program Files 下的 makensis；也可传 `-NsisDir`）。GitHub Actions 发版时使用 `-AllAssets` 额外生成便携 zip、3 个组件 zip、`latest.json`、`components.json` 与 SHA256。

### 3.1 本机生产版原地升级

本机已安装生产版时，可以用一条命令完成「递增补丁版本 → 打包 → 静默安装并重启新版」：

```powershell
make upgrade
```

- `make upgrade BUMP_ARGS="-Part minor"`：改升次版本 / 主版本
- `make upgrade UPGRADE_ARGS=-DryRun`：只预览，不改版本号也不安装
- 脚本会备份旧 `DevEnv.exe`，安装后校验 SHA256；新版启动失败时自动恢复旧版

### 4. 提交并打标签

```bash
git add VERSION DevEnv/DevEnv.csproj CHANGELOG.md
git commit -m "杂项: 版本号升至 2.2.0"
git tag v2.2.0
git push origin master
git push origin v2.2.0
```

推送以 `v` 开头的标签（`v*.*.*`）会触发 [release.yml](https://github.com/pengcunfu/devenv.cn/blob/master/.github/workflows/release.yml)：

1. 校验 `VERSION` / `csproj` / `CHANGELOG` 与标签一致
2. 跑单元测试
3. `scripts/package-release.ps1 -AllAssets`：`--no-self-contained` 单文件发布 + 完整发布 + 组件打包 + 便携 zip + `latest.json` + 安装程序
4. 校验产物（exe < 70 MB、3 个组件 zip、清单字段齐全）
5. `gh release create` 上传到 GitHub Release（tag 触发）；`workflow_dispatch` 手动触发仅上传 artifact，不发布

### 5. 手动触发（可选）

Actions → **Release** → **Run workflow**，输入标签如 `v2.2.0`（须与当前 `VERSION` 文件一致）。

::: warning
手动发版前请先提交版本号与 CHANGELOG 的修改；工作流不会自动改版本文件。
:::

### 6. 同步官网并部署

GitHub Release 成功后，检查官网 `website/` 是否需要更新：

1. `guide/getting-started.md`：当前版本号，以及安装程序 / 便携包的直达下载链接
2. `guide/releases.md`：当前版本号与直达链接
3. 用户可见功能、安装方式或数据目录有变化时，更新 `guide/features.md` 与对应工具页
4. 首页 / 页脚的版本号由 `website/vite.config.ts` 读取仓库根 `VERSION` 自动注入，不需要手改

```bash
make deploy-web
```

该命令构建 `website/` 并部署到 Cloudflare Pages 项目 `devenv-docs`（https://devenv.cn/）。部署前可先 `cd website && npm run build && npm run preview` 本地检查。官网不经过 GitHub Actions，必须在本机执行部署。

## 产物说明

每次 Release 包含（本地 `make package` 默认只生成其中安装程序）：

| 文件 | 说明 |
|------|------|
| `DevEnv-<ver>-win-x64-setup.exe` | Windows 安装程序（NSIS，当前用户安装，无需管理员） |
| `DevEnv-<ver>-win-x64-setup.exe.sha256` | 安装程序 SHA256 |
| `DevEnv-<ver>-win-x64.zip` | 便携程序包（**exe + NOTICE**，图标 / 配置 / 7zr 已嵌入 exe），解压即用 |
| `DevEnv-<ver>-win-x64.zip.sha256` | 便携包 SHA256 |
| `DevEnv-component-office-<ver>.zip` | Office 结构化预览组件 |
| `DevEnv-component-ocr-<ver>.zip` | OCR 引擎组件（含 onnxruntime） |
| `DevEnv-component-voice-<ver>.zip` | 语音引擎组件（含 onnxruntime） |
| `latest.json` | 自更新清单（版本 / 下载地址 / SHA256 / 大小） |
| `components.json` | 可选组件清单（3 个组件的地址与哈希） |

当前 **不提供** win-x86、MSI、商店包；如有需求请提 [Issue](https://github.com/pengcunfu/devenv.cn/issues)。

## CI

- **Release**：推送 `v*.*.*` 标签时自动构建并发布
- **Docs**：不经过 CI，本机执行 `make deploy-web`（或 `website/` 下 `npm run deploy`）发布到 Cloudflare Pages（`devenv.cn`）
