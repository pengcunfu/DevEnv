# 构建、测试与发布参考

> AGENTS.md 的参考文档，覆盖日常命令、版本号校验、发布参数、测试约定与发版后同步官网。
> 通用硬性约定见 [AGENTS.md](../../AGENTS.md)。

## 常用命令

```bash
make build                        # 构建全部（Release，= dotnet build DevEnv.sln -c Release）；产物在各项目的 bin/Release
make webui                        # 构建 Vue 单页壳（首次 npm install，之后 npm run build）
make run                          # Debug 增量编译并启动主程序，界面走 Vite 开发服务器（npm run dev，热更新，不每次构建 webui）
make test                         # 跑单元测试（DevEnv.Tests，xunit，Release）
make verify                       # 校验 VERSION / csproj / CHANGELOG 三处一致
make publish                      # 构建 NSIS 安装程序 → publish/release/（只保留 setup.exe）
make package                      # 同上；CI 用 -AllAssets 才额外生成便携 zip / 组件 zip / 清单
make upgrade                      # 递增补丁版本（不写 CHANGELOG）、打包并静默安装 NSIS 安装程序（更新本机生产版）
make bump-version                 # 只递增版本号并同步 VERSION / csproj / CHANGELOG
make web                          # 官网 / 文档站本地预览（vite dev server）
make deploy-web                   # 官网 / 文档站构建并部署到 Cloudflare Pages（仅本机执行，不走 CI）
```

调试主程序时可用环境变量直接启动到指定页：`DEVENV_START_PAGE=lava make run`（`devenv` / `lava` 显示主窗口对应工作区，`network` / `processes` / `services` / `ports` / `speed` / `net-repair` / `arp-guard` 等进入对应工具路由，`settings` / `about` 进入对应页面）。

**开发模式**：`make run` 会设置 `DEVENV_DEV=1`（Debug 构建也默认视为开发模式，`DevEnv/Infrastructure/DevMode.cs`）。开发模式不参与单实例互斥，可与已安装的正式版同时运行，二次启动不会唤醒正式版。全局热键由 `DevMode.ShouldRegisterHotkeys()` 判断：没有正式实例在运行时照常注册（语音键、截图键、空格预览与 `RegisterHotKey` 都能用，单独调试不会被禁用）；检测到正式实例持有单实例互斥锁时才跳过注册，避免和正式版同时响应快捷键，此时正式版的快捷键照常可用。快捷键录制与探针的临时钩子不受影响。

**改完代码直接 `make run`，不需要先单独 `make build`**：`make run` 先执行 `scripts/stop-app.ps1` 停掉正在运行的 Debug 实例，再由 `scripts/run-dev.ps1` 启动（或复用已运行的）Vite 开发服务器（`webui/` 下 `npm run dev`，默认端口 47821，通过 `DEVENV_WEBUI_URL` 告诉宿主加载开发服务器），最后以 Debug 增量编译并启动主程序。前端改动由 Vite 热更新，不再每次启动都构建 `webui/dist`；设置 `DEVENV_WEBUI_URL` 时宿主跳过嵌入资源映射，也不要求先构建 `webui`。脚本在宿主退出时停止本次启动的 Vite 进程；若已在其他终端手动运行 `npm run dev`，会直接复用该服务器。`make build` 固定写入 Release 输出并构建整个解决方案（含测试工程），`make test` 跑单元测试；发布前的 Release 全量编译检查与测试仍用这两个目标，日常开发调试用 `make run` 即可。`stop-app.ps1 -Configuration <Debug|Release>` 只停该配置输出目录（`bin\<Configuration>\`）下的 `DevEnv.exe`（含托盘实例），所以 Debug 与 Release 两个实例可同时运行、互不锁目录；不带 `-Configuration` 时停掉全部实例；脚本以 `--updater` 开头的更新器助手进程会跳过。

## Makefile

`Makefile` 必须保持纯 ASCII。GNU Make 在 Windows 上会转码 makefile 里的非 ASCII 文本，UTF-8 注释和字符串在 `make help` 里会变成乱码。自检：

```bash
LC_ALL=C grep -c '[^ -~\t]' Makefile
```

结果必须是 `0`。中文说明写到脚本或文档里，不要写进 Makefile。

## 版本号

版本号有三处单一事实来源，必须同改：

- `VERSION`
- `DevEnv/DevEnv.csproj` 的 `Version` / `AssemblyVersion` / `FileVersion` / `InformationalVersion`（后两者形如 `X.Y.Z.0`）
- `CHANGELOG.md` 里的 `## [x.y.z] - 日期`

改完跑 `make verify`；CI 会重复校验同一件事，不一致就构建失败。

## 本机生产版升级

`make upgrade` 用一条命令更新本机已安装的生产版（`%LOCALAPPDATA%\Programs\DevEnv`，或卸载注册表记录的 `InstallLocation`）：

