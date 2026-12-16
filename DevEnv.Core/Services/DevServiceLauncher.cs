using System.Management;

namespace DevEnv.Core.Services;

/// <summary>
/// 开发环境服务的独立进程启动器：通过 WMI <c>Win32_Process.Create</c> 创建进程，
/// 父进程是 WmiPrvSE 而不是 DevEnv，因此 DevEnv 退出、升级重启（taskkill /T）
/// 都不会带走正在运行的服务。
/// </summary>
public static class DevServiceLauncher
{
    /// <summary>SW_HIDE：后台运行，不弹控制台窗口。经 WMI 嵌入实例设置 CreateFlags
    /// （CREATE_NO_WINDOW）始终返回参数无效，实测只有 ShowWindow 可用。</summary>
    private const ushort HideWindow = 0;

    /// <summary>
    /// 启动命令行：<c>cmd.exe</c> + UTF-8 代码页 + 整组输出重定向到日志文件；命令退出时
    /// 补一行退出代码（<c>/v:on</c> 延迟展开 <c>!errorlevel!</c>，因为整行在解析时就展开了
    /// <c>%ERRORLEVEL%</c>）。WMI 的 CommandLine 必须自带可执行文件名，不能像
    /// <see cref="System.Diagnostics.ProcessStartInfo"/> 那样拆成 FileName + Arguments。
    /// </summary>
    public static string BuildStartCommandLine(string startCommand, string logPath) =>
        "cmd.exe /v:on /c chcp 65001>nul & ( " + startCommand + " ) >> \"" + logPath + "\" 2>&1" +
        " & echo [devenv] 进程已退出（退出代码 !errorlevel!）>> \"" + logPath + "\"";

    /// <summary>以独立进程创建命令行；返回 WMI 的 ReturnValue（0 为成功）与子进程 pid。</summary>
    public static (int ReturnCode, int ProcessId) CreateDetached(string commandLine, string workingDirectory)
    {
        using var processClass = new ManagementClass("Win32_Process");
        var parameters = processClass.GetMethodParameters("Create");
        parameters["CommandLine"] = commandLine;
        if (!string.IsNullOrWhiteSpace(workingDirectory))
            parameters["CurrentDirectory"] = workingDirectory;

        using var startupClass = new ManagementClass("Win32_ProcessStartup");
        var startup = startupClass.CreateInstance();
        startup["ShowWindow"] = HideWindow;
        parameters["ProcessStartupInformation"] = startup;

        using var result = processClass.InvokeMethod("Create", parameters, null);
        var returnCode = Convert.ToInt32(result?["ReturnValue"] ?? unchecked((uint)0xFFFFFFFF));
        var processId = Convert.ToInt32(result?["ProcessId"] ?? 0u);
        return (returnCode, processId);
    }
}
