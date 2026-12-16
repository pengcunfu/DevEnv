using DevEnv.Core.Services;
using Xunit;

namespace DevEnv.Tests;

/// <summary>DevServiceLauncher 的启动命令行拼装规则。</summary>
public sealed class DevServiceLauncherTests
{
    [Fact]
    public void BuildStartCommandLine_UsesUtf8CodePageAndGroupedRedirect()
    {
        var line = DevServiceLauncher.BuildStartCommandLine("redis-server.exe", @"D:\log\redis.log");

        // 延迟展开退出代码需要 /v:on；整组重定向保证复合命令的输出都进日志。
        Assert.StartsWith("cmd.exe /v:on /c chcp 65001>nul & ( redis-server.exe )", line, StringComparison.Ordinal);
        Assert.Contains(" >> \"D:\\log\\redis.log\" 2>&1", line, StringComparison.Ordinal);
        Assert.Contains("!errorlevel!", line, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildStartCommandLine_KeepsCompoundCommandInsideGroup()
    {
        var line = DevServiceLauncher.BuildStartCommandLine("a.exe --x & b.exe --y", @"C:\s log\s.log");

        // 复合命令必须整体包在重定向组内，否则前半段的输出进不了日志。
        Assert.Contains("( a.exe --x & b.exe --y ) >> \"C:\\s log\\s.log\" 2>&1", line, StringComparison.Ordinal);
    }
}
