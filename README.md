# Desktop+

A better desktop for Windows 11: a new taskbar, a dock, desktop widgets, live wallpaper and app rules. It ships with many looks (Black, Liquid Glass, MacDock and more), and you can add your own.

## Screenshots

A desktop with the widgets, a live wallpaper and the Windows Vista taskbar theme:

![Desktop+ desktop with widgets](docs/screenshots/Desktop.png)

The taskbar and a few Settings pages:

![The Desktop+ taskbar](docs/screenshots/bar-main.png)

| | |
|---|---|
| ![Taskbar+ layout](docs/screenshots/taskbar.png) | ![Theme and theme editor](docs/screenshots/taskbar-appearance.png) |
| ![The Dock](docs/screenshots/taskbar-dock.png) | ![Widgets](docs/screenshots/widgets.png) |
| ![Explorer+](docs/screenshots/explorer.png) | ![QoL Features](docs/screenshots/qol.png) |
| ![Performance](docs/screenshots/performance.png) | ![General](docs/screenshots/general.png) |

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
- Its own Start: pinned apps, every installed app, power options, and search as you type that also finds settings pages and system tools ("display settings", "bluetooth", "uninstall", "environment variables"). You can switch back to the Windows Start menu.
- A search bar: the Search button opens a floating search dock for apps, files (from the Windows Search index) and settings pages. Start with `=` to calculate (Enter copies the answer) or `/` to search the web. Arrows pick, Enter opens, Ctrl+Enter shows the file, Esc closes. The Win key opens it too (Settings can set the Win key to Desktop+ Start or Windows Start instead). Settings can switch the Search button back to Windows search.
- Pick the Start icon (Windows, Windows blue, moon, dots, orb) and the Search button (magnifier, sparkle, or a Windows 11-style search box).
- Task View, Widgets and Copilot buttons open the real Windows panels.
- When a game or video goes fullscreen, the bar gets out of the way. It draws nothing and its keyboard hook is removed, so it can't add input lag.

- Bar color: pick a swatch or type any hex color, with alpha to see through it.
- Move the app icons left or right with an offset, and have them slide (or bounce) to their new place when apps open or close.

- Media controls: what's playing (Spotify, browsers, most players) with play, pause and skip, in the bar and as a desktop widget.
- Scroll over the tray to change the volume, or over the clock to change screen brightness (laptop screens and DDC/CI monitors).
- App rules: hide the taskbar, or switch to another theme, while a chosen app is in front.
- Theme editor: change colors, corners, material and glass with a live preview, and save the result as your own theme.
- Back up and restore all settings, your own themes and custom icons in one file.
- Live wallpaper: a looping video behind your desktop icons. Each display can show the main video, its own video or none. It plays muted, decodes each file once even when several displays show it, and pauses while a window is maximized, while the PC is locked and in Extreme performance mode.
- Desktop widgets: a clock, a CPU and memory monitor, media, weather (Open-Meteo), a calendar, notes, network speed, battery and a focus timer. They sit on the desktop under your windows, stay through Win+D, can be dragged anywhere and resized, and can use any taskbar theme (glass included) or a widget-only look, any installed font and several shapes. Auto contrast switches their text to black or white when the wallpaper behind would make it hard to read.
- Accent color from your wallpaper (it follows wallpaper changes), from Windows, or from the theme.
- Performance mode, with separate choices plugged in, on battery and with energy saver: Minimal stops animations, Extreme also pauses glass and widget updates. Fullscreen games always get Extreme.
- Searchable settings.
- The Dock: a second bar on any edge that you fill yourself. Add Start, Search, Task View, your app icons, window tabs, media controls, tray icons, language, clock, show desktop, a CPU and memory readout, separators and spacers, in any order. Anything on the Dock leaves the taskbar. It can span the edge or shrink to fit its items and float, and it has its own theme, color, height, gap, corner roundness, background opacity and auto-hide. Turn off "Keep windows out of the Dock" to let windows go under it.
- Custom Start and Search icons: pick a picture in Settings > Appearance. A square PNG with a transparent background works best, 256 x 256 px (at least 64 x 64). ICO, JPG and BMP also work; SVG doesn't.
- Window tabs: one tab per window of the app you are using.
- Icons from Tabler Icons.

