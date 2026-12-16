using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using DevEnv.Core.Models;

namespace DevEnv.Core.Services;

/// <summary>
/// 开发环境服务：用户自定义后台进程的配置与启停。
/// 启动命令交给 <c>cmd /c</c> 执行，因此 npm / 批处理 / 带参数的 exe 都能直接用；
/// 进程由 WMI <c>Win32_Process</c> 以独立进程创建（父进程是 WmiPrvSE，不是 DevEnv），
/// 程序退出、升级重启都不会带走正在运行的服务。标准输出与错误输出由 cmd
/// 直接重定向写入日志文件，DevEnv 只负责读回展示。
/// </summary>
public sealed class DevEnvService
{
    /// <summary>本程序最近一次拉起的独立进程 pid（按配置 Id 索引），仅用于加速停止与状态判断。</summary>
    private readonly ConcurrentDictionary<string, int> _processIds = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>各服务当前正在使用的日志文件；默认路径被旧进程占用时改用带时间戳的备用文件。</summary>
    private readonly ConcurrentDictionary<string, string> _logPaths = new(StringComparer.OrdinalIgnoreCase);

    private readonly DevServiceStore _store;

    public DevEnvService(DevServiceStore store) => _store = store;

    public IReadOnlyList<DevServiceItem> GetServices() => _store.GetAll().Select(ToItem).ToList();

    public DevServiceConfig? GetConfig(string id)
    {
        var config = Find(id);
        return config is null ? null : Clone(config);
    }

    public OperationResult Save(DevServiceConfig config)
    {
        var normalized = Normalize(config);
        if (normalized.Name.Length == 0)
            return OperationResult.Fail("请填写服务名称");
        if (normalized.StartCommand.Length == 0)
            return OperationResult.Fail("请填写启动命令");
        if (normalized.WorkingDirectory.Length > 0 && !Directory.Exists(normalized.WorkingDirectory))
            return OperationResult.Fail($"工作目录不存在：{normalized.WorkingDirectory}");

        var list = _store.GetAll().ToList();
        var index = list.FindIndex(c => SameId(c.Id, normalized.Id));
        if (index >= 0)
            list[index] = normalized;
        else
            list.Add(normalized);
        _store.SaveAll(list);

        return OperationResult.Success(index >= 0 ? "已保存" : $"{DisplayName(normalized)} 已添加");
    }

    public OperationResult Remove(string id)
    {
        var config = Find(id);
        if (config is null)
            return OperationResult.Fail("配置不存在");

        var list = _store.GetAll().ToList();
        list.RemoveAll(c => SameId(c.Id, id));
        _store.SaveAll(list);

        _processIds.TryRemove(id, out _);
        var baseLogPath = GetLogPath(config);
        foreach (var logPath in new[] { baseLogPath, CurrentLogPath(config) }.Distinct(StringComparer.OrdinalIgnoreCase))
            DevServiceLog.Delete(logPath);
        _logPaths.TryRemove(id, out _);
        return OperationResult.Success("已移除");
    }

