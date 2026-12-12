using DevEnv.Core.AiChat.Services;

namespace DevEnv.Tests;

/// <summary>AI 助手配置读写：临时目录往返、损坏回退、大小写不敏感。</summary>
public sealed class AiChatConfigServiceTests
{
    private static string CreateTempDirectory() =>
        Path.Combine(Path.GetTempPath(), "devenv-aichat-tests", Guid.NewGuid().ToString("N"));

    [Fact]
    public void SavesAndReloadsGeneralState()
    {
        string directory = CreateTempDirectory();
        try
        {
            var service = new AiChatConfigService(directory);
            service.Current.General.LastSiteId = "deepseek";
            service.Current.General.LastUrls["deepseek"] = "https://chat.deepseek.com/a/chat/s/1";
            Assert.True(service.Save());

            var reloaded = new AiChatConfigService(directory);
            Assert.Equal("deepseek", reloaded.Current.General.LastSiteId);
            Assert.Equal(
                "https://chat.deepseek.com/a/chat/s/1",
                reloaded.Current.General.LastUrls["deepseek"]);
            Assert.Equal(
                Path.Combine(directory, "config.json"),
                reloaded.ConfigFilePath);
        }
        finally
        {
            TryDelete(directory);
        }
    }

    [Fact]
    public void CorruptJsonFallsBackToDefaults()
    {
        string directory = CreateTempDirectory();
        try
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, "config.json"), "{not valid json");

            var service = new AiChatConfigService(directory);

            Assert.Equal("", service.Current.General.LastSiteId);
            Assert.Empty(service.Current.General.LastUrls);
        }
        finally
        {
            TryDelete(directory);
        }
    }

    [Fact]
    public void LastUrlsDictionaryIsCaseInsensitive()
    {
        string directory = CreateTempDirectory();
        try
        {
            var service = new AiChatConfigService(directory);
            service.Current.General.LastUrls["DeepSeek"] = "https://chat.deepseek.com/";
            Assert.True(service.Current.General.LastUrls.ContainsKey("deepseek"));
        }
        finally
        {
            TryDelete(directory);
        }
    }

    private static void TryDelete(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
        catch
        {
            // 测试临时目录可能被文件系统延迟释放，忽略
        }
    }
}