Every item above can be turned off in Settings. Right-click the bar and choose **Desktop+ settings**.

## Your Windows taskbar is safe

Desktop+ hides the Windows taskbar while it runs and puts it back when it exits. It also does this if it crashes or gets killed in Task Manager: a small watchdog copy of Desktop+ waits in the background to restore it. To quit, right-click the bar and choose **Exit Desktop+**.

"Start Desktop+ when I sign in" uses a Task Scheduler sign-in task, so Desktop+ starts right away instead of waiting behind the other startup apps. When you sign out with it on, the Windows taskbar is left auto-hidden so it doesn't show before Desktop+ at the next sign-in. If you delete Desktop+ without exiting it first, turn auto-hide off in Windows Settings → Personalization → Taskbar.

## Themes

Pick one under Settings → Appearance:

- **Black**: a plain black bar.
- **Liquid Glass**: Apple-style frosted glass ported from [Lenso UI](https://github.com/LioRael/lenso-ui): a floating capsule with a Snell's-law refracting bevel, a slight color split, Apple's dark material tone (bright backgrounds are toned down so white icons stay readable), soft shading and a lit rim.
- **Prism Glass**: a floating glass capsule where the refraction bends the screen behind it toward the center of the bar, with red bending most and blue least, so the rim fans out into a rainbow. The warp is ported from charles-liquid-glass (MIT). Widgets that use it keep the middle sharp and bend only the rim, so their text stays readable.
- **Clear**, **Blur** and **Acrylic**: the bar shows your wallpaper as is, blurred, or blurred with a dark tint. Windows doesn't paint the wallpaper under a bar that reserves screen space, so Desktop+ draws that strip of it itself. These look the same in screenshots and cost nothing while the bar is idle.
- **Bubbles**: every button sits in its own dark bubble over your wallpaper.
- **Floating**: a rounded bar inset from the screen edges, with wallpaper around it.
- **Windows XP**, **Windows Vista** and **Windows 7**: redrawn looks of the classic bars, with the green start button or the glass orb. No Microsoft artwork is included.
- **Comics**: yellow halftone bar with bold outlined buttons.
- **MacDock**: your apps float in a rounded glass pill with big icons and dots under running apps, and the tray and clock get a small pill of their own. Turn on "Magnify icons under the mouse" for the full effect.

The glass themes copy the screen behind the bar several times a second, which costs about 1% of one CPU core. They also hide the bar from screenshots and screen sharing (Discord, OBS), because otherwise the glass would refract itself. Black has neither cost.

To make your own theme, copy any file from `src/DesktopPlus/Themes/` into `%AppData%\DesktopPlus\Themes\`, rename it, and change colors, sizes, corner radii or the glass settings. Keys you delete fall back to Black.

## Build

You need the .NET 10 SDK.

```
dotnet build
dotnet test
dotnet publish src/DesktopPlus -c Release -o publish
```

Settings live in `%AppData%\DesktopPlus\settings.json`, and the log is `desktopplus.log` in the same folder. Set `DESKTOPPLUS_DEBUG=1` before launching to also get ManagedShell's own trace. With `DESKTOPPLUS_GLASS_DEBUG=1`, glass refracts the screen just past the bar instead of under it and stays visible in screenshots, which makes it possible to check the look.

## Not done yet

- Jump lists (recent files in an app's right-click menu)
- Media buttons inside window previews
- Dragging to reorder pinned apps

## Credits

Desktop+ is built on [ManagedShell](https://github.com/cairoshell/ManagedShell) and adapts parts of [RetroBar](https://github.com/dremin/RetroBar). Both are Apache-2.0. See [NOTICE](NOTICE). The bar styles, color, icon offset and slide animation follow the feature list of [BetterTaskBar](https://github.com/Duui3111/BetterTaskBar) (MIT). Media controls, widgets, the wallpaper accent, performance mode and the Bubbles and Floating themes follow features of [Seelen UI](https://github.com/eythaann/Seelen-UI). All of these are written fresh for Desktop+; no code is copied. Icons are from [Tabler Icons](https://github.com/tabler/tabler-icons) (MIT).
