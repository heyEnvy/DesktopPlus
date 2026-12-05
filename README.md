# DuskBar

A replacement for the Windows 11 taskbar. It's a plain black bar for now, built so styles can be swapped in later.

## What it does

- A bar on every monitor (or just the main one), on any screen edge, with auto-hide if you want it.
- Pinned and running apps on the same row. Buttons combine always, when the bar is full, or never, with optional labels.
- Live window previews on hover. Progress bars, badges and flashing work the same as on the Windows taskbar.
- Right-click an app for a new window, pin or unpin, close, or End task.
- Win+1 to Win+9 open or switch to the apps on the bar. Shift starts a new window.
- The system tray with an overflow menu. Wi-Fi, volume and battery open Windows Quick Settings. Scroll on the volume icon to change the volume.
- Clock and date (seconds optional), the input language, and a Show desktop strip.
- Its own Start: pinned apps, every installed app, search as you type, power options. The Win key opens it. You can switch back to the Windows Start menu.
- Search, Task View, Widgets and Copilot buttons open the real Windows panels.
- When a game or video goes fullscreen, the bar gets out of the way. It draws nothing and its keyboard hook is removed, so it can't add input lag.

Every item above can be turned off in Settings. Right-click the bar and choose **DuskBar settings**.

## Your Windows taskbar is safe

DuskBar hides the Windows taskbar while it runs and puts it back when it exits. It also does this if it crashes or gets killed in Task Manager: a small watchdog copy of DuskBar waits in the background to restore it. To quit, right-click the bar and choose **Exit DuskBar**.

## Themes

The built-in theme is **Black**. To make your own, copy `src/DuskBar/Themes/Black.xaml` into `%AppData%\DuskBar\Themes\`, rename it, and change any colors, sizes or corner radii. Keys you delete fall back to Black. Pick it under Settings → Theme.

## Build

You need the .NET 10 SDK.

```
dotnet build
dotnet test
dotnet publish src/DuskBar -c Release -o publish
```

Settings live in `%AppData%\DuskBar\settings.json`, and the log is `duskbar.log` in the same folder. Set `DUSKBAR_DEBUG=1` before launching to also get ManagedShell's own trace.

## Not done yet

- Jump lists (recent files in an app's right-click menu)
- Media buttons inside window previews
- Dragging to reorder pinned apps

## Credits

DuskBar is built on [ManagedShell](https://github.com/cairoshell/ManagedShell) and adapts parts of [RetroBar](https://github.com/dremin/RetroBar). Both are Apache-2.0. See [NOTICE](NOTICE).
