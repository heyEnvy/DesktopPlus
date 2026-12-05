# DuskBar

A replacement for the Windows 11 taskbar. It ships with three looks (Black, Liquid Glass and Dock), and you can add your own.

## What it does

- On first run it copies your Windows taskbar's settings: edge (top works too), alignment, combining, buttons and multi-monitor options. Settings has a button to copy them again.
- A bar on every monitor (or just the main one), on any screen edge, with auto-hide if you want it.
- Pinned and running apps on the same row. Buttons combine always, when the bar is full, or never, with optional labels.
- Optional Dock-style magnification: the icon under the mouse grows (30% by default) and its two neighbors a little (8%).
- Live window previews on hover. Progress bars, badges and flashing work the same as on the Windows taskbar.
- Right-click an app for a new window, pin or unpin, close, or End task.
- Win+1 to Win+9 open or switch to the apps on the bar. Shift starts a new window.
- The system tray with an overflow menu. Wi-Fi, volume and battery open Windows Quick Settings. Scroll on the volume icon to change the volume.
- Clock and date (seconds optional), the input language, and a Show desktop strip.
- Its own Start: pinned apps, every installed app, power options, and search as you type that also finds settings pages and system tools ("display settings", "bluetooth", "uninstall", "environment variables"). The Win key opens it. You can switch back to the Windows Start menu.
- A search bar: the Search button opens a floating search dock for apps, settings pages and tools. Arrows pick, Enter opens, Ctrl+Enter shows the file, Esc closes. Settings can switch it back to Windows search.
- Pick the Start icon (Windows, Windows blue, moon, dots, orb) and the Search button (magnifier, sparkle, or a Windows 11-style search box).
- Task View, Widgets and Copilot buttons open the real Windows panels.
- When a game or video goes fullscreen, the bar gets out of the way. It draws nothing and its keyboard hook is removed, so it can't add input lag.

Every item above can be turned off in Settings. Right-click the bar and choose **DuskBar settings**.

## Your Windows taskbar is safe

DuskBar hides the Windows taskbar while it runs and puts it back when it exits. It also does this if it crashes or gets killed in Task Manager: a small watchdog copy of DuskBar waits in the background to restore it. To quit, right-click the bar and choose **Exit DuskBar**.

"Start DuskBar when I sign in" uses a Task Scheduler sign-in task, so DuskBar starts right away instead of waiting behind the other startup apps. When you sign out with it on, the Windows taskbar is left auto-hidden so it doesn't show before DuskBar at the next sign-in. If you delete DuskBar without exiting it first, turn auto-hide off in Windows Settings → Personalization → Taskbar.

## Themes

Pick one under Settings → Appearance:

- **Black**: a plain black bar.
- **Liquid Glass**: the bar is a slab of glass with a rounded bevel, after [liquidglass](https://github.com/ybouane/liquidglass). It's clear and frosted in the middle; at the edge it bends the scene like a lens, with a light color split, a Fresnel sheen and a lit rim.
- **Dock**: your apps float in a rounded glass pill with big icons and dots under running apps, and the tray and clock get a small pill of their own. Turn on "Magnify icons under the mouse" for the full effect.

The glass themes copy the screen behind the bar several times a second, which costs about 1% of one CPU core. They also hide the bar from screenshots and screen sharing (Discord, OBS), because otherwise the glass would refract itself. Black has neither cost.

To make your own theme, copy any file from `src/DuskBar/Themes/` into `%AppData%\DuskBar\Themes\`, rename it, and change colors, sizes, corner radii or the glass settings. Keys you delete fall back to Black.

## Build

You need the .NET 10 SDK.

```
dotnet build
dotnet test
dotnet publish src/DuskBar -c Release -o publish
```

Settings live in `%AppData%\DuskBar\settings.json`, and the log is `duskbar.log` in the same folder. Set `DUSKBAR_DEBUG=1` before launching to also get ManagedShell's own trace. With `DUSKBAR_GLASS_DEBUG=1`, glass refracts the screen just past the bar instead of under it and stays visible in screenshots, which makes it possible to check the look.

## Not done yet

- Jump lists (recent files in an app's right-click menu)
- Media buttons inside window previews
- Dragging to reorder pinned apps

## Credits

DuskBar is built on [ManagedShell](https://github.com/cairoshell/ManagedShell) and adapts parts of [RetroBar](https://github.com/dremin/RetroBar). Both are Apache-2.0. See [NOTICE](NOTICE).
