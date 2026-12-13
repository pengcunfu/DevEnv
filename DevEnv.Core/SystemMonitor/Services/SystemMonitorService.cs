using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using DevEnv.Core.Models;
using DevEnv.Core.SystemMonitor.Models;
using DevEnv.Core.SystemMonitor.Native;
using Microsoft.Win32;

namespace DevEnv.Core.SystemMonitor.Services;

/// <summary>
/// 首页系统监控的采样入口。数据来自 Win32 / NT 原生接口，只有 GPU 需要调用
/// nvidia-smi；所有采样都在调用线程完成，界面按自己的节奏轮询。
/// </summary>
public sealed class SystemMonitorService : IDisposable
{
    private const int TopProcessIntervalSeconds = 2;
    private const int GpuRefreshSeconds = 3;
    private const int MinimumSnapshotIntervalMs = 250;
    private const int MaxProcessSnapshotBytes = 64 << 20;

    private static readonly string[] VirtualAdapterHints =
    [
        "vethernet", "virtual", "vmware", "virtualbox", "tap", "tun",
        "clash", "tailscale", "zerotier", "meta", "loopback", "pseudo",
    ];

    private readonly object _gate = new();
    private readonly SystemMonitorSettingsStore _settingsStore;
    private readonly SystemMonitorPdh _pdh;
    private readonly int _logicalCores;
    private readonly int _physicalCores;
    private readonly string _cpuName;
    private readonly int _cpuFrequencyMhz;
    private readonly string _systemRoot;
    private readonly string _systemDrive;

    private SystemMonitorSettings _settings;
    private SystemMonitorNative.FileTime _previousIdle;
    private SystemMonitorNative.FileTime _previousKernel;
    private SystemMonitorNative.FileTime _previousUser;
    private long _previousCpuTimestamp;
    private SystemMonitorNative.ProcessorPerformanceInformation[] _previousCores = [];
    private NetworkTotals _previousNetwork = new();
    private long _previousNetworkTimestamp;
    private Dictionary<int, ProcessBaseline> _previousProcesses = [];
    private long _previousProcessTimestamp;
    private DateTime _nextProcessSampleUtc = DateTime.MinValue;
    private TopProcessSnapshot _topProcess = new();
    private GpuSnapshot? _gpuSnapshot;
    private DateTime _nextGpuSampleUtc = DateTime.MinValue;
    private string? _nvidiaSmiPath;
    private bool _nvidiaSmiSearched;
    private SystemMonitorSnapshot? _lastSnapshot;
    private long _lastSnapshotTimestamp;
    private bool _disposed;

    public SystemMonitorService()
        : this(new SystemMonitorSettingsStore())
    {
    }

    public SystemMonitorService(SystemMonitorSettingsStore settingsStore)
    {
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _settings = settingsStore.Load();
        _logicalCores = Math.Max(1, Environment.ProcessorCount);
        _physicalCores = ReadPhysicalCoreCount(_logicalCores);
        (_cpuName, _cpuFrequencyMhz) = ReadCpuIdentity();
        _systemRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
        _systemDrive = _systemRoot.TrimEnd('\\');
        _pdh = new SystemMonitorPdh();

        PrimeCpu();
        PrimeNetwork();
    }

    public SystemMonitorSettings GetSettings()
    {
        lock (_gate)
            return _settings.Clone();
    }

    public OperationResult SaveSettings(SystemMonitorSettings settings)
    {
        SystemMonitorSettings normalized = SystemMonitorSettings.Normalize(settings);
        try
        {
            lock (_gate)
            {
                _settingsStore.Save(normalized);
                _settings = normalized;
            }
            return OperationResult.Success("监控显示项已保存");
        }
        catch (Exception ex)
        {
            return OperationResult.Fail($"保存监控显示项失败：{ex.Message}");
        }
    }

    public SystemMonitorSnapshot Collect()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            long now = Stopwatch.GetTimestamp();
            if (_lastSnapshot is not null
                && Stopwatch.GetElapsedTime(_lastSnapshotTimestamp, now).TotalMilliseconds
                    < MinimumSnapshotIntervalMs)
            {
                return _lastSnapshot;
            }

