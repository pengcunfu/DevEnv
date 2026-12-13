namespace DevEnv.Core.SystemMonitor.Models;

/// <summary>
/// 首页系统监控的一份完整快照。所有数值保持原始单位，界面按当前主题统一格式化，
/// 避免后端把展示文案写死。采样失败的分区会降级为零值，并在 <see cref="StatusHint"/> 中说明。
/// </summary>
public sealed class SystemMonitorSnapshot
{
    public DateTime Timestamp { get; init; }
    public string Hostname { get; init; } = string.Empty;
    public CpuSnapshot Cpu { get; init; } = new();
    public MemorySnapshot Memory { get; init; } = new();
    public DiskSnapshot Disk { get; init; } = new();
    public GpuSnapshot? Gpu { get; init; }
    public NetworkSnapshot Network { get; init; } = new();
    public TopProcessSnapshot TopProcess { get; init; } = new();
    public SystemCountersSnapshot Counters { get; init; } = new();
    public RuntimeSnapshot Runtime { get; init; } = new();
    public string? StatusHint { get; init; }
}

public sealed class CpuSnapshot
{
    public double UsagePercent { get; init; }
    public double UserPercent { get; init; }
    public double SystemPercent { get; init; }
    public string Name { get; init; } = string.Empty;
    public int PhysicalCores { get; init; }
    public int LogicalCores { get; init; }
    public int FrequencyMhz { get; init; }
    public double ContextSwitchesPerSecond { get; init; }
    public double InterruptsPerSecond { get; init; }
    public IReadOnlyList<double> PerCorePercent { get; init; } = [];
    public double MaxCorePercent { get; init; }
}

public sealed class MemorySnapshot
{
    public long TotalBytes { get; init; }
    public long UsedBytes { get; init; }
    public long AvailableBytes { get; init; }
    public double UsagePercent { get; init; }
    public long CommitUsedBytes { get; init; }
    public long CommitLimitBytes { get; init; }
    public long CacheBytes { get; init; }
    public long SwapUsedBytes { get; init; }
    public long SwapTotalBytes { get; init; }
}

public sealed class DiskSnapshot
{
    public string SystemDrive { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public bool IoAvailable { get; init; }
    public double UsagePercent { get; init; }
    public long TotalBytes { get; init; }
    public long UsedBytes { get; init; }
    public long FreeBytes { get; init; }
    public double ReadBytesPerSecond { get; init; }
    public double WriteBytesPerSecond { get; init; }
    public double ActivityPercent { get; init; }
    public double? ReadLatencyMs { get; init; }
    public double? WriteLatencyMs { get; init; }
    public IReadOnlyList<PartitionSnapshot> OtherPartitions { get; init; } = [];
}

public sealed class PartitionSnapshot
{
    public string Name { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public double UsagePercent { get; init; }
    public long TotalBytes { get; init; }
    public long UsedBytes { get; init; }
    public long FreeBytes { get; init; }
}

public sealed class GpuSnapshot
{
    public string Name { get; init; } = string.Empty;
    public double UsagePercent { get; init; }
    public double? MemoryUsedMb { get; init; }
    public double? MemoryTotalMb { get; init; }
    public double? TemperatureC { get; init; }
    public double? PowerWatts { get; init; }
    public double? PowerLimitWatts { get; init; }
    public double? FanPercent { get; init; }
    public double? ClockMhz { get; init; }
}

public sealed class NetworkSnapshot
{
    public double DownloadBytesPerSecond { get; init; }
    public double UploadBytesPerSecond { get; init; }
    public double PacketsReceivedPerSecond { get; init; }
    public double PacketsSentPerSecond { get; init; }
    public long TotalReceivedBytes { get; init; }
    public long TotalSentBytes { get; init; }
    public long ErrorCount { get; init; }
    public long DropCount { get; init; }
    public string InterfaceName { get; init; } = string.Empty;
    public string Ipv4 { get; init; } = string.Empty;
}

public sealed class TopProcessSnapshot
{
    public TopProcessEntry? Cpu { get; init; }
    public TopProcessEntry? Memory { get; init; }
}

public sealed class TopProcessEntry
{
    public string Name { get; init; } = string.Empty;
    public int ProcessId { get; init; }
    public double CpuPercent { get; init; }
    public long MemoryBytes { get; init; }
}

public sealed class SystemCountersSnapshot
{
    public int ProcessCount { get; init; }
    public int ThreadCount { get; init; }
    public int HandleCount { get; init; }
}

public sealed class RuntimeSnapshot
{
    public long UptimeSeconds { get; init; }
    public DateTime BootTime { get; init; }
    public int? BatteryPercent { get; init; }
    public bool? BatteryCharging { get; init; }
    public long? BatterySecondsLeft { get; init; }
}
