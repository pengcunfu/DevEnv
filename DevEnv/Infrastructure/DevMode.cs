namespace DevEnv.Host.Infrastructure;

/// <summary>
/// 开发模式：<c>make run</c> 启动的实例（Debug 构建，或显式设置 <c>DEVENV_DEV=1</c>）。
/// 开发模式不受单实例限制，可与已安装的正式版同时运行；
/// 也不注册全局热键（RegisterHotKey 与 SigXor 低级键盘钩子），
/// 避免和正在运行的正式版抢互斥锁与快捷键。
/// </summary>
internal static class DevMode
{
    public static bool IsEnabled { get; } =
#if DEBUG
        true;
#else
        string.Equals(Environment.GetEnvironmentVariable("DEVENV_DEV"), "1", StringComparison.Ordinal);
#endif
}
