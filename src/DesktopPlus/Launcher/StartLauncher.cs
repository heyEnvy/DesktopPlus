using DesktopPlus.Bar;

namespace DesktopPlus.Launcher;

internal sealed class StartLauncher
{
    private LauncherWindow? _window;
    private DateTime _hiddenAt;

    public void Toggle(Taskbar from)
    {
        _window ??= CreateWindow();

        if (_window.IsVisible || DateTime.Now - _hiddenAt < TimeSpan.FromMilliseconds(250))
        {
            _window.Hide();
            return;
        }

        _window.ShowFor(from);
    }

    private LauncherWindow CreateWindow()
    {
        var window = new LauncherWindow();
        window.IsVisibleChanged += (_, _) =>
        {
            if (!window.IsVisible)
            {
                _hiddenAt = DateTime.Now;
            }
        };
        return window;
    }
}
