namespace DevEnv.Core.Translator.Models;

public sealed class WebTranslateSite
{
    public required string Id { get; init; }
    public required string Name { get; init; }

    /// <summary>图标排分组：国内 / 国际。</summary>
    public required string Group { get; init; }

    public required Uri HomeUrl { get; init; }

    /// <summary>图标排里显示的短标识（1-4 个字符），如「道」「DL」。</summary>
    public string Badge { get; init; } = "";

    /// <summary>Badge 为空时的兜底：取站点名首字。</summary>
    public string DisplayBadge => string.IsNullOrWhiteSpace(Badge)
        ? (string.IsNullOrWhiteSpace(Name) ? "?" : Name[..1])
        : Badge;

    public string Color { get; init; } = "#0EA5E9";

    /// <summary>若支持，用原文构造带查询参数的地址；否则返回首页。</summary>
    public Func<string, Uri>? BuildUrlWithText { get; init; }

    public Uri ResolveUrl(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || BuildUrlWithText is null)
            return HomeUrl;
        return BuildUrlWithText(text.Trim());
    }
}

public static class WebTranslateCatalog
{
    public const string DomesticGroup = "国内";
    public const string InternationalGroup = "国际";

    public static IReadOnlyList<string> Groups { get; } = [DomesticGroup, InternationalGroup];

    public static IReadOnlyList<WebTranslateSite> All { get; } =
    [
        new()
        {
            Id = "youdao",
            Name = "有道翻译",
            Badge = "道",
            Group = DomesticGroup,
            HomeUrl = new Uri("https://fanyi.youdao.com/index.html#/"),
            Color = "#E02020"
        },
        new()
        {
            Id = "sogou",
            Name = "搜狗翻译",
            Badge = "搜",
            Group = DomesticGroup,
            HomeUrl = new Uri("https://fanyi.sogou.com/text"),
            Color = "#FF6A00"
        },
        new()
        {
            Id = "baidu",
            Name = "百度翻译",
            Badge = "百",
            Group = DomesticGroup,
            HomeUrl = new Uri("https://fanyi.baidu.com/"),
            Color = "#2932E1"
        },
        new()
        {
            Id = "tencent",
            Name = "腾讯翻译",
            Badge = "腾",
            Group = DomesticGroup,
            HomeUrl = new Uri("https://fanyi.qq.com/"),
            Color = "#0052D9"
        },
        new()
        {
            Id = "bing",
            Name = "必应翻译",
            Badge = "必",
            Group = InternationalGroup,
            HomeUrl = new Uri("https://www.bing.com/translator"),
            Color = "#008373",
            BuildUrlWithText = text => new Uri(
                "https://www.bing.com/translator?text=" + Uri.EscapeDataString(text))
        },
        new()
        {
            Id = "google",
            Name = "谷歌翻译",
            Badge = "谷",
            Group = InternationalGroup,
            HomeUrl = new Uri("https://translate.google.com/"),
            Color = "#4285F4",
            BuildUrlWithText = text => new Uri(
                "https://translate.google.com/?sl=auto&tl=zh-CN&text="
                + Uri.EscapeDataString(text)
                + "&op=translate")
        },
        new()
        {
            Id = "deepl",
            Name = "DeepL",
            Badge = "DL",
            Group = InternationalGroup,
            HomeUrl = new Uri("https://www.deepl.com/translator"),
            Color = "#0F2B46"
        },
    ];

    public static WebTranslateSite? FindById(string? id) =>
        All.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
}
