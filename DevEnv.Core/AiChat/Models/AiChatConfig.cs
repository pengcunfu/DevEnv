namespace DevEnv.Core.AiChat.Models;

/// <summary>AI 助手配置（文档\FNSoftware\DevEnv\AiChat\config.json）。</summary>
public sealed class AiChatConfig
{
    public AiChatGeneralConfig General { get; set; } = new();
}

/// <summary>AI 助手常规状态：上次站点与各站点上次访问地址。</summary>
public sealed class AiChatGeneralConfig
{
    public string LastSiteId { get; set; } = "";
    public Dictionary<string, string> LastUrls { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
