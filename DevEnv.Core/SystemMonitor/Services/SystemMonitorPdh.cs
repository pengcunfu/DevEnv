using DevEnv.Core.SystemMonitor.Native;

namespace DevEnv.Core.SystemMonitor.Services;

/// <summary>
/// 用 PDH 读取物理磁盘与系统级速率。英文计数器名在本地化 Windows 上同样可用
/// （PdhAddEnglishCounter），读取失败时全部返回 0，不影响其它监控项。
/// </summary>
internal sealed class SystemMonitorPdh : IDisposable
{
    private IntPtr _query;
    private IntPtr _readBytes;
    private IntPtr _writeBytes;
    private IntPtr _activity;
    private IntPtr _readLatency;
    private IntPtr _writeLatency;
    private IntPtr _contextSwitches;
    private bool _ready;

    public SystemMonitorPdh()
    {
        if (SystemMonitorNative.PdhOpenQuery(null, IntPtr.Zero, out _query) != 0)
        {
            _query = IntPtr.Zero;
            return;
        }

        _readBytes = Add(@"\PhysicalDisk(_Total)\Disk Read Bytes/sec");
        _writeBytes = Add(@"\PhysicalDisk(_Total)\Disk Write Bytes/sec");
        _activity = Add(@"\PhysicalDisk(_Total)\% Disk Time");
        _readLatency = Add(@"\PhysicalDisk(_Total)\Avg. Disk sec/Read");
        _writeLatency = Add(@"\PhysicalDisk(_Total)\Avg. Disk sec/Write");
        _contextSwitches = Add(@"\System\Context Switches/sec");
    }

    public bool IsAvailable => _query != IntPtr.Zero;

    public double ReadBytesPerSecond { get; private set; }
    public double WriteBytesPerSecond { get; private set; }
    public double ActivityPercent { get; private set; }
    public double? ReadLatencyMs { get; private set; }
    public double? WriteLatencyMs { get; private set; }
    public double ContextSwitchesPerSecond { get; private set; }

    public void Sample()
    {
        if (_query == IntPtr.Zero)
            return;
        if (SystemMonitorNative.PdhCollectQueryData(_query) != 0)
            return;

        // PDH 的速率计数器需要两次采集；第一次只建立基线。
        if (!_ready)
        {
            _ready = true;
            return;
        }

        ReadBytesPerSecond = Math.Max(0, Read(_readBytes));
        WriteBytesPerSecond = Math.Max(0, Read(_writeBytes));
        ActivityPercent = SystemMonitorMath.ClampPercent(Read(_activity));

        double? readLatency = TryRead(_readLatency);
        double? writeLatency = TryRead(_writeLatency);
        ReadLatencyMs = readLatency is > 0 ? readLatency * 1000.0 : null;
        WriteLatencyMs = writeLatency is > 0 ? writeLatency * 1000.0 : null;
        ContextSwitchesPerSecond = Math.Max(0, Read(_contextSwitches));
    }

    private IntPtr Add(string path)
    {
        if (_query == IntPtr.Zero)
            return IntPtr.Zero;
        if (SystemMonitorNative.PdhAddEnglishCounter(_query, path, IntPtr.Zero, out IntPtr counter) != 0)
            return IntPtr.Zero;
        return counter;
    }

    private static double Read(IntPtr counter)
    {
        return TryRead(counter) ?? 0;
    }

    private static double? TryRead(IntPtr counter)
    {
        if (counter == IntPtr.Zero)
            return null;
        if (SystemMonitorNative.PdhGetFormattedCounterValue(
                counter,
                SystemMonitorNative.PdhFmtDouble,
                out _,
                out SystemMonitorNative.PdhFormattedCounterValue value) != 0)
        {
            return null;
        }

        // 0 = VALID_DATA，1 = NEW_DATA；其余是无效 / 不可用。
        return value.Status <= 1 && double.IsFinite(value.DoubleValue) ? value.DoubleValue : null;
    }

    public void Dispose()
    {
        if (_query != IntPtr.Zero)
        {
            SystemMonitorNative.PdhCloseQuery(_query);
            _query = IntPtr.Zero;
        }
    }
}