            var hints = new List<string>();
            _pdh.Sample();

            CpuSnapshot cpu = CollectCpu(now, hints);
            (MemorySnapshot memory, SystemMonitorNative.PerformanceInformation? performance) =
                CollectMemory(hints);
            DiskSnapshot disk = CollectDisk(hints);
            GpuSnapshot? gpu = CollectGpu();
            NetworkSnapshot network = CollectNetwork(now);
            TopProcessSnapshot topProcess = CollectTopProcess(now, hints);
            SystemCountersSnapshot counters = CollectCounters(performance, hints);
            RuntimeSnapshot runtime = CollectRuntime();

            var snapshot = new SystemMonitorSnapshot
            {
                Timestamp = DateTime.Now,
                Hostname = Environment.MachineName,
                Cpu = cpu,
                Memory = memory,
                Disk = disk,
                Gpu = gpu,
                Network = network,
                TopProcess = topProcess,
                Counters = counters,
                Runtime = runtime,
                StatusHint = hints.Count == 0
                    ? null
                    : string.Join("；", hints.Distinct(StringComparer.Ordinal)),
            };

            _lastSnapshot = snapshot;
            _lastSnapshotTimestamp = now;
            return snapshot;
        }
    }

    private void PrimeCpu()
    {
        if (TryReadSystemTimes(
                out SystemMonitorNative.FileTime idle,
                out SystemMonitorNative.FileTime kernel,
                out SystemMonitorNative.FileTime user))
        {
            _previousIdle = idle;
            _previousKernel = kernel;
            _previousUser = user;
            _previousCpuTimestamp = Stopwatch.GetTimestamp();
        }

        _previousCores = QueryProcessorPerformance();
    }

    private void PrimeNetwork()
    {
        _previousNetwork = ReadNetworkTotals();
        _previousNetworkTimestamp = Stopwatch.GetTimestamp();
    }

    private CpuSnapshot CollectCpu(long now, List<string> hints)
    {
        double elapsed = Stopwatch.GetElapsedTime(_previousCpuTimestamp, now).TotalSeconds;
        double usage = 0;
        double userPercent = 0;
        double systemPercent = 0;

        if (TryReadSystemTimes(
                out SystemMonitorNative.FileTime idle,
                out SystemMonitorNative.FileTime kernel,
                out SystemMonitorNative.FileTime user))
        {
            double idleDelta = Delta(idle.Value, _previousIdle.Value);
            double kernelDelta = Delta(kernel.Value, _previousKernel.Value);
            double userDelta = Delta(user.Value, _previousUser.Value);
            double total = kernelDelta + userDelta;
            if (elapsed > 0 && total > 0)
            {
                usage = SystemMonitorMath.CpuUsage(
                    (long)idleDelta, (long)kernelDelta, (long)userDelta);
                userPercent = SystemMonitorMath.ClampPercent(userDelta / total * 100.0);
                systemPercent = SystemMonitorMath.ClampPercent(
                    Math.Max(0, kernelDelta - idleDelta) / total * 100.0);
            }

            _previousIdle = idle;
            _previousKernel = kernel;
            _previousUser = user;
            _previousCpuTimestamp = now;
        }
        else
        {
            hints.Add("CPU 时间采样失败");
        }

        SystemMonitorNative.ProcessorPerformanceInformation[] cores = QueryProcessorPerformance();
        var perCore = new double[cores.Length];
        ulong interrupts = 0;
        if (_previousCores.Length == cores.Length)
        {
            for (var i = 0; i < cores.Length; i++)
            {
                SystemMonitorNative.ProcessorPerformanceInformation current = cores[i];
                SystemMonitorNative.ProcessorPerformanceInformation previous = _previousCores[i];
                perCore[i] = SystemMonitorMath.CpuUsage(
                    DeltaLong(current.IdleTime, previous.IdleTime),
                    DeltaLong(current.KernelTime, previous.KernelTime),
                    DeltaLong(current.UserTime, previous.UserTime));
                interrupts += unchecked(current.InterruptCount - previous.InterruptCount);
            }
        }
        _previousCores = cores;

        return new CpuSnapshot
        {
            UsagePercent = usage,
            UserPercent = userPercent,
            SystemPercent = systemPercent,
            Name = _cpuName,
            PhysicalCores = _physicalCores,
            LogicalCores = _logicalCores,
            FrequencyMhz = _cpuFrequencyMhz,
            ContextSwitchesPerSecond = _pdh.ContextSwitchesPerSecond,
            InterruptsPerSecond = elapsed > 0 ? interrupts / elapsed : 0,
            PerCorePercent = perCore,
            MaxCorePercent = perCore.Length == 0 ? 0 : perCore.Max(),
        };
    }

    private (MemorySnapshot Memory, SystemMonitorNative.PerformanceInformation? Performance)
        CollectMemory(List<string> hints)
    {
        var status = new SystemMonitorNative.MemoryStatusEx
        {
            Length = (uint)Marshal.SizeOf<SystemMonitorNative.MemoryStatusEx>(),
        };

        long total = 0;
        long available = 0;
        long pageFileTotal = 0;
        double usage = 0;
        if (SystemMonitorNative.GlobalMemoryStatusEx(ref status))
        {
            total = status.TotalPhys > long.MaxValue ? long.MaxValue : (long)status.TotalPhys;
            available = status.AvailPhys > long.MaxValue ? long.MaxValue : (long)status.AvailPhys;
            pageFileTotal = status.TotalPageFile > long.MaxValue
                ? long.MaxValue
                : (long)status.TotalPageFile;
            usage = status.MemoryLoad;
        }
        else
        {
            hints.Add("内存状态读取失败");
        }

        SystemMonitorNative.PerformanceInformation? performance = null;
        long commitUsed = 0;
        long commitLimit = 0;
        long cache = 0;
        if (SystemMonitorNative.GetPerformanceInfo(
                out SystemMonitorNative.PerformanceInformation info,
                (uint)Marshal.SizeOf<SystemMonitorNative.PerformanceInformation>()))
        {
            performance = info;
            commitUsed = ToBytes(info.CommitTotal, info.PageSize);
            commitLimit = ToBytes(info.CommitLimit, info.PageSize);
            cache = ToBytes(info.SystemCache, info.PageSize);
        }
        else
        {
            hints.Add("系统提交内存读取失败");
        }

        long used = Math.Max(0, total - available);
        if (total > 0)
            usage = SystemMonitorMath.Percent(used, total);

        long swapTotal = Math.Max(0, pageFileTotal - total);
        long swapUsed = performance is null ? 0 : Math.Max(0, commitUsed - used);
        return (new MemorySnapshot
        {
            TotalBytes = total,
            UsedBytes = used,
            AvailableBytes = available,
            UsagePercent = SystemMonitorMath.ClampPercent(usage),
            CommitUsedBytes = commitUsed,
            CommitLimitBytes = commitLimit,
            CacheBytes = cache,
            SwapUsedBytes = swapUsed,
            SwapTotalBytes = swapTotal,
        }, performance);
    }

    private DiskSnapshot CollectDisk(List<string> hints)
    {
        long total = 0;
        long free = 0;
        long used = 0;
        double usage = 0;
        var label = string.Empty;

        try
        {
            var drive = new DriveInfo(_systemRoot);
            if (drive.IsReady)
            {
                total = drive.TotalSize;
                free = drive.TotalFreeSpace;
                used = Math.Max(0, total - free);
                usage = SystemMonitorMath.Percent(used, total);
                label = drive.VolumeLabel;
            }
        }
        catch
        {
            hints.Add("系统盘读取失败");
        }

        var partitions = new List<PartitionSnapshot>();
        try
        {
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                if (!drive.IsReady
                    || drive.DriveType is not (DriveType.Fixed or DriveType.Removable)
                    || string.Equals(drive.Name, _systemRoot, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                try
                {
                    long partitionTotal = drive.TotalSize;
                    long partitionFree = drive.TotalFreeSpace;
                    long partitionUsed = Math.Max(0, partitionTotal - partitionFree);
                    partitions.Add(new PartitionSnapshot
                    {
                        Name = drive.Name.TrimEnd('\\'),
                        Label = drive.VolumeLabel,
                        TotalBytes = partitionTotal,
                        FreeBytes = partitionFree,
                        UsedBytes = partitionUsed,
                        UsagePercent = SystemMonitorMath.Percent(partitionUsed, partitionTotal),
                    });
                }
                catch
                {
                    // 单个分区不可访问时跳过，不影响整份快照。
                }
            }
        }
        catch
        {
            // 枚举分区失败时保留系统盘信息。
        }

        return new DiskSnapshot
        {
            SystemDrive = _systemDrive,
            Label = label,
            IoAvailable = _pdh.IsAvailable,
            UsagePercent = usage,
            TotalBytes = total,
            UsedBytes = used,
            FreeBytes = free,
            ReadBytesPerSecond = _pdh.ReadBytesPerSecond,
            WriteBytesPerSecond = _pdh.WriteBytesPerSecond,
            ActivityPercent = _pdh.ActivityPercent,
            ReadLatencyMs = _pdh.ReadLatencyMs,
            WriteLatencyMs = _pdh.WriteLatencyMs,
            OtherPartitions = partitions,
        };
    }

    private NetworkSnapshot CollectNetwork(long now)
    {
        NetworkTotals current = ReadNetworkTotals();
        double elapsed = Stopwatch.GetElapsedTime(_previousNetworkTimestamp, now).TotalSeconds;
        NetworkTotals previous = _previousNetwork;

        var snapshot = new NetworkSnapshot
        {
            DownloadBytesPerSecond = Rate(current.ReceivedBytes, previous.ReceivedBytes, elapsed),
            UploadBytesPerSecond = Rate(current.SentBytes, previous.SentBytes, elapsed),
            PacketsReceivedPerSecond = Rate(current.ReceivedPackets, previous.ReceivedPackets, elapsed),
            PacketsSentPerSecond = Rate(current.SentPackets, previous.SentPackets, elapsed),
            TotalReceivedBytes = current.ReceivedBytes,
            TotalSentBytes = current.SentBytes,
            ErrorCount = current.Errors,
            DropCount = current.Drops,
            InterfaceName = current.InterfaceName,
            Ipv4 = current.Ipv4,
        };

        _previousNetwork = current;
        _previousNetworkTimestamp = now;
        return snapshot;
    }

    private NetworkTotals ReadNetworkTotals()
    {
        long received = 0;
        long sent = 0;
        long receivedPackets = 0;
        long sentPackets = 0;
        long errors = 0;
        long drops = 0;
        var bestScore = -1;
        var bestName = string.Empty;
        var bestIpv4 = string.Empty;

        try
        {
            foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (adapter.OperationalStatus != OperationalStatus.Up
                    || adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback
                        or NetworkInterfaceType.Tunnel)
                {
                    continue;
                }

                IPInterfaceStatistics statistics;
                try
                {
                    statistics = adapter.GetIPStatistics();
                }
                catch
                {
                    continue;
                }

                received += statistics.BytesReceived;
                sent += statistics.BytesSent;
                receivedPackets += statistics.UnicastPacketsReceived
                    + statistics.NonUnicastPacketsReceived;
                sentPackets += statistics.UnicastPacketsSent
                    + statistics.NonUnicastPacketsSent;
                errors += statistics.IncomingPacketsWithErrors
                    + statistics.OutgoingPacketsWithErrors;
                drops += statistics.IncomingPacketsDiscarded
                    + statistics.OutgoingPacketsDiscarded;

                string? ipv4 = null;
                try
                {
                    ipv4 = adapter.GetIPProperties().UnicastAddresses
                        .FirstOrDefault(address =>
                            address.Address.AddressFamily == AddressFamily.InterNetwork)
                        ?.Address.ToString();
                }
                catch
                {
                    continue;
                }
                if (string.IsNullOrWhiteSpace(ipv4)
                    || ipv4.StartsWith("127.", StringComparison.Ordinal)
                    || ipv4.StartsWith("169.254.", StringComparison.Ordinal))
                {
                    continue;
                }

                string identity = $"{adapter.Name} {adapter.Description}".ToLowerInvariant();
                var score = 4;
                if (IsPrivateIpv4(ipv4))
                    score += 3;
                if (!VirtualAdapterHints.Any(identity.Contains))
                    score += 2;
                if (identity.Contains("wlan")
                    || identity.Contains("wi-fi")
                    || identity.Contains("wifi")
                    || identity.Contains("以太网")
                    || identity.Contains("ethernet"))
                {
                    score += 2;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    bestName = string.IsNullOrWhiteSpace(adapter.Name)
                        ? adapter.Description
                        : adapter.Name;
                    bestIpv4 = ipv4;
                }
            }
        }
        catch
        {
            // 网络接口枚举失败时返回零值，界面显示未连接。
        }

        return new NetworkTotals
        {
            ReceivedBytes = received,
            SentBytes = sent,
            ReceivedPackets = receivedPackets,
            SentPackets = sentPackets,
            Errors = errors,
            Drops = drops,
            InterfaceName = bestName,
            Ipv4 = bestIpv4,
        };
    }

    private TopProcessSnapshot CollectTopProcess(long now, List<string> hints)
    {
        DateTime utcNow = DateTime.UtcNow;
        if (_previousProcesses.Count > 0 && utcNow < _nextProcessSampleUtc)
            return _topProcess;

        List<NativeProcessSample> processes = QueryProcesses();
        if (processes.Count == 0)
        {
            hints.Add("进程快照读取失败");
            return _topProcess;
        }

        double elapsed = Stopwatch.GetElapsedTime(_previousProcessTimestamp, now).TotalSeconds;
        var current = new Dictionary<int, ProcessBaseline>(processes.Count);
        TopProcessEntry? bestCpu = null;
        TopProcessEntry? bestMemory = null;

        foreach (NativeProcessSample process in processes)
        {
            string name = string.IsNullOrWhiteSpace(process.Name)
                ? $"PID {process.ProcessId}"
                : process.Name;
            current[process.ProcessId] = new ProcessBaseline(
                process.CpuTime100Ns, name, process.WorkingSetBytes);

            if (process.ProcessId == 0)
                continue;

            if (process.WorkingSetBytes > 0
                && (bestMemory is null || process.WorkingSetBytes > bestMemory.MemoryBytes))
            {
                bestMemory = new TopProcessEntry
                {
                    Name = name,
                    ProcessId = process.ProcessId,
                    MemoryBytes = process.WorkingSetBytes,
                };
            }

            if (elapsed < 0.5
                || !_previousProcesses.TryGetValue(process.ProcessId, out ProcessBaseline previous))
            {
                continue;
            }

            double percent = SystemMonitorMath.ProcessCpuPercent(
                DeltaLong(process.CpuTime100Ns, previous.CpuTime100Ns),
                elapsed,
                _logicalCores);
            if (percent > 0 && (bestCpu is null || percent > bestCpu.CpuPercent))
            {
                bestCpu = new TopProcessEntry
                {
                    Name = name,
                    ProcessId = process.ProcessId,
                    CpuPercent = percent,
                    MemoryBytes = process.WorkingSetBytes,
                };
            }
        }

        _previousProcesses = current;
        _previousProcessTimestamp = now;
        _nextProcessSampleUtc = utcNow.AddSeconds(TopProcessIntervalSeconds);
        _topProcess = new TopProcessSnapshot
        {
            Cpu = bestCpu,
            Memory = bestMemory,
        };
        return _topProcess;
    }

    private static SystemCountersSnapshot CollectCounters(
        SystemMonitorNative.PerformanceInformation? performance,
        List<string> hints)
    {
        if (performance is not null)
        {
            return new SystemCountersSnapshot
            {
                ProcessCount = (int)performance.Value.ProcessCount,
                ThreadCount = (int)performance.Value.ThreadCount,
                HandleCount = (int)performance.Value.HandleCount,
            };
        }

        hints.Add("进程 / 线程 / 句柄计数不可用");
        return new SystemCountersSnapshot();
    }

    private static RuntimeSnapshot CollectRuntime()
    {
        long uptimeSeconds = Environment.TickCount64 / 1000;
        int? batteryPercent = null;
        bool? batteryCharging = null;
        long? batterySecondsLeft = null;

        if (SystemMonitorNative.GetSystemPowerStatus(out SystemMonitorNative.SystemPowerStatus power)
            && power.BatteryLifePercent != 255
            && power.BatteryFlag != 128)
        {
            batteryPercent = power.BatteryLifePercent;
            batteryCharging = power.AcLineStatus == 1;
            if (power.BatteryLifeTime is > 0 and < uint.MaxValue)
                batterySecondsLeft = power.BatteryLifeTime;
        }

        return new RuntimeSnapshot
        {
            UptimeSeconds = uptimeSeconds,
            BootTime = DateTime.Now.AddSeconds(-uptimeSeconds),
            BatteryPercent = batteryPercent,
            BatteryCharging = batteryCharging,
            BatterySecondsLeft = batterySecondsLeft,
        };
    }

    private GpuSnapshot? CollectGpu()
    {
        if (!_nvidiaSmiSearched)
        {
            _nvidiaSmiPath = FindNvidiaSmi();
            _nvidiaSmiSearched = true;
        }

        if (_nvidiaSmiPath is null)
            return null;

        DateTime now = DateTime.UtcNow;
        if (now < _nextGpuSampleUtc)
            return _gpuSnapshot;

        _nextGpuSampleUtc = now.AddSeconds(GpuRefreshSeconds);
        GpuSnapshot? sample = QueryNvidiaSmi(_nvidiaSmiPath);
        if (sample is not null)
            _gpuSnapshot = sample;
        return _gpuSnapshot;
    }

    private static string? FindNvidiaSmi()
    {
        string? path = Environment.GetEnvironmentVariable("PATH");
        foreach (string directory in (path ?? string.Empty).Split(
                     Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string candidate = Path.Combine(directory.Trim(), "nvidia-smi.exe");
                if (File.Exists(candidate))
                    return candidate;
            }
            catch
            {
                // PATH 中存在非法路径时继续找。
            }
        }

        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string fallback = Path.Combine(
            programFiles, "NVIDIA Corporation", "NVSMI", "nvidia-smi.exe");
        return File.Exists(fallback) ? fallback : null;
    }

    private static GpuSnapshot? QueryNvidiaSmi(string path)
    {
        const string query =
            "name,utilization.gpu,memory.used,memory.total,temperature.gpu,"
            + "power.draw,fan.speed,clocks.current.graphics,power.limit";

        try
        {
            var startInfo = new ProcessStartInfo(path)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            startInfo.ArgumentList.Add($"--query-gpu={query}");
            startInfo.ArgumentList.Add("--format=csv,noheader,nounits");

            using Process process = Process.Start(startInfo) ?? throw new InvalidOperationException();
            if (!process.WaitForExit(1500))
            {
                try { process.Kill(entireProcessTree: true); } catch { /* 进程已退出 */ }
                return null;
            }

            string output = process.StandardOutput.ReadToEnd().Trim();
            if (output.Length == 0)
                return null;

            string[] lines = output.Split(
                ['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (lines.Length == 0)
                return null;

            string[] fields = lines[0].Split(
                ',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 5)
                return null;

            double? memoryUsed = ParseNullableDouble(fields, 2);
            double? memoryTotal = ParseNullableDouble(fields, 3);
            return new GpuSnapshot
            {
                Name = fields[0],
                UsagePercent = SystemMonitorMath.ClampPercent(ParseNullableDouble(fields, 1) ?? 0),
                MemoryUsedMb = memoryUsed,
                MemoryTotalMb = memoryTotal,
                TemperatureC = ParseNullableDouble(fields, 4),
                PowerWatts = ParseNullableDouble(fields, 5),
                FanPercent = ParseNullableDouble(fields, 6),
                ClockMhz = ParseNullableDouble(fields, 7),
                PowerLimitWatts = ParseNullableDouble(fields, 8),
            };
        }
        catch
        {
            return null;
        }
    }

    private static double? ParseNullableDouble(string[] fields, int index)
    {
        if (index >= fields.Length)
            return null;
        string text = fields[index].Trim();
        if (text.Length == 0
            || text.Contains("N/A", StringComparison.OrdinalIgnoreCase)
            || text.Contains('[', StringComparison.Ordinal))
        {
            return null;
        }
        return double.TryParse(
            text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            ? value
            : null;
    }

    private static bool TryReadSystemTimes(
        out SystemMonitorNative.FileTime idle,
        out SystemMonitorNative.FileTime kernel,
        out SystemMonitorNative.FileTime user)
    {
        return SystemMonitorNative.GetSystemTimes(out idle, out kernel, out user);
    }

    private static SystemMonitorNative.ProcessorPerformanceInformation[] QueryProcessorPerformance()
    {
        int structSize = Marshal.SizeOf<SystemMonitorNative.ProcessorPerformanceInformation>();
        // NtQuerySystemInformation 的处理器性能类要求缓冲区长度是结构体大小的整数倍，
        // 否则即使空间足够也会返回 STATUS_INFO_LENGTH_MISMATCH。
        int size = RoundUp(
            Math.Max(structSize * Math.Max(1, Environment.ProcessorCount), 4096),
            structSize);

        for (var attempt = 0; attempt < 4; attempt++)
        {
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                int status = SystemMonitorNative.NtQuerySystemInformation(
                    SystemMonitorNative.SystemProcessorPerformanceInformationClass,
                    buffer,
                    size,
                    out int needed);

                if (status == SystemMonitorNative.StatusInfoLengthMismatch)
                {
                    size = RoundUp(
                        Math.Max(size * 2, needed > 0 ? needed : structSize),
                        structSize);
                    continue;
                }
                if (status != 0)
                    return [];

                int count = needed > 0 ? needed / structSize : size / structSize;
                count = Math.Clamp(count, 0, 1024);
                var result = new SystemMonitorNative.ProcessorPerformanceInformation[count];
                for (var i = 0; i < count; i++)
                {
                    result[i] = Marshal.PtrToStructure<
                        SystemMonitorNative.ProcessorPerformanceInformation>(
                        IntPtr.Add(buffer, i * structSize));
                }
                return result;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        return [];
    }

    private static int RoundUp(int value, int unit)
    {
        if (value <= 0 || unit <= 0)
            return unit;
        return checked((value + unit - 1) / unit * unit);
    }

    private static List<NativeProcessSample> QueryProcesses()
    {
        int size = 1 << 20;
        for (var attempt = 0; attempt < 8; attempt++)
        {
            IntPtr buffer = Marshal.AllocHGlobal(size);
            try
            {
                int status = SystemMonitorNative.NtQuerySystemInformation(
                    SystemMonitorNative.SystemProcessInformationClass,
                    buffer,
                    size,
                    out int needed);

                if (status == SystemMonitorNative.StatusInfoLengthMismatch)
                {
                    size = Math.Max(size * 2, needed + 65536);
                    if (size > MaxProcessSnapshotBytes)
                        return [];
                    continue;
                }
                if (status != 0)
                    return [];

                return ReadProcessBuffer(buffer, needed > 0 ? needed : size);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        return [];
    }

    private static List<NativeProcessSample> ReadProcessBuffer(IntPtr buffer, int length)
    {
        int structSize = Marshal.SizeOf<SystemMonitorNative.SystemProcessInformation>();
        var processes = new List<NativeProcessSample>();
        var offset = 0;

        while (offset >= 0 && offset + structSize <= length)
        {
            SystemMonitorNative.SystemProcessInformation info =
                Marshal.PtrToStructure<SystemMonitorNative.SystemProcessInformation>(
                    IntPtr.Add(buffer, offset));

            int pid = (int)info.UniqueProcessId.ToInt64();
            string name = string.Empty;
            if (info.ImageName.Buffer != IntPtr.Zero && info.ImageName.Length > 0)
            {
                name = Marshal.PtrToStringUni(
                    info.ImageName.Buffer, info.ImageName.Length / 2) ?? string.Empty;
            }

            long memory = info.WorkingSetPrivateSize > 0
                ? info.WorkingSetPrivateSize
                : (long)Math.Min(info.WorkingSetSize.ToUInt64(), long.MaxValue);
            processes.Add(new NativeProcessSample(
                pid,
                name,
                info.UserTime + info.KernelTime,
                memory));

            if (info.NextEntryOffset == 0)
                break;
            offset += (int)info.NextEntryOffset;
        }

        return processes;
    }

    private static int ReadPhysicalCoreCount(int logicalCores)
    {
        uint length = 0;
        SystemMonitorNative.GetLogicalProcessorInformation(IntPtr.Zero, ref length);
        if (length == 0)
            return logicalCores;

        IntPtr buffer = Marshal.AllocHGlobal((int)length);
        try
        {
            if (!SystemMonitorNative.GetLogicalProcessorInformation(buffer, ref length))
                return logicalCores;

            int structSize = Marshal.SizeOf<SystemMonitorNative.LogicalProcessorInformation>();
            int count = (int)(length / structSize);
            var cores = 0;
            for (var i = 0; i < count; i++)
            {
                SystemMonitorNative.LogicalProcessorInformation info =
                    Marshal.PtrToStructure<SystemMonitorNative.LogicalProcessorInformation>(
                        IntPtr.Add(buffer, i * structSize));
                if (info.Relationship == SystemMonitorNative.RelationProcessorCore)
                    cores++;
            }

            return cores is > 0 and <= 1024 ? cores : logicalCores;
        }
        catch
        {
            return logicalCores;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    private static (string Name, int FrequencyMhz) ReadCpuIdentity()
    {
        try
        {
            using RegistryKey? key = Registry.LocalMachine.OpenSubKey(
                @"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            string? name = key?.GetValue("ProcessorNameString") as string;
            int frequency = key?.GetValue("~MHz") is int mhz ? mhz : 0;
            return (string.IsNullOrWhiteSpace(name) ? "未知处理器" : name.Trim(), frequency);
        }
        catch
        {
            return ("未知处理器", 0);
        }
    }

    private static bool IsPrivateIpv4(string address)
    {
        string[] parts = address.Split('.');
        if (parts.Length != 4
            || !int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int first)
            || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int second))
        {
            return false;
        }

        return first == 10
            || (first == 192 && second == 168)
            || (first == 172 && second is >= 16 and <= 31);
    }

    private static double Delta(ulong current, ulong previous)
    {
        return current >= previous ? current - previous : 0;
    }

    private static long DeltaLong(long current, long previous)
    {
        long delta = current - previous;
        return delta > 0 ? delta : 0;
    }

    private static double Rate(long current, long previous, double seconds)
    {
        return SystemMonitorMath.Rate(current, previous, seconds);
    }

    private static long ToBytes(nuint pages, nuint pageSize)
    {
        ulong pageCount = (ulong)pages;
        ulong size = (ulong)pageSize;
        if (pageCount == 0 || size == 0)
            return 0;
        if (pageCount > (ulong)long.MaxValue / size)
            return long.MaxValue;
        return (long)(pageCount * size);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _pdh.Dispose();
    }

    private sealed class NetworkTotals
    {
        public long ReceivedBytes { get; init; }
        public long SentBytes { get; init; }
        public long ReceivedPackets { get; init; }
        public long SentPackets { get; init; }
        public long Errors { get; init; }
        public long Drops { get; init; }
        public string InterfaceName { get; init; } = string.Empty;
        public string Ipv4 { get; init; } = string.Empty;
    }

    private readonly record struct ProcessBaseline(long CpuTime100Ns, string Name, long MemoryBytes);

    private readonly record struct NativeProcessSample(
        int ProcessId,
        string Name,
        long CpuTime100Ns,
        long WorkingSetBytes);
}
