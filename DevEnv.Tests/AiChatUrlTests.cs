using DevEnv.Core.AiChat.Services;

namespace DevEnv.Tests;

/// <summary>AI 站点地址持久化前的规范化。</summary>
public sealed class AiChatUrlTests
{
    [Fact]
    public void DropsQueryAndPlainFragment()
    {
        string? normalized = AiChatUrl.NormalizeForStorage(
            new Uri("https://chat.deepseek.com/a/chat/s/123?token=secret#frag"));

        Assert.Equal("https://chat.deepseek.com/a/chat/s/123", normalized);
    }

    [Fact]
    public void KeepsHashRoute()
    {
        string? normalized = AiChatUrl.NormalizeForStorage(
            new Uri("https://example.com/?utm=1#/chat/42"));

        Assert.Equal("https://example.com/#/chat/42", normalized);
    }

    [Fact]
    public void KeepsExplicitPortAndFillsEmptyPath()
    {
        Assert.Equal(
            "https://example.com:8443/path",
            AiChatUrl.NormalizeForStorage(new Uri("https://example.com:8443/path?x=1")));
        Assert.Equal(
            "https://example.com/",
            AiChatUrl.NormalizeForStorage(new Uri("https://example.com?x=1")));
    }

    [Fact]
    public void RejectsNonHttpSchemes()
    {
        Assert.Null(AiChatUrl.NormalizeForStorage(new Uri("file:///C:/Windows/win.ini")));
        Assert.Null(AiChatUrl.NormalizeForStorage(null));
    }
}
