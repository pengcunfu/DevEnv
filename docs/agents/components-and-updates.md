# 可选组件、自更新与安装程序参考

> AGENTS.md 的参考文档，覆盖可选组件分包、自研更新器、NSIS 安装程序与发布瘦身。
> 通用硬性约定见 [AGENTS.md](../../AGENTS.md)。

## 可选组件

- **基础包只带 Magick.NET 等核心依赖**。以下三类重依赖不在 `DevEnv.exe` 里，改为从 GitHub Release 的组件 zip 按需安装：
  - `office`：`DocumentFormat.OpenXml`（Office 结构化预览，下载约 2 MB，安装后约 8.5 MB）
  - `ocr`：`RapidOcrNet` + `SkiaSharp` + `Clipper2` + `System.Numerics.Tensors` + `onnxruntime`（下载约 12 MB，安装后约 30 MB）
  - `voice`：`org.k2fsa.sherpa.onnx` + `onnxruntime`（下载约 8 MB，安装后约 21 MB）
- 源码仍保留这些 `PackageReference`（直接引用类型，去掉会破坏编译）；`DevEnv/DevEnv.csproj` 的 `RemoveOptionalComponentsFromPublish` target 在生成 deps.json 与单文件 bundle 之前把运行时文件剔除。组件打包用 `-p:DevEnvIncludeOptionalComponents=true` 的完整发布；不要用 `ExcludeAssets` 改编译引用。
- 组件清单 `components.json` 与组件 zip 放在 GitHub Release；App 通过 `https://github.com/pengcunfu/devenv.cn/releases/latest/download/components.json` 读取，支持 `urls` 数组回退镜像，`DEVENV_COMPONENTS_MANIFEST` 可覆盖地址。安装目录是 `文档\FNSoftware\DevEnv\AppData\Components\<id>\<version>`，状态在 `state.json`；下载校验 SHA256，解压做 zip-slip 校验。
- 运行时由 `DevEnv.Core/Components/ComponentLoader` 的默认 `AssemblyLoadContext.Resolving` 从组件目录加载托管 DLL；**不要**调用 `SetDefaultDllDirectories` 改进程级 DLL 搜索路径。OCR / 语音各自目录内带完整 `onnxruntime` 闭包（同一版本），原生 DLL 与托管 DLL 放在同一个组件目录。
- 缺组件时：Office 结构化预览自动降级到 WebView2 网页引擎并在提示面板给安装入口；截图 OCR / 语音输入给出“请到 设置 → 服务与模型 下载”的提示，不构造引擎；语音自动启动在组件缺失时直接跳过。

## 自更新

- **不再使用 Velopack**。发布物是便携 `DevEnv-<ver>-win-x64.zip` 与 NSIS 安装程序 `DevEnv-<ver>-win-x64-setup.exe`。
- **zip 内只有 `DevEnv.exe` + `NOTICE`**，解压即用：图标、熔岩配置模板、`Resources/tools/7zr.exe` 与 `LICENSE` 都作为 `bundled/...` 嵌入资源编译进 exe，由 `DevEnv.Core/BundledResources` 在首次使用时解压到 `文档\FNSoftware\DevEnv\AppData\BundledResources\{内容指纹}`（同指纹目录直接复用，旧指纹目录隔 1 小时清理）。托盘 / 窗口图标、系统工具 PNG、软件目录与进程定义、config / mirrors 模板、7z 解压都从这里取路径；不要改回往发布目录写 `Resources/`。
- 自研更新器在 `DevEnv.Core/Updates/`，流程是：`latest.json` → 下载 zip + SHA256 → 解压暂存 → 启动 `DevEnv.exe --updater apply --payload <staging> --pid <pid> --to <ver>` → 旧进程退出后备份 exe（旧包若有 `Resources/` 也一并备份），覆盖载荷、启动新版；新版启动成功写 `.update_ok`，30~45 秒看门狗未见标记或进程提前退出则恢复 `.bak` 并重启旧版，升级成功后删除旧 `Resources/` 残留。日志在 `文档\FNSoftware\DevEnv\AppData\updater.log`。
- `UpdateService.CanUpdate` 只在便携目录可写、不是 `DevEnv.dll` 开发构建、也不是旧 Velopack `current\` 布局时为 true；否则关于页提示手动下载。旧 Velopack 用户需要一次性下载便携 zip 迁移。

## Windows 安装程序（NSIS）

- `scripts/installer.nsi` 生成 `DevEnv-<ver>-win-x64-setup.exe`；CI 发布时与便携 zip、组件 zip 和清单一起上传，本地打包默认只保留安装程序。
- 固定安装到 `%LOCALAPPDATA%\Programs\DevEnv`（`RequestExecutionLevel user`，无需管理员，内置自更新可直接替换文件），创建开始菜单快捷方式与可选桌面快捷方式，写入 HKCU 卸载信息。
- 安装 / 卸载前用 taskkill 关闭运行实例；安装入口检测 x64 与 .NET 10 Desktop Runtime（缺失时可打开下载页）；卸载默认保留 `文档\FNSoftware\DevEnv` 与 `文档\FNSoftware\SigXor`，用户选择时才删除。
- `scripts/package-release.ps1` 默认只构建安装程序（自动查找 `NSIS_DIR`、`D:\App\Package\NSIS3.11`、Program Files 下的 makensis，也可传 `-NsisDir`）；中间发布 / 暂存目录位于 `%TEMP%` 并自动清理，输出目录只留最终产物。CI 传 `-AllAssets` 时额外生成便携 zip、组件 zip、`latest.json`、`components.json` 与 SHA256；缺 NSIS 时用 Chocolatey 安装。
- `.nsi` 含中文，必须以 UTF-8 BOM 保存。

## 发布瘦身

`DevEnv.csproj` 的 `RemoveOptionalComponentsFromPublish` 会剔除可选组件资产与 TraceEvent 的 arm64 / x86 原生副本。不要为了“完整性”把它们加回基础包；组件 zip 仍用 `-p:DevEnvIncludeOptionalComponents=true` 完整发布。
