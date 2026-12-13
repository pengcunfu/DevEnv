using System.Text.Encodings.Web;
using System.Text.Json;
using DevEnv.Core.SystemMonitor.Models;

namespace DevEnv.Core.SystemMonitor.Services;

/// <summary>把监控显示项写入 文档\FNSoftware\DevEnv\SystemMonitor\settings.json。</summary>
public sealed class SystemMonitorSettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly string _path;

    public SystemMonitorSettingsStore(string? path = null)
    {
        _path = path ?? Path.Combine(AppPaths.UserDataDirectory, "SystemMonitor", "settings.json");
    }

    public string FilePath => _path;

    public SystemMonitorSettings Load()
    {
        try
        {
            if (!File.Exists(_path))
                return new SystemMonitorSettings();

            SystemMonitorSettings? saved = JsonSerializer.Deserialize<SystemMonitorSettings>(
                File.ReadAllText(_path), JsonOptions);
            return SystemMonitorSettings.Normalize(saved);
        }
        catch
        {
            // 配置损坏时回到默认值，下一次保存会写入一份可读配置。
            return new SystemMonitorSettings();
        }
    }

    public void Save(SystemMonitorSettings settings)
    {
        SystemMonitorSettings normalized = SystemMonitorSettings.Normalize(settings);
        string? directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        string temporary = _path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(normalized, JsonOptions));
        File.Move(temporary, _path, overwrite: true);
    }
}
