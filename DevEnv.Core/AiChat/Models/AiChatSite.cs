namespace DevEnv.Core.AiChat.Models;

/// <summary>AI 对话站点目录项。只描述站点与地址，不携带任何 WebView2 依赖。</summary>
public sealed class AiChatSite
{
    public required string Id { get; init; }
    public required string Name { get; init; }

    /// <summary>菜单分组：国内 / 国际。</summary>
    public required string Group { get; init; }

    public required Uri HomeUrl { get; init; }

    /// <summary>图标排里显示的短标识（1-4 个字符），如「豆」「DS」「GPT」。</summary>
    public string Badge { get; init; } = "";

    /// <summary>Badge 为空时的兜底：取站点名首字。</summary>
    public string DisplayBadge => string.IsNullOrWhiteSpace(Badge)
        ? (string.IsNullOrWhiteSpace(Name) ? "?" : Name[..1])
        : Badge;

    /// <summary>
    /// 属于该站点的 host 后缀（不含登录域名）。用于判断当前页是否仍在该站点，
    /// 以及是否允许把当前地址记为「上次访问」。
    /// </summary>
    public required IReadOnlyList<string> HostSuffixes { get; init; }

    public string Color { get; init; } = "#0EA5E9";

    public bool MatchesHost(Uri? uri) => MatchLength(uri) > 0;

    /// <summary>返回命中的最长后缀长度；0 表示不匹配。用于多站点域名重叠时选最具体的站点。</summary>
    public int MatchLength(Uri? uri)
    {
        if (uri is null || string.IsNullOrWhiteSpace(uri.Host))
            return 0;

        string host = uri.Host;
        int best = 0;
        foreach (string suffix in HostSuffixes)
        {
            if (string.IsNullOrWhiteSpace(suffix))
                continue;

            string normalized = suffix.Trim().TrimStart('.').ToLowerInvariant();
            if (normalized.Length == 0)
                continue;

            if (host.Equals(normalized, StringComparison.OrdinalIgnoreCase)
                || host.EndsWith("." + normalized, StringComparison.OrdinalIgnoreCase))
            {
                best = Math.Max(best, normalized.Length);
            }
        }

        return best;
    }
}
