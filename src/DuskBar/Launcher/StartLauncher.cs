using DuskBar.Bar;

namespace DuskBar.Launcher;

/// <summary>Opens and closes the single launcher window.</summary>
internal sealed class StartLauncher
{
    private LauncherWindow? _window;
    private DateTime _hiddenAt;

    public void Toggle(Taskbar from)
    {
        _window ??= CreateWindow();

        // Clicking Start while open first deactivates (hides) the window; don't reopen it on the same click.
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
