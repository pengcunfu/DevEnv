using DevEnv.Core.AiChat.Services;

namespace DevEnv.Tests;

/// <summary>AI 助手内置站点目录与 host 匹配规则。</summary>
public sealed class AiChatCatalogTests
{
    [Fact]
    public void CatalogHasUniqueHttpsSitesInBothGroups()
    {
        Assert.Equal(18, AiChatCatalog.All.Count);
        Assert.Equal(
            AiChatCatalog.All.Count,
            AiChatCatalog.All.Select(site => site.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count());

        Assert.All(AiChatCatalog.All, site =>
        {
            Assert.Equal(Uri.UriSchemeHttps, site.HomeUrl.Scheme);
            Assert.False(string.IsNullOrWhiteSpace(site.Name));
            Assert.False(string.IsNullOrWhiteSpace(site.Group));
            Assert.NotEmpty(site.HostSuffixes);
            Assert.False(string.IsNullOrWhiteSpace(site.Badge));
            Assert.True(site.Badge.Length <= 4);
            Assert.False(string.IsNullOrWhiteSpace(site.Color));
        });

        Assert.Contains(AiChatCatalog.All, site => site.Group == AiChatCatalog.DomesticGroup);
        Assert.Contains(AiChatCatalog.All, site => site.Group == AiChatCatalog.InternationalGroup);
        Assert.Equal(
            [AiChatCatalog.DomesticGroup, AiChatCatalog.InternationalGroup],
            AiChatCatalog.Groups);
    }

    [Fact]
    public void MatchesHostUsesDnsSuffixBoundaries()
    {
        var doubao = AiChatCatalog.FindById("doubao")!;

        Assert.True(doubao.MatchesHost(new Uri("https://www.doubao.com/chat/")));
        Assert.True(doubao.MatchesHost(new Uri("https://doubao.com/")));
        Assert.False(doubao.MatchesHost(new Uri("https://evil.example/")));
        Assert.False(doubao.MatchesHost(new Uri("https://doubao.com.evil.example/")));
        Assert.False(doubao.MatchesHost(null));

        var kimi = AiChatCatalog.FindById("kimi")!;
        Assert.True(kimi.MatchesHost(new Uri("https://kimi.moonshot.cn/chat/1")));
        Assert.False(kimi.MatchesHost(new Uri("https://moonshot.cn/")));
    }

    [Fact]
    public void FindByHostPrefersMostSpecificSite()
    {
        Assert.Equal("qwen", AiChatCatalog.FindByHost(new Uri("https://chat.qwen.ai/"))?.Id);
        Assert.Equal("tongyi", AiChatCatalog.FindByHost(new Uri("https://tongyi.aliyun.com/qianwen/"))?.Id);
        Assert.Null(AiChatCatalog.FindByHost(new Uri("https://accounts.google.com/")));
    }

    [Fact]
    public void FindByIdIsCaseInsensitiveAndReturnsNullForUnknown()
    {
        Assert.Equal("deepseek", AiChatCatalog.FindById("DeepSeek")?.Id);
        Assert.Null(AiChatCatalog.FindById("unknown"));
        Assert.Null(AiChatCatalog.FindById(""));
        Assert.Null(AiChatCatalog.FindById(null));
    }
}
