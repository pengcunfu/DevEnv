namespace DevEnv.Host.Infrastructure;

/// <summary>
/// 开发模式：<c>make run</c> 启动的实例（Debug 构建，或显式设置 <c>DEVENV_DEV=1</c>）。
/// 开发模式不受单实例限制，可与已安装的正式版同时运行；
/// 热键只在有正式实例运行时让出（见 <see cref="ShouldRegisterHotkeys"/>），
/// 避免和正在运行的正式版抢互斥锁与快捷键，同时保证单独调试时语音键、
/// 截图键、空格预览等全局热键照常可用。
/// </summary>
internal static class DevMode
{
    public static bool IsEnabled { get; } =
#if DEBUG
        true;
#else
        string.Equals(Environment.GetEnvironmentVariable("DEVENV_DEV"), "1", StringComparison.Ordinal);
#endif

    /// <summary>
    /// 当前实例是否注册全局热键（RegisterHotKey 与 SigXor 低级键盘钩子）。
    /// 正式实例总是注册；开发模式在没有正式实例运行时也注册，只有检测到正式实例
    /// 已在运行时才跳过，避免两个实例同时响应同一个快捷键。
    /// </summary>
    public static bool ShouldRegisterHotkeys() =>
        !IsEnabled || !SingleInstance.IsPrimaryRunning();
}
