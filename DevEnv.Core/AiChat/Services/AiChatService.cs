using DevEnv.Core.AiChat.Models;

namespace DevEnv.Core.AiChat.Services;

/// <summary>
/// AI 助手服务：站点目录 + 上次站点 / 各站点上次访问地址。
/// 界面只调用这里，不直接读写 JSON。
/// </summary>
public sealed class AiChatService
{
    private readonly AiChatConfigService _config = new();

    public IReadOnlyList<AiChatSite> GetSites() => AiChatCatalog.All;

    public string ConfigFilePath => _config.ConfigFilePath;

    public string GetLastSiteId()
    {
        AiChatSite? site = AiChatCatalog.FindById(_config.Current.General.LastSiteId);
        return (site ?? AiChatCatalog.All[0]).Id;
    }

    public void SetLastSiteId(string? id)
    {
        AiChatSite site = AiChatCatalog.FindById(id) ?? AiChatCatalog.All[0];
        AiChatGeneralConfig general = _config.Current.General;
        if (string.Equals(general.LastSiteId, site.Id, StringComparison.OrdinalIgnoreCase))
            return;

        general.LastSiteId = site.Id;
        _config.Save();
    }

    public string? GetLastUrl(string? siteId)
    {
        AiChatSite? site = AiChatCatalog.FindById(siteId);
        if (site is null)
            return null;
        if (!_config.Current.General.LastUrls.TryGetValue(site.Id, out string? url))
            return null;
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || !site.MatchesHost(uri))
            return null;

        return uri.ToString();
    }

    public void SetLastUrl(string? siteId, string? url)
    {
        AiChatSite? site = AiChatCatalog.FindById(siteId);
        if (site is null || string.IsNullOrWhiteSpace(url))
            return;
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) || !site.MatchesHost(uri))
            return;

        string? normalized = AiChatUrl.NormalizeForStorage(uri);
        if (string.IsNullOrEmpty(normalized))
            return;

        AiChatGeneralConfig general = _config.Current.General;
        if (general.LastUrls.TryGetValue(site.Id, out string? existing)
            && string.Equals(existing, normalized, StringComparison.Ordinal))
        {
            return;
        }

        general.LastUrls[site.Id] = normalized;
        _config.Save();
    }

    /// <summary>打开站点时的落点：上次访问地址（仍属于该站点）或首页。</summary>
    public Uri ResolveStartUrl(string? siteId)
    {
        AiChatSite site = AiChatCatalog.FindById(siteId) ?? AiChatCatalog.All[0];
        string? last = GetLastUrl(site.Id);
        return Uri.TryCreate(last, UriKind.Absolute, out Uri? uri) ? uri : site.HomeUrl;
    }
}
