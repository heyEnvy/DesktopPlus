using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Media;
using DuskBar.Config;
using ManagedShell.WindowsTasks;
using static ManagedShell.Interop.NativeMethods;

namespace DuskBar.Tasks;

/// <summary>
/// One task button: a pinned and/or running app (combined), or one window (uncombined).
/// Exposes the derived state the button draws and the actions it performs.
/// </summary>
public sealed class TaskButtonModel : INotifyPropertyChanged
{
    private static readonly string[] DerivedProperties =
        [nameof(Icon), nameof(Title), nameof(IsRunning), nameof(IsActive), nameof(IsFlashing),
         nameof(ProgressState), nameof(ProgressValue), nameof(OverlayIcon)];

    public TaskButtonModel(string key, AppIdentity app, string? pinPath)
    {
        Key = key;
        App = app;
        SetPinPath(pinPath);
        Windows.CollectionChanged += (_, e) =>
        {
            foreach (ApplicationWindow w in e.OldItems ?? Array.Empty<ApplicationWindow>())
            {
                w.PropertyChanged -= Window_PropertyChanged;
            }

            foreach (ApplicationWindow w in e.NewItems ?? Array.Empty<ApplicationWindow>())
            {
                w.PropertyChanged += Window_PropertyChanged;
            }

            RaiseDerived();
        };
    }

    /// <summary>Stable id used to reuse this model across rebuilds (keeps animations and popups intact).</summary>
    public string Key { get; }

    public AppIdentity App { get; }

    public string? PinPath { get; private set; }

    public ObservableCollection<ApplicationWindow> Windows { get; } = new();

    public bool IsPinned => PinPath != null;

    public bool IsRunning => Windows.Count > 0;

    public ImageSource? Icon => Windows.FirstOrDefault(w => w.Icon != null)?.Icon ?? (PinPath != null ? Apps.IconOf(PinPath) : null);

    public string Title => Windows.Count == 1
        ? Windows[0].Title
        : PinPath != null ? Apps.DisplayNameOf(PinPath) : Windows.FirstOrDefault()?.WinFileDescription ?? "";

    public bool IsActive => Windows.Any(w => w.State == ApplicationWindow.WindowState.Active);

    public bool IsFlashing => Windows.Any(w => w.State == ApplicationWindow.WindowState.Flashing);

    public TBPFLAG ProgressState => ProgressWindow?.ProgressState ?? TBPFLAG.TBPF_NOPROGRESS;

    public int ProgressValue => ProgressWindow?.ProgressValue ?? 0;

    public ImageSource? OverlayIcon => Windows.Select(w => w.OverlayIcon).FirstOrDefault(i => i != null);

    private ApplicationWindow? ProgressWindow => Windows.FirstOrDefault(w => w.ProgressState != TBPFLAG.TBPF_NOPROGRESS);

    public string LaunchPath => PinPath ?? Apps.LaunchPathOf(Windows[0]);

    public event PropertyChangedEventHandler? PropertyChanged;

    public void SetPinPath(string? pinPath)
    {
        if (PinPath == pinPath)
        {
            return;
        }

        if (PinPath != null)
        {
            Apps.ItemOf(PinPath).PropertyChanged -= Window_PropertyChanged;
        }

        PinPath = pinPath;
        if (PinPath != null)
        {
            // The pinned shortcut's icon and name load in the background.
            Apps.ItemOf(PinPath).PropertyChanged += Window_PropertyChanged;
        }

        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsPinned)));
        RaiseDerived();
    }

    /// <summary>Left click: launch, focus, minimize, or (several windows) let the caller show a picker.</summary>
    /// <returns>True when the caller should show the window picker.</returns>
    public bool Activate()
    {
        switch (Windows.Count)
        {
            case 0:
                Apps.Launch(LaunchPath);
                return false;
            case 1:
                ToggleWindow(Windows[0]);
                return false;
            default:
                return true;
        }
    }

    public static void ToggleWindow(ApplicationWindow window)
    {
        if (window.State == ApplicationWindow.WindowState.Active && window.CanMinimize)
        {
            window.Minimize();
        }
        else
        {
            window.BringToFront();
        }
    }

    public void LaunchNew() => Apps.Launch(LaunchPath);

    public void Pin()
    {
        if (!IsPinned)
        {
            Settings.Instance.Pinned.Add(LaunchPath);
        }
    }

    public void Unpin()
    {
        if (PinPath != null)
        {
            Settings.Instance.Pinned.Remove(PinPath);
        }
    }

    public void CloseAll()
    {
        foreach (ApplicationWindow w in Windows.ToList())
        {
            w.Close();
        }
    }

    public void EndTask()
    {
        foreach (uint pid in Windows.Select(w => w.ProcId ?? 0).Where(p => p != 0).Distinct())
        {
            if (pid == Environment.ProcessId)
            {
                continue;
            }

            try
            {
                System.Diagnostics.Process.GetProcessById((int)pid).Kill();
            }
            catch (Exception ex)
            {
                Log.Error($"End task failed for pid {pid}", ex);
            }
        }
    }

    private void Window_PropertyChanged(object? sender, PropertyChangedEventArgs e) => RaiseDerived();

    // Icons load on background threads; the button only ever hears about changes on the UI thread.
    private void RaiseDerived()
    {
        var ui = System.Windows.Application.Current?.Dispatcher;
        if (ui != null && !ui.CheckAccess())
        {
            ui.BeginInvoke(RaiseDerived);
            return;
        }

        foreach (string name in DerivedProperties)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    /// <summary>Unhooks from windows when the button leaves the bar.</summary>
    public void Detach()
    {
        foreach (ApplicationWindow w in Windows)
        {
            w.PropertyChanged -= Window_PropertyChanged;
        }

        if (PinPath != null)
        {
            Apps.ItemOf(PinPath).PropertyChanged -= Window_PropertyChanged;
        }
    }
}
