using DevEnv.Core.SystemMonitor.Services;

namespace DevEnv.Tests;

public sealed class SystemMonitorServiceTests
{
    [Fact]
    public void Collect_ReturnsNativeSystemMetrics()
    {
        string directory = Path.Combine(
            Path.GetTempPath(), "devenv-monitor-service-" + Guid.NewGuid().ToString("N"));
        string settingsPath = Path.Combine(directory, "settings.json");
        var service = new SystemMonitorService(new SystemMonitorSettingsStore(settingsPath));
        try
        {
            var snapshot = service.Collect();

            Assert.NotEqual(default, snapshot.Timestamp);
            Assert.False(string.IsNullOrWhiteSpace(snapshot.Hostname));
            Assert.True(snapshot.Cpu.LogicalCores > 0);
            Assert.True(snapshot.Cpu.PhysicalCores > 0);
            Assert.InRange(snapshot.Cpu.UsagePercent, 0, 100);
            Assert.Equal(snapshot.Cpu.LogicalCores, snapshot.Cpu.PerCorePercent.Count);
            Assert.True(snapshot.Memory.TotalBytes > 0);
            Assert.InRange(snapshot.Memory.UsagePercent, 0, 100);
            Assert.True(snapshot.Disk.TotalBytes > 0);
            Assert.True(snapshot.Counters.ProcessCount > 0);
            Assert.True(snapshot.Counters.ThreadCount > 0);
            Assert.True(snapshot.Runtime.UptimeSeconds >= 0);
        }
        finally
        {
            service.Dispose();
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }
}
