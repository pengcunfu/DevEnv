using System.Diagnostics;
using DevEnv.Core.SystemMonitor.Models;
using DevEnv.Core.SystemMonitor.Services;

namespace DevEnv.Host.WebShell;

/// <summary>
/// 首页系统监控的推送泵。界面只发一次「开始推送」，之后由宿主在后台按间隔采样，
/// 采完立即把快照作为 <c>monitor.snapshot</c> 事件推给 WebView，界面不再逐秒轮询 bridge。
/// 采样仍在后台线程执行，避免 PDH / nvidia-smi / 进程快照阻塞 WebMessage 线程。
/// </summary>
internal sealed class SystemMonitorStream : IDisposable
{
    /// <summary>推送事件名，与前端 EventMap 的 monitor.snapshot 对齐。</summary>
    public const string EventName = "monitor.snapshot";

    private const int MinIntervalMs = 500;
    private const int MaxIntervalMs = 10_000;
    private static readonly TimeSpan ErrorLogInterval = TimeSpan.FromSeconds(30);

    private readonly SystemMonitorService _service;
    private readonly Action<string, object> _post;
    private readonly object _gate = new();

    private CancellationTokenSource? _runCts;
    private int _intervalMs = 1000;
    private bool _running;
    private bool _disposed;

    public SystemMonitorStream(SystemMonitorService service, Action<string, object> post)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _post = post ?? throw new ArgumentNullException(nameof(post));
    }

    public bool IsRunning
    {
        get
        {
            lock (_gate)
                return _running;
        }
    }

    /// <summary>开始推送；重复调用只更新间隔，不会叠加采样循环。</summary>
    public void Start(int intervalMs)
    {
        int interval = Math.Clamp(intervalMs, MinIntervalMs, MaxIntervalMs);
        lock (_gate)
        {
            if (_disposed)
                return;

            _intervalMs = interval;
            if (_running)
                return;

            _running = true;
            var cts = new CancellationTokenSource();
            _runCts = cts;
            _ = Task.Run(() => PumpAsync(cts));
        }
    }

    public void Stop()
    {
        CancellationTokenSource? cts;
        lock (_gate)
        {
            if (!_running && _runCts is null)
                return;

            _running = false;
            cts = _runCts;
            _runCts = null;
        }

        try
        {
            cts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 循环已经自行结束并释放了令牌源
        }
    }

    private async Task PumpAsync(CancellationTokenSource cts)
    {
        CancellationToken token = cts.Token;
        DateTime lastErrorUtc = DateTime.MinValue;

        try
        {
            while (!token.IsCancellationRequested)
            {
                long startedAt = Stopwatch.GetTimestamp();
                try
                {
                    SystemMonitorSnapshot snapshot = await Task.Run(_service.Collect, token)
                        .ConfigureAwait(false);
                    if (!token.IsCancellationRequested)
                        _post(EventName, snapshot);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    // 单次采样失败不打断推送，日志按 30 秒节流。
                    if (DateTime.UtcNow - lastErrorUtc > ErrorLogInterval)
                    {
                        lastErrorUtc = DateTime.UtcNow;
                        WebShellBridge.LogError(
                            $"系统监控推送采样失败：{ex.Message}", "SystemMonitorStream");
                    }
                }

                int elapsedMs = (int)Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;
                int wait = Math.Max(100, Volatile.Read(ref _intervalMs) - elapsedMs);
                await Task.Delay(wait, token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // 停止推送的正常路径
        }
        finally
        {
            cts.Dispose();
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;
            _disposed = true;
        }

        Stop();
    }
}
