using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace DevEnv.Host.Infrastructure;

/// <summary>
/// 自绘标题栏的交互：无边框框体接线、拖动 / 双击最大化、最小化与关闭按钮、
/// 最大化按钮图标切换。熔岩翻译与 AI 助手两个独立窗共用，主窗口的按钮在 Vue 里。
/// </summary>
internal static class WindowChromeController
{
    /// <summary>窗口构造时调用一次：接上无边框框体与最大化按钮状态同步。</summary>
    public static void Attach(Window window, Button maximizeButton)
    {
        window.SourceInitialized += (_, _) => FramelessWindowFrame.Apply(window);
        window.StateChanged += (_, _) => UpdateMaximizeButton(window, maximizeButton);
        window.Closed += (_, _) => FramelessWindowFrame.Release(window);
        UpdateMaximizeButton(window, maximizeButton);
    }

    /// <summary>
    /// 标题栏按下：双击切换最大化 / 还原；单击空白处交给系统移动循环，
    /// 贴边分屏与最大化还原跟手。
    /// </summary>
    public static void OnTitleBarMouseDown(Window window, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left)
            return;

        if (e.ClickCount == 2)
        {
            e.Handled = true;
            ToggleMaximize(window);
            return;
        }

        // 先进系统移动循环会阻塞消息处理，调度到输入优先级再进，避免点击被吞。
        window.Dispatcher.BeginInvoke(
            new Action(() => FramelessWindowFrame.BeginDrag(window)), DispatcherPriority.Input);
    }

    public static void Minimize(Window window) => window.WindowState = WindowState.Minimized;

    public static void ToggleMaximize(Window window) =>
        window.WindowState = window.WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;

    /// <summary>最大化时按钮换成「还原」图标（Segoe MDL2 的 E923）。</summary>
    private static void UpdateMaximizeButton(Window window, Button button)
    {
        bool maximized = window.WindowState == WindowState.Maximized;
        button.Content = maximized ? "\uE923" : "\uE922";
        button.ToolTip = maximized ? "还原" : "最大化";
        AutomationProperties.SetName(button, maximized ? "还原" : "最大化");
    }
}
