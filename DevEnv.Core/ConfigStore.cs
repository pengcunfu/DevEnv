using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DevEnv.Core;

/// <summary>读写现有 data.json 中的 Config 段。</summary>
public sealed class ConfigStore
{
    private readonly object _gate = new();

    public JObject GetConfig()
    {
        lock (_gate)
        {
            var root = LoadRoot();
            return root["Config"] as JObject ?? CreateDefaultConfig();
        }
    }

    public JObject SaveConfig(JObject patch)
    {
        lock (_gate)
        {
            var root = LoadRoot();
            var config = root["Config"] as JObject ?? CreateDefaultConfig();
            foreach (var prop in patch.Properties())
                config[prop.Name] = prop.Value?.DeepClone();
            root["Config"] = config;
            SaveRoot(root);
            return config;
        }
    }

    private JObject LoadRoot()
    {
        if (!File.Exists(AppPaths.DataJsonPath))
        {
            var fresh = new JObject
            {
                ["Config"] = CreateDefaultConfig(),
                ["NativeAtomList"] = new JArray(),
                ["FolderAtomList"] = new JArray(),
                ["WebAtomList"] = new JArray(),
                ["WinToolAtomList"] = new JArray(),
                ["InsAtomList"] = new JArray(),
            };
            SaveRoot(fresh);
            return fresh;
        }

        var json = File.ReadAllText(AppPaths.DataJsonPath);
        var root = JObject.Parse(string.IsNullOrWhiteSpace(json) ? "{}" : json);
        MigrateIfNeeded(root);
        return root;
    }

    /// <summary>按配置版本做一次性迁移，迁移后写回，避免覆盖用户后续主动修改的快捷键。</summary>
    private static void MigrateIfNeeded(JObject root)
    {
        if (root["Config"] is not JObject config)
            return;

        int version = config.Value<int?>("ConfigVersion") ?? 1;
        if (version >= 3)
            return;

        // 版本 3：AI 助手默认快捷键由 Win+Space 改回 Ctrl+Alt+I
        // （Win+Space 与 Windows 键盘布局切换冲突，会被系统输入法截走）
        if (string.Equals(config.Value<string>("AiChatHotkey"), "Win+Space", StringComparison.OrdinalIgnoreCase))
            config["AiChatHotkey"] = "Ctrl+Alt+I";
        config["ConfigVersion"] = 3;
        root["Config"] = config;
        SaveRoot(root);
    }

    private static void SaveRoot(JObject root)
    {
        var dir = Path.GetDirectoryName(AppPaths.DataJsonPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(AppPaths.DataJsonPath, root.ToString(Formatting.Indented));
    }

    private static JObject CreateDefaultConfig() => new()
    {
        ["TrayIcon"] = true,
        ["SelfStarting"] = false,
        ["BaseEnvPath"] = @"D:\ProgramBox\env",
        ["Language"] = "zh-CN",
        ["DarkMode"] = false,
        ["ShowWindowHotkey"] = "Ctrl+Alt+D",
        ["ClipboardHotkey"] = "Ctrl+Space",
        ["TranslatorHotkey"] = "Alt+Space",
        ["AiChatHotkey"] = "Ctrl+Alt+I",
        ["ConfigVersion"] = 3,
    };
}