    public OperationResult Start(string id)
    {
        var config = Find(id);
        if (config is null)
            return OperationResult.Fail("配置不存在");

        var name = DisplayName(config);
        if (IsRunning(config))
            return OperationResult.Success($"{name} 已在运行");
        if (config.StartCommand.Length == 0)
            return OperationResult.Fail("未配置启动命令");

        var workingDirectory = ResolveWorkingDirectory(config);
        if (!Directory.Exists(workingDirectory))
            return OperationResult.Fail($"工作目录不存在：{workingDirectory}");

        var logPath = BeginLogFile(config);
        try
        {
            AppendLogLines(logPath,
                $"[{DateTime.Now:HH:mm:ss}] 启动：{config.StartCommand}",
                $"[{DateTime.Now:HH:mm:ss}] 工作目录：{workingDirectory}");

            var (returnCode, processId) = DevServiceLauncher.CreateDetached(
                DevServiceLauncher.BuildStartCommandLine(config.StartCommand, logPath),
                workingDirectory);
            if (returnCode != 0)
            {
                AppendLogLines(logPath,
                    $"[{DateTime.Now:HH:mm:ss}] 启动失败：Win32_Process.Create 返回 {returnCode}");
                return OperationResult.Fail($"{name} 启动失败（WMI 返回 {returnCode}）");
            }

            _processIds[config.Id] = processId;
            AppendLogLines(logPath,
                $"[{DateTime.Now:HH:mm:ss}] 已启动独立进程（pid {processId}，不随本程序退出）");

            // 命令秒退多半是路径或参数写错：等目标进程名出现或确认仍在运行。
            WaitForProcessName(config, 2000);
            if (!IsRunning(config))
                return OperationResult.Fail($"{name} 启动失败，详情见日志");

            return OperationResult.Success($"{name} 已启动");
        }
        catch (Exception ex)
        {
            return OperationResult.Fail(ex.Message);
        }
    }

