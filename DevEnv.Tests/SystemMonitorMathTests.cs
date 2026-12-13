using DevEnv.Core.SystemMonitor.Services;

namespace DevEnv.Tests;

public sealed class SystemMonitorMathTests
{
    [Theory]
    [InlineData(double.NaN, 0)]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]
    [InlineData(42.5, 42.5)]
    [InlineData(100, 100)]
    [InlineData(120, 100)]
    public void ClampPercent_StaysInRange(double value, double expected)
    {
        Assert.Equal(expected, SystemMonitorMath.ClampPercent(value));
    }

    [Fact]
    public void Percent_HandlesZeroAndFullUsage()
    {
        using var _ = new InvariantCultureScope();
        Assert.Equal(0, SystemMonitorMath.Percent(0, 100));
        Assert.Equal(0, SystemMonitorMath.Percent(10, 0));
        Assert.Equal(25, SystemMonitorMath.Percent(25, 100));
        Assert.Equal(100, SystemMonitorMath.Percent(120, 100));
    }

    [Fact]
    public void CpuUsage_SubtractsIdleTimeFromKernelTime()
    {
        using var _ = new InvariantCultureScope();
        Assert.Equal(25, SystemMonitorMath.CpuUsage(75, 75, 25));
        Assert.Equal(0, SystemMonitorMath.CpuUsage(100, 80, 20));
        Assert.Equal(0, SystemMonitorMath.CpuUsage(0, 0, 0));
    }

    [Fact]
    public void DeltaAndRate_IgnoreCounterReset()
    {
        using var _ = new InvariantCultureScope();
        Assert.Equal(0, SystemMonitorMath.Delta(90, 100));
        Assert.Equal(50, SystemMonitorMath.Delta(150, 100));
        Assert.Equal(25, SystemMonitorMath.Rate(150, 100, 2));
        Assert.Equal(0, SystemMonitorMath.Rate(150, 100, 0));
    }

    [Fact]
    public void ProcessCpuPercent_UsesLogicalCoreCountAndClamps()
    {
        using var _ = new InvariantCultureScope();
        // 1 秒内消耗 4 个核的 CPU 时间（4 * 10,000,000 * 100ns），8 核机器上为 50%。
        Assert.Equal(50, SystemMonitorMath.ProcessCpuPercent(40_000_000, 1, 8));
        Assert.Equal(100, SystemMonitorMath.ProcessCpuPercent(100_000_000, 1, 1));
        Assert.Equal(0, SystemMonitorMath.ProcessCpuPercent(0, 1, 8));
        Assert.Equal(0, SystemMonitorMath.ProcessCpuPercent(1, 0, 8));
    }
}
