namespace DevEnv.Core;

/// <summary>用户数据路径：文档\FNSoftware\DevEnv（与熔岩模块共用根目录）。</summary>
public static class AppPaths
{
    public const string VendorName = "FNSoftware";
    public const string AppDirectoryName = "DevEnv";
    private const string LocalDataDirectoryName = "AppData";
    private const string LegacyAppDirectoryName = "DevBox";

    public static string UserDataDirectory { get; } = ResolveUserDataDirectory();

    /// <summary>程序运行数据（缓存、组件、日志、WebView2 配置），统一放在文档目录下。</summary>
    public static string LocalDataDirectory { get; } = ResolveLocalDataDirectory();

    public static string DataJsonPath => Path.Combine(UserDataDirectory, "data.json");
    /// <summary>开发环境服务等后台进程的输出日志目录。</summary>
    public static string LogsDirectory => Path.Combine(UserDataDirectory, "logs");

    private static string ResolveUserDataDirectory()
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        var directory = Path.Combine(documents, VendorName, AppDirectoryName);
        Directory.CreateDirectory(directory);
        MigrateLegacyDevBoxData(documents, directory);
        return directory;
    }

    private static string ResolveLocalDataDirectory()
    {
        var directory = Path.Combine(UserDataDirectory, LocalDataDirectoryName);
        MigrateLegacyLocalData(directory);
        Directory.CreateDirectory(directory);
        return directory;
    }

    /// <summary>
    /// 把旧版写在 %LOCALAPPDATA%\DevEnv 与 %LOCALAPPDATA%\SigXor 下的运行数据
    /// 迁入文档目录。文件被旧进程占用导致迁移失败时保留原位置，下次启动再试。
    /// </summary>
    private static void MigrateLegacyLocalData(string destination)
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(localAppData))
            return;

        MoveOrMerge(Path.Combine(localAppData, AppDirectoryName), destination);
        MoveOrMerge(Path.Combine(localAppData, "SigXor"), Path.Combine(destination, "SigXor"));
    }

    private static void MoveOrMerge(string source, string destination)
    {
        if (!Directory.Exists(source))
            return;

        try
        {
            if (!Directory.Exists(destination))
            {
                try
                {
                    // 同一卷时直接改名，最快；跨卷（文档目录在另一个盘）时回退到逐项迁移。
                    Directory.Move(source, destination);
                    return;
                }
                catch (IOException)
                {
                    // 跨卷或被占用：继续走合并
                }
            }

            MergeDirectory(source, destination);
        }
        catch
        {
            // 迁移失败不影响启动；残留数据下次启动再试
        }
    }

    private static void MergeDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);

        foreach (var file in Directory.EnumerateFiles(source))
        {
            var target = Path.Combine(destination, Path.GetFileName(file));
            if (File.Exists(target))
                continue;

            try
            {
                File.Move(file, target);
            }
            catch (IOException)
            {
                // 跨卷时 File.Move 会失败，改为复制后删除；被占用则保留原位置
                try
                {
                    File.Copy(file, target);
                    File.Delete(file);
                }
                catch
                {
                    // 文件被占用：保留原位置
                }
            }
        }

        foreach (var directory in Directory.EnumerateDirectories(source))
        {
            MergeDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
        }

        try
        {
            if (!Directory.EnumerateFileSystemEntries(source).Any())
                Directory.Delete(source);
        }
        catch
        {
            // 目录仍被占用时留给下次启动
        }
    }

    /// <summary>
    /// 从旧版「文档\FNSoftware\DevBox」迁入主程序文件；不覆盖已有项，也不动熔岩的 config.json。
    /// </summary>
    private static void MigrateLegacyDevBoxData(string documents, string dest)
    {
        var legacy = Path.Combine(documents, VendorName, LegacyAppDirectoryName);
        if (!Directory.Exists(legacy))
            return;

        TryMigrateFile(Path.Combine(legacy, "data.json"), Path.Combine(dest, "data.json"));

        var legacyIcons = Path.Combine(legacy, "icons");
        var destIcons = Path.Combine(dest, "icons");
        if (Directory.Exists(legacyIcons) && !Directory.Exists(destIcons))
        {
            try
            {
                Directory.Move(legacyIcons, destIcons);
            }
            catch
            {
                // ignore — 下次启动再试
            }
        }
    }

    private static void TryMigrateFile(string src, string dst)
    {
        if (!File.Exists(src) || File.Exists(dst))
            return;
        try
        {
            File.Move(src, dst);
        }
        catch
        {
            // ignore
        }
    }
}