    public OperationResult Stop(string id)
    {
        var config = Find(id);
        if (config is null)
            return OperationResult.Fail("配置不存在");

        var name = DisplayName(config);
        var logPath = CurrentLogPath(config);
        if (!IsRunning(config))
        {
            _processIds.TryRemove(id, out _);
            AppendLogLines(logPath, $"[{DateTime.Now:HH:mm:ss}] {name} 当前未运行");
            return OperationResult.Success($"{name} 当前未运行");
        }

        // 1. 优先走配置的停止命令，让数据库之类能优雅退出。
        if (config.StopCommand.Length > 0)
        {
            AppendLogLines(logPath, $"[{DateTime.Now:HH:mm:ss}] 执行停止命令：{config.StopCommand}");
            try
            {
                RunAndWait(config.StopCommand, ResolveWorkingDirectory(config), 20000);
            }
            catch
            {
                // 停止命令失败时继续走结束进程的兜底逻辑。
            }

            WaitUntilStopped(config, 5000);
        }

        // 2. 结束最近一次拉起的独立进程树（cmd 及其下的服务进程）。
        if (_processIds.TryRemove(config.Id, out var pid))
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                if (!process.HasExited)
                    KillProcess(process);
            }
            catch
            {
                // 进程已退出或 pid 已被复用，交给按名字的兜底逻辑。
            }
        }

        // 3. 按进程名兜底（也能停掉本程序重启前启动的进程）。
        //    显式进程名按名字结束；从启动命令推断时限定工作目录，避免误杀同名进程。
        var fallbackName = DevServiceProcessResolver.ResolveProcessName(config);
        if (IsRunning(config) && fallbackName.Length > 0)
        {
            var scopeDirectory = DevServiceProcessResolver.HasExplicitProcessName(config)
                ? null
                : config.WorkingDirectory;
            KillProcessesByName(fallbackName, scopeDirectory);
        }

        WaitUntilStopped(config, 5000);
        if (IsRunning(config))
        {
            AppendLogLines(logPath, $"[{DateTime.Now:HH:mm:ss}] 无法停止 {name}，请手动结束进程");
            return OperationResult.Fail($"无法停止 {name}，请手动结束进程");
        }

        AppendLogLines(logPath, $"[{DateTime.Now:HH:mm:ss}] {name} 已停止");
        return OperationResult.Success($"{name} 已停止");
    }

    /// <summary>读取服务日志：直接回读磁盘上的日志文件（由服务进程实时写入）。</summary>
    public string GetLogText(string id)
    {
        var config = Find(id);
        return config is null ? string.Empty : DevServiceLog.ReadTail(CurrentLogPath(config));
    }

    public void ClearLog(string id)
    {
        var config = Find(id);
        if (config is not null)
            DevServiceLog.Delete(CurrentLogPath(config));
    }

    public OperationResult OpenLogsDirectory()
    {
        try
        {
            Directory.CreateDirectory(AppPaths.LogsDirectory);
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{AppPaths.LogsDirectory}\"",
                UseShellExecute = true,
            });
            return OperationResult.Success(AppPaths.LogsDirectory);
        }
        catch (Exception ex)
        {
            return OperationResult.Fail(ex.Message);
        }
    }

    public OperationResult OpenWorkingDirectory(string id)
    {
        var config = Find(id);
        if (config is null)
            return OperationResult.Fail("配置不存在");

        var dir = ResolveWorkingDirectory(config);
        if (!Directory.Exists(dir))
            return OperationResult.Fail("工作目录不存在");

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{dir}\"",
                UseShellExecute = true,
            });
            return OperationResult.Success(dir);
        }
        catch (Exception ex)
        {
            return OperationResult.Fail(ex.Message);
        }
    }

    private DevServiceItem ToItem(DevServiceConfig config)
    {
        var running = IsRunning(config);
        var hasCommand = config.StartCommand.Length > 0;
        return new DevServiceItem
        {
            Id = config.Id,
            Name = DisplayName(config),
            WorkingDirectory = ResolveWorkingDirectory(config),
            StartCommand = config.StartCommand,
            StopCommand = config.StopCommand,
            ProcessName = config.ProcessName,
            Running = running,
            StatusText = !hasCommand ? "未配置命令" : running ? "运行中" : "已停止",
            CanStart = hasCommand && !running,
            CanStop = running,
        };
    }

    private DevServiceConfig? Find(string id) =>
        _store.GetAll().FirstOrDefault(c => SameId(c.Id, id));

    private bool IsRunning(DevServiceConfig config)
    {
        if (IsTrackedRunning(config.Id))
            return true;

        // 进程名留空时从启动命令推断，并按工作目录校验，程序重启后也能识别外部启动的进程。
        var processName = DevServiceProcessResolver.ResolveProcessName(config);
        if (processName.Length == 0)
            return false;

        var scopeDirectory = DevServiceProcessResolver.HasExplicitProcessName(config)
            ? string.Empty
            : config.WorkingDirectory;

        Process[] processes;
        try
        {
            processes = Process.GetProcessesByName(processName);
        }
        catch
        {
            return false;
        }

        foreach (var process in processes)
        {
            using (process)
            {
                if (DevServiceProcessResolver.MatchesWorkingDirectory(process, scopeDirectory))
                    return true;
            }
        }

        return false;
    }

    private bool IsTrackedRunning(string id)
    {
        if (!_processIds.TryGetValue(id, out var pid))
            return false;

        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch
        {
            // 进程已退出或 pid 已被复用，按未跟踪处理。
            _processIds.TryRemove(id, out _);
            return false;
        }
    }

    /// <summary>启动命令可能是 npm 之类的壳，进程名要稍等才会出现；这里只做有限轮询。</summary>
    private static void WaitForProcessName(DevServiceConfig config, int timeoutMs)
    {
        var processName = DevServiceProcessResolver.ResolveProcessName(config);
        if (processName.Length == 0)
            return;

        var scopeDirectory = DevServiceProcessResolver.HasExplicitProcessName(config)
            ? string.Empty
            : config.WorkingDirectory;

        var deadline = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < deadline)
        {
            try
            {
                foreach (var process in Process.GetProcessesByName(processName))
                {
                    using (process)
                    {
                        if (DevServiceProcessResolver.MatchesWorkingDirectory(process, scopeDirectory))
                            return;
                    }
                }
            }
            catch
            {
                return;
            }

            Thread.Sleep(100);
        }
    }

    private void WaitUntilStopped(DevServiceConfig config, int timeoutMs)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (Environment.TickCount64 < deadline)
        {
            if (!IsRunning(config))
                return;
            Thread.Sleep(200);
        }
    }

    /// <summary>
    /// 为本次启动准备一份可写的空日志并返回路径：默认文件被旧进程占用（仍持有重定向句柄）时
    /// 改用带时间戳的备用文件名，避免因为日志锁导致服务无法启动。
    /// </summary>
    private string BeginLogFile(DevServiceConfig config)
    {
        var basePath = GetLogPath(config);
        var candidate = basePath;
        if (!TryResetLog(candidate))
        {
            var directory = Path.GetDirectoryName(basePath) ?? AppPaths.LogsDirectory;
            var stem = Path.GetFileNameWithoutExtension(basePath);
            candidate = Path.Combine(directory, $"{stem}-{DateTime.Now:yyyyMMdd-HHmmss}.log");
            TryResetLog(candidate);
        }
        _logPaths[config.Id] = candidate;
        return candidate;
    }

    private static bool TryResetLog(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.ReadWrite);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private string CurrentLogPath(DevServiceConfig config) =>
        _logPaths.TryGetValue(config.Id, out var path) ? path : GetLogPath(config);

    /// <summary>往日志文件追加系统消息；服务自身的输出由 cmd 重定向写入同一个文件。写不进去不阻断启停。</summary>
    private static void AppendLogLines(string path, params string[] lines)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
            using var writer = new StreamWriter(stream, new UTF8Encoding(false));
            foreach (var line in lines)
                writer.WriteLine(line);
        }
        catch (IOException)
        {
            // 日志被占用或磁盘不可写时忽略。
        }
        catch (UnauthorizedAccessException)
        {
            // 同上。
        }
    }

    private static void RunAndWait(string command, string workingDirectory, int timeoutMs)
    {
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/c " + command,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
        });
        process?.WaitForExit(timeoutMs);
    }

    private static void KillProcess(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
            process.WaitForExit(5000);
        }
        catch
        {
            // 进程可能已经退出，忽略。
        }
    }

    private static void KillProcessesByName(string processName, string? scopeDirectory)
    {
        Process[] processes;
        try
        {
            processes = Process.GetProcessesByName(processName);
        }
        catch
        {
            return;
        }

        foreach (var process in processes)
        {
            using (process)
            {
                // 推断出来的进程名可能和别的服务重名，结束前必须确认它就在工作目录里。
                if (!DevServiceProcessResolver.MatchesWorkingDirectory(
                        process, scopeDirectory, assumeMatchWhenUnknown: false))
                    continue;

                KillProcess(process);
            }
        }
    }

    private static string GetLogPath(DevServiceConfig config) =>
        DevServiceLog.GetLogPath(DisplayName(config), config.Id);

    private static string ResolveWorkingDirectory(DevServiceConfig config) =>
        config.WorkingDirectory.Length > 0 ? config.WorkingDirectory : AppPaths.UserDataDirectory;

    private static string DisplayName(DevServiceConfig config) =>
        config.Name.Length > 0 ? config.Name : config.StartCommand.Length > 0 ? config.StartCommand : "未命名服务";

    private static bool SameId(string left, string right) =>
        left.Length > 0 && right.Length > 0 && string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static DevServiceConfig Normalize(DevServiceConfig config) => new()
    {
        Id = string.IsNullOrWhiteSpace(config.Id) ? Guid.NewGuid().ToString("N") : config.Id.Trim(),
        Name = config.Name?.Trim() ?? string.Empty,
        WorkingDirectory = config.WorkingDirectory?.Trim().Trim('"') ?? string.Empty,
        StartCommand = config.StartCommand?.Trim() ?? string.Empty,
        StopCommand = config.StopCommand?.Trim() ?? string.Empty,
        ProcessName = NormalizeProcessName(config.ProcessName),
    };

    private static DevServiceConfig Clone(DevServiceConfig config) => new()
    {
        Id = config.Id,
        Name = config.Name,
        WorkingDirectory = config.WorkingDirectory,
        StartCommand = config.StartCommand,
        StopCommand = config.StopCommand,
        ProcessName = config.ProcessName,
    };

    private static string NormalizeProcessName(string? value)
    {
        var name = (value ?? string.Empty).Trim().Trim('"');
        if (name.Length == 0)
            return string.Empty;

        name = Path.GetFileName(name);
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }
}
