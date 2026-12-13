using DevEnv.Core.SystemMonitor.Models;
using DevEnv.Core.SystemMonitor.Services;

namespace DevEnv.Tests;

public sealed class SystemMonitorSettingsTests
{
    [Fact]
    public void Normalize_ClampsRefreshIntervalAndKeepsDisplayFlags()
    {
        var settings = new SystemMonitorSettings
        {
            ShowCpu = false,
            RefreshIntervalMs = 10,
        };

        SystemMonitorSettings normalized = SystemMonitorSettings.Normalize(settings);
        Assert.Equal(500, normalized.RefreshIntervalMs);
        Assert.False(normalized.ShowCpu);
        Assert.True(normalized.ShowMemory);

        settings.RefreshIntervalMs = 60_000;
        Assert.Equal(10_000, SystemMonitorSettings.Normalize(settings).RefreshIntervalMs);
    }

    [Fact]
    public void Store_RoundTripsWithCamelCaseJson()
    {
        string directory = Path.Combine(
            Path.GetTempPath(), "devenv-monitor-settings-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(directory, "settings.json");
        try
        {
            var store = new SystemMonitorSettingsStore(path);
            store.Save(new SystemMonitorSettings
            {
                ShowGpu = false,
                ShowNetwork = false,
                RefreshIntervalMs = 3000,
            });

            string json = File.ReadAllText(path);
            Assert.Contains("\"refreshIntervalMs\": 3000", json);
            Assert.DoesNotContain("\"RefreshIntervalMs\"", json);

            SystemMonitorSettings loaded = store.Load();
            Assert.False(loaded.ShowGpu);
            Assert.False(loaded.ShowNetwork);
            Assert.True(loaded.ShowCpu);
            Assert.Equal(3000, loaded.RefreshIntervalMs);
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Store_UsesDefaultsWhenFileIsCorrupt()
    {
        string directory = Path.Combine(
            Path.GetTempPath(), "devenv-monitor-broken-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(directory, "settings.json");
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(path, "{ not json");
            SystemMonitorSettings loaded = new SystemMonitorSettingsStore(path).Load();
            Assert.True(loaded.ShowCpu);
            Assert.True(loaded.ShowMemory);
            Assert.Equal(1000, loaded.RefreshIntervalMs);
        }
        finally
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
    }
}