1. `scripts/bump-version.ps1 -SkipChangelog` 递增补丁版本（`BUMP_ARGS="-Part minor"` 可改次版本 / 主版本），只同步 `VERSION` 与 `DevEnv/DevEnv.csproj` 四个版本属性，不读写 `CHANGELOG.md`（CHANGELOG 由人 / AI 另外补充，单独用 `make bump-version` 时仍按「未发布」段或 `-Note` 同步）。
2. `make package` 生成 NSIS 安装程序到 `publish/release/`（中间 publish / 暂存目录放在 `%TEMP%` 并在结束时删除，目录里只留 setup.exe）。
3. `scripts/upgrade.ps1` 备份旧 `DevEnv.exe` 为 `.bak`，静默运行安装程序 `/S`（安装程序关闭运行中的实例、覆盖程序文件并重新启动新版），校验安装后的 exe 的 `ProductVersion` 与安装程序版本一致；新版启动失败或校验失败时恢复 `.bak` 并重启旧版。

`make upgrade UPGRADE_ARGS=-DryRun` 只打印将要做什么，不改版本号。安装程序在静默安装成功后会启动新版（`.onInstSuccess`），关闭运行中实例的动作移到了安装阶段（`SecMain`），仅打开安装程序不会结束正在运行的 DevEnv。

## 发布

发布固定用 `--no-self-contained`：`.NET 10` SDK 在 `PublishSingleFile=true` 时会推断 `SelfContained=true`，而 `--self-contained false` 的空格写法不会被转发为显式 `false`，会把整个 Desktop Runtime 打进 exe（约 255 MB）。脚本、CI 与本机发布统一写 `--no-self-contained`。

发布的完整流程（CI 的便携 zip、组件 zip、安装程序与 GitHub Release）见 `website/guide/releases.md`；组件与更新器细节见 [components-and-updates.md](components-and-updates.md)。本地 `make publish` / `make package` 默认只产出 NSIS 安装包，CI 通过 `scripts/package-release.ps1 -AllAssets` 生成 GitHub Release 所需的全部资产。

## 构建产物与依赖

- 构建产物保留在各项目目录：使用 .NET SDK 默认的 `<项目目录>/bin/`、`<项目目录>/obj/`，不要通过 `Directory.Build.props` 或 csproj 重定向到仓库根目录。
- 仓库不保留 `global.json`，使用本机安装且支持 .NET 10 的 SDK。
- 根目录的 `Directory.Build.props` 只放跨项目共用的构建开关（当前只有本机 `NuGetAudit=false`，CI 仍开启审计），不要在里面重定向输出目录。
- **构建产物不入库**。`website/` 的 `.gitignore` 已忽略 `node_modules`、`dist` 等；`DevEnv.Core/LavaEnv/Resources/tools/7zr.exe` 是**故意入库**的例外：它让 CI 全新克隆也能解压 7z / tar.gz。WxMedia 与 WiFi 密码查看器已改为 C# + Vue，不再有 `DevEnv/Resources/apps/*.exe` 或预编译 C++ 小工具。

## 测试

**服务层逻辑改动要配测试**。`DevEnv.Tests` 只引用 `DevEnv.Core`，测纯函数、序列化与文件 / 路径处理；测不了的东西（注册表、提权、进程、界面）不要硬写，要测就把逻辑抽成可注入的纯函数。

- 涉及格式化的断言必须锁 `InvariantCulture`（见 `InvariantCultureScope`），否则换个语言环境就红。
- 测试文件放在 `DevEnv.Tests/` 根目录，一个被测类型一个文件。
- `make test` 执行，CI 发版前也会跑。

## 发版后同步官网

程序发版后必须同步官网并重新部署。GitHub Release 成功后检查 `website/`：

- 必改：`guide/getting-started.md` 与 `guide/releases.md` 的当前版本号、安装程序 / 便携包直达链接（版本资产名形如 `DevEnv-<ver>-win-x64-setup.exe`）。
- 按需改：用户可见功能、安装方式或数据目录有变化时，同步 `guide/features.md` 与对应工具页；不要留下「独立窗口」「启动器」「WPF 工具窗」等旧界面描述，所有工具、设置、关于、剪贴板与预览都是主窗口内的 SPA 路由。
- 首页 / 页脚版本号由 `website/vite.config.ts` 读取仓库根 `VERSION` 自动注入，不需要手改。
- 部署：`make deploy-web`（等价 `website/deploy.ps1`），项目 `devenv-docs` → https://devenv.cn/。官网不走 CI，必须本机执行；部署前可 `cd website && npm run build && npm run preview` 本地检查。详细步骤见 `website/guide/releases.md` 的「同步官网并部署」。

## 文档站

文档站不用 VitePress。`website/` 是 Vue 3 + Vite 官网：首页为 Vue 组件，指南正文继续维护在 `website/guide/**/*.md`，由 `src/docs/markdown.ts` 渲染。不要为了加文档重新引入 VitePress 或把正文改成 Vue 组件。

模块级功能改动要同步 `website/guide/` 下对应指南与 `CHANGELOG.md`。
