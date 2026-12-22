using System.Windows.Threading;
using DevEnv.Host.SigXor.Services;
using Forms = System.Windows.Forms;

namespace DevEnv.Host.SigXor.Toolkit.Voice;

public sealed class VoiceOverlayManager : IDisposable
{
    private readonly WpfScreenService _screens;
    private readonly VoiceOverlayWindow _overlay;
    private readonly DispatcherTimer _followTimer;
    private bool _disposed;

    public VoiceOverlayManager(WpfScreenService screens)
    {
        _screens = screens;
        _overlay = new VoiceOverlayWindow(screens);
        _followTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _followTimer.Tick += (_, _) => SyncTargetScreen();
    }

    public void ShowRecording()
    {
        if (_disposed) return;
        SyncTargetScreen();
        _overlay.ShowRecording();
        _followTimer.Start();
    }

    public void ShowProcessing()
    {
        if (_disposed) return;
        SyncTargetScreen();
        _overlay.ShowProcessing();
        _followTimer.Start();
    }

    public void HideAll()
    {
        _followTimer.Stop();
        if (_disposed) return;
        _overlay.HideOverlay();
    }

    /// <summary>气泡只在鼠标所在的屏幕显示，鼠标换屏时跟随移动。</summary>
    private void SyncTargetScreen()
    {
        if (_disposed) return;
        Forms.Screen? screen = Forms.Screen.FromPoint(Forms.Cursor.Position);
        if (screen is not null)
            _overlay.SetTargetScreen(screen);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _followTimer.Stop();
        try { _overlay.Close(); } catch { }
    }
}
