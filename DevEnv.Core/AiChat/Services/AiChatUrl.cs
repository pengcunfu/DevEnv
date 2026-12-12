namespace DevEnv.Core.AiChat.Services;

/// <summary>AI 站点地址的规范化（纯逻辑，便于测试）。</summary>
public static class AiChatUrl
{
    /// <summary>
    /// 生成可落盘的「上次访问地址」：只保留 scheme + host + path，
    /// 丢弃 query（可能含 code / token 等敏感参数）与普通 fragment；
    /// 以 <c>#/</c> 开头的哈希路由保留，很多对话站的会话 id 在哈希里。
    /// </summary>
    public static string? NormalizeForStorage(Uri? uri)
    {
        if (uri is null)
            return null;
        if (!uri.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && !uri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string path = string.IsNullOrEmpty(uri.AbsolutePath) ? "/" : uri.AbsolutePath;
        string hash = uri.Fragment;
        if (string.IsNullOrEmpty(hash) || !hash.StartsWith("#/", StringComparison.Ordinal))
            hash = "";

        return uri.GetLeftPart(UriPartial.Authority) + path + hash;
    }
}
