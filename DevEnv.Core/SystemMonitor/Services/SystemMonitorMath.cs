namespace DevEnv.Core.SystemMonitor.Services;

/// <summary>采样计算的纯函数，方便单元测试锁住除零、回绕与百分比边界。</summary>
public static class SystemMonitorMath
{
    public static double ClampPercent(double value)
    {
        if (double.IsNaN(value) || value <= 0)
            return 0;
        return value >= 100 ? 100 : value;
    }

    public static double Percent(long part, long total)
    {
        if (part <= 0 || total <= 0)
            return 0;
        return ClampPercent(part * 100.0 / total);
    }

    /// <summary>两次采样的累计计数差；计数器回绕或进程重启时按 0 处理。</summary>
    public static double Delta(long current, long previous)
    {
        long delta = current - previous;
        return delta > 0 ? delta : 0;
    }

    public static double Rate(long current, long previous, double seconds)
    {
        if (seconds <= 0)
            return 0;
        return Delta(current, previous) / seconds;
    }

    /// <summary>CPU 总占用：kernel 时间包含 idle，所以总时间要扣掉空闲时间。</summary>
    public static double CpuUsage(long idleDelta, long kernelDelta, long userDelta)
    {
        double total = kernelDelta + userDelta;
        if (total <= 0)
            return 0;
        return ClampPercent((total - idleDelta) / total * 100.0);
    }

    /// <summary>进程 CPU 占用，与任务管理器一致：除以逻辑处理器数。</summary>
    public static double ProcessCpuPercent(long cpuDelta100Ns, double seconds, int logicalCores)
    {
        if (cpuDelta100Ns <= 0 || seconds <= 0)
            return 0;
        int cores = Math.Max(1, logicalCores);
        return ClampPercent(cpuDelta100Ns / (seconds * 10_000_000.0) * 100.0 / cores);
    }
}
