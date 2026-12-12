using System.Text.Json;
using System.Text.Json.Serialization;
using DevEnv.Core.AiChat.Models;

namespace DevEnv.Core.AiChat.Services;

/// <summary>
/// AI 助手配置读写：文档\FNSoftware\DevEnv\AiChat\config.json。
/// 与熔岩翻译的 ConfigService 同构，但独立目录、独立模型；
/// 构造函数可注入目录，测试不会碰真实用户目录。
/// </summary>
public sealed class AiChatConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly string _configPath;
    private AiChatConfig _config;

    public AiChatConfigService()
        : this(Path.Combine(AppPaths.UserDataDirectory, "AiChat"))
    {
    }

    /// <summary>指定配置目录（测试用）。</summary>
    public AiChatConfigService(string configDirectory)
    {
        Directory.CreateDirectory(configDirectory);
        _configPath = Path.Combine(configDirectory, "config.json");
        _config = Load();
    }

    public AiChatConfig Current => _config;

    public string ConfigFilePath => _configPath;

    public AiChatConfig Load()
    {
        if (!File.Exists(_configPath))
        {
            _config = CreateDefault();
            Save();
            return _config;
        }

        try
        {
            string json = File.ReadAllText(_configPath);
            AiChatConfig? loaded = JsonSerializer.Deserialize<AiChatConfig>(json, JsonOptions);
            _config = MergeWithDefaults(loaded);
            return _config;
        }
        catch
        {
            // 配置损坏时回退默认并重写，避免每次启动都解析失败。
            _config = CreateDefault();
            Save();
            return _config;
        }
    }

    public bool Save(AiChatConfig? config = null)
    {
        try
        {
            _config = config ?? _config;
            string json = JsonSerializer.Serialize(_config, JsonOptions);
            string tempPath = _configPath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _configPath, overwrite: true);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void UpdateGeneral(AiChatGeneralConfig general)
    {
        _config.General = general;
        Save();
    }

    private static AiChatConfig CreateDefault() => new();

    private static AiChatConfig MergeWithDefaults(AiChatConfig? loaded)
    {
        if (loaded is null)
            return CreateDefault();

        loaded.General ??= new AiChatGeneralConfig();
        loaded.General.LastSiteId ??= "";
        loaded.General.LastUrls = loaded.General.LastUrls is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(
                loaded.General.LastUrls, StringComparer.OrdinalIgnoreCase);
        return loaded;
    }
}
