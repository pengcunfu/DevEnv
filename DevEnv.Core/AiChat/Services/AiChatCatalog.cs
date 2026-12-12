using DevEnv.Core.AiChat.Models;

namespace DevEnv.Core.AiChat.Services;

/// <summary>
/// 内置 AI 对话站点目录。站点改版或换域名时只改这里；
/// 登录域名（Google / 微软 / 讯飞通行证等）不要放进 HostSuffixes，
/// 否则会把 OAuth 中间页记成「上次访问地址」。
/// </summary>
public static class AiChatCatalog
{
    public const string DomesticGroup = "国内";
    public const string InternationalGroup = "国际";

    public static IReadOnlyList<string> Groups { get; } = [DomesticGroup, InternationalGroup];

    public static IReadOnlyList<AiChatSite> All { get; } =
    [
        new()
        {
            Id = "doubao",
            Name = "豆包",
            Badge = "豆",
            Group = DomesticGroup,
            HomeUrl = new Uri("https://www.doubao.com/chat/"),
            HostSuffixes = ["doubao.com"],
            Color = "#3370FF",
        },
        new()
        {
            Id = "tongyi",
            Name = "通义千问",
            Badge = "千",
            Group = DomesticGroup,
            HomeUrl = new Uri("https://tongyi.aliyun.com/qianwen/"),
            HostSuffixes = ["tongyi.aliyun.com"],
            Color = "#615CED",
        },
        new()
        {
            Id = "deepseek",
            Name = "DeepSeek",
            Badge = "DS",
            Group = DomesticGroup,
            HomeUrl = new Uri("https://chat.deepseek.com/"),
            HostSuffixes = ["deepseek.com"],
            Color = "#4D6BFE",
        },
        new()
        {
            Id = "chatglm",
            Name = "智谱清言",
            Badge = "GLM",
            Group = DomesticGroup,
            HomeUrl = new Uri("https://chatglm.cn/"),
            HostSuffixes = ["chatglm.cn"],
            Color = "#3859FF",
        },
        new()
        {
            Id = "kimi",
            Name = "Kimi",
            Badge = "K",
            Group = DomesticGroup,
            HomeUrl = new Uri("https://www.kimi.com/"),
            HostSuffixes = ["kimi.com", "kimi.moonshot.cn"],
            Color = "#16A34A",
        },
        new()
        {
            Id = "yiyan",
            Name = "文心一言",
            Badge = "文",
            Group = DomesticGroup,
            HomeUrl = new Uri("https://yiyan.baidu.com/"),
            HostSuffixes = ["yiyan.baidu.com"],
            Color = "#2932E1",
        },
        new()
        {
            Id = "yuanbao",
            Name = "腾讯元宝",
            Badge = "元",
            Group = DomesticGroup,
            HomeUrl = new Uri("https://yuanbao.tencent.com/"),
            HostSuffixes = ["yuanbao.tencent.com"],
            Color = "#0052D9",
        },
        new()
        {
            Id = "xinghuo",
            Name = "讯飞星火",
            Badge = "星",
            Group = DomesticGroup,
            HomeUrl = new Uri("https://xinghuo.xfyun.cn/"),
            HostSuffixes = ["xinghuo.xfyun.cn"],
            Color = "#1E88E5",
        },
        new()
        {
            Id = "metaso",
            Name = "秘塔 AI 搜索",
            Badge = "秘",
            Group = DomesticGroup,
            HomeUrl = new Uri("https://metaso.cn/"),
            HostSuffixes = ["metaso.cn"],
            Color = "#0EA5E9",
        },
        new()
        {
            Id = "chatgpt",
            Name = "ChatGPT",
            Badge = "GPT",
            Group = InternationalGroup,
            HomeUrl = new Uri("https://chatgpt.com/"),
            HostSuffixes = ["chatgpt.com"],
            Color = "#10A37F",
        },
        new()
        {
            Id = "claude",
            Name = "Claude",
            Badge = "Cl",
            Group = InternationalGroup,
            HomeUrl = new Uri("https://claude.ai/"),
            HostSuffixes = ["claude.ai"],
            Color = "#D97757",
        },
        new()
        {
            Id = "gemini",
            Name = "Gemini",
            Badge = "Gem",
            Group = InternationalGroup,
            HomeUrl = new Uri("https://gemini.google.com/app"),
            HostSuffixes = ["gemini.google.com"],
            Color = "#4285F4",
        },
        new()
        {
            Id = "grok",
            Name = "Grok",
            Badge = "Grok",
            Group = InternationalGroup,
            HomeUrl = new Uri("https://grok.com/"),
            HostSuffixes = ["grok.com"],
            Color = "#475569",
        },
        new()
        {
            Id = "copilot",
            Name = "Microsoft Copilot",
            Badge = "Co",
            Group = InternationalGroup,
            HomeUrl = new Uri("https://copilot.microsoft.com/"),
            HostSuffixes = ["copilot.microsoft.com"],
            Color = "#2563EB",
        },
        new()
        {
            Id = "perplexity",
            Name = "Perplexity",
            Badge = "Ppl",
            Group = InternationalGroup,
            HomeUrl = new Uri("https://www.perplexity.ai/"),
            HostSuffixes = ["perplexity.ai"],
            Color = "#20808D",
        },
        new()
        {
            Id = "mistral",
            Name = "Mistral Le Chat",
            Badge = "M",
            Group = InternationalGroup,
            HomeUrl = new Uri("https://chat.mistral.ai/"),
            HostSuffixes = ["chat.mistral.ai"],
            Color = "#FF7000",
        },
        new()
        {
            Id = "poe",
            Name = "Poe",
            Badge = "Poe",
            Group = InternationalGroup,
            HomeUrl = new Uri("https://poe.com/"),
            HostSuffixes = ["poe.com"],
            Color = "#5D3FD3",
        },
        new()
        {
            Id = "qwen",
            Name = "Qwen Chat",
            Badge = "Q",
            Group = InternationalGroup,
            HomeUrl = new Uri("https://chat.qwen.ai/"),
            HostSuffixes = ["chat.qwen.ai", "qwen.ai"],
            Color = "#6E56CF",
        },
    ];

    public static AiChatSite? FindById(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return null;
        return All.FirstOrDefault(site =>
            site.Id.Equals(id.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>按当前地址反查站点；多个站点域名重叠时取后缀最长的那个。</summary>
    public static AiChatSite? FindByHost(Uri? uri)
    {
        if (uri is null)
            return null;
        return All
            .Select(site => (Site: site, Length: site.MatchLength(uri)))
            .Where(pair => pair.Length > 0)
            .OrderByDescending(pair => pair.Length)
            .Select(pair => pair.Site)
            .FirstOrDefault();
    }
}
