namespace DevEnv.Core.SystemMonitor.Models;

/// <summary>首页系统监控的显示项与刷新频率，保存在用户数据目录。</summary>
public sealed class SystemMonitorSettings
{
    public bool ShowCpu { get; set; } = true;
    public bool ShowMemory { get; set; } = true;
    public bool ShowDisk { get; set; } = true;
    public bool ShowGpu { get; set; } = true;
    public bool ShowPartitions { get; set; } = true;
    public bool ShowPerCore { get; set; } = true;
    public bool ShowNetwork { get; set; } = true;
    public bool ShowTopProcess { get; set; } = true;
    public bool ShowCounters { get; set; } = true;
    public bool ShowSystemDetail { get; set; } = true;
    public bool ShowRuntime { get; set; } = true;

    /// <summary>界面轮询间隔，毫秒。允许 500–10000，默认 1 秒。</summary>
    public int RefreshIntervalMs { get; set; } = 1000;

    public SystemMonitorSettings Clone() => (SystemMonitorSettings)MemberwiseClone();

    public static SystemMonitorSettings Normalize(SystemMonitorSettings? settings)
    {
        SystemMonitorSettings result = settings?.Clone() ?? new SystemMonitorSettings();
        result.RefreshIntervalMs = Math.Clamp(result.RefreshIntervalMs, 500, 10_000);
        return result;
    }
}
