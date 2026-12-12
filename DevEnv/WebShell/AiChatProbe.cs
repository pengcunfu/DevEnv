using System.IO;
using System.Text.Json;
using DevEnv.Core.AiChat.Services;
using DevEnv.Host.Infrastructure;
using DevEnv.Host.Windows;

namespace DevEnv.Host.WebShell;

/// <summary>
/// AI 助手自检：--aichat-check [report]
/// 只验证窗口加载、站点目录、WebView2 初始化与 JS 往返；导航 about:blank，不访问外网。
/// 跑完由 App 退出进程，不创建托盘、不抢单实例。
/// </summary>
public static class AiChatProbe
{
    public const string Argument = "--aichat-check";

    public static async Task<int> RunAsync(string[] args)
    {
        string reportPath = args.FirstOrDefault() is { Length: > 0 } custom
            ? custom
            : Path.Combine(Path.GetTempPath(), "aichat-check.txt");

        var lines = new List<string>
        {
            $"DevEnv AI Chat check {DateTime.Now:yyyy-MM-dd HH:mm:ss}",
            $"report: {reportPath}",
            "",
        };
        int failures = 0;

        void Check(string name, bool ok, string detail = "")
        {
            lines.Add($"{(ok ? "PASS" : "FAIL")}  {name}" +
                (string.IsNullOrWhiteSpace(detail) ? "" : $"  ({detail})"));
            if (!ok)
                failures++;
        }

        AiChatWindow? window = null;
        try
        {
            window = new AiChatWindow();
            window.ShowAndActivate();
            Check("窗口 XAML 加载", window.SiteItemCount == AiChatCatalog.All.Count,
                $"{window.SiteItemCount}/{AiChatCatalog.All.Count}");

            Check("站点目录数量", AiChatCatalog.All.Count >= 15, AiChatCatalog.All.Count.ToString());
            Check("站点 id 唯一", AiChatCatalog.All
                .Select(site => site.Id)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count() == AiChatCatalog.All.Count);
            Check("站点地址均为 https", AiChatCatalog.All
                .All(site => site.HomeUrl.Scheme == Uri.UriSchemeHttps));
            Check("国内 / 国际分组", AiChatCatalog.All
                .Select(site => site.Group)
                .Distinct()
                .Count() == 2);
            Check("工具目录入口", ToolCatalog.UtilityDefinitions
                .Any(definition => definition.Key == "ai-chat"));

            await window.PrepareForProbeAsync();
            Check("WebView2 初始化", window.IsWebViewReady);

            window.NavigateForProbe("about:blank");
            string scriptResult = "";
            for (var attempt = 0; attempt < 20; attempt++)
            {
                await Task.Delay(200);
                scriptResult = Unwrap(await window.ExecuteScriptForProbeAsync("1+1"));
                if (scriptResult == "2")
                    break;
            }

            Check("JS 执行往返", scriptResult == "2", scriptResult);
            Check("当前页面为 about:blank",
                string.Equals(window.CurrentSourceForProbe, "about:blank", StringComparison.OrdinalIgnoreCase),
                window.CurrentSourceForProbe ?? "");
        }
        catch (Exception ex)
        {
            Check("探针异常", false, ex.GetType().Name + ": " + ex.Message);
            lines.Add(ex.ToString());
        }
        finally
        {
            if (window is not null)
            {
                try
                {
                    window.PrepareForExit();
                    window.Close();
                }
                catch
                {
                    // 已在退出路径
                }
            }
        }

        lines.Add("");
        lines.Add(failures == 0 ? "RESULT: PASS" : $"RESULT: FAIL ({failures})");

        try
        {
            File.WriteAllText(reportPath, string.Join(Environment.NewLine, lines));
        }
        catch
        {
            // 报告写不出去时仍以退出码表达结果
        }

        return failures == 0 ? 0 : 1;
    }

    private static string Unwrap(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return "";
        try
        {
            return JsonSerializer.Deserialize<string>(json) ?? json;
        }
        catch
        {
            return json;
        }
    }
}
