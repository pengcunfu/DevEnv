namespace DevEnv.Core;

/// <summary>唤起 AI 助手窗口的请求。v1 只用 Visible；SiteId / Url 预留。</summary>
public sealed class AiChatRequest
{
    public bool Visible { get; init; } = true;
    public string? SiteId { get; init; }
    public string? Url { get; init; }
}
