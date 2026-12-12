<p align="center">
  <img src="docs/banner.png" alt="Desktop+: a better desktop for Windows 11" width="100%">
</p>

<p align="center">
  <a href="https://github.com/heyEnvy/DesktopPlus/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/heyEnvy/DesktopPlus/ci.yml?branch=master&label=build" alt="Build status"></a>
  <a href="https://github.com/heyEnvy/DesktopPlus/releases/latest"><img src="https://img.shields.io/github/v/release/heyEnvy/DesktopPlus?label=release" alt="Latest release"></a>
  <a href="https://github.com/heyEnvy/DesktopPlus/releases"><img src="https://img.shields.io/github/downloads/heyEnvy/DesktopPlus/total?label=downloads" alt="Downloads"></a>
  <a href="LICENSE"><img src="https://img.shields.io/github/license/heyEnvy/DesktopPlus" alt="License: GPL-3.0"></a>
  <a href="https://github.com/heyEnvy/DesktopPlus/commits/master"><img src="https://img.shields.io/github/last-commit/heyEnvy/DesktopPlus" alt="Last commit"></a>
  <img src="https://img.shields.io/badge/Windows-11-0078D4?logo=windows11&logoColor=white" alt="Windows 11">
  <img src="https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white" alt=".NET 10">
</p>

<p align="center">
  A new taskbar, a dock, desktop widgets, live wallpaper and app rules for Windows 11.<br>
  Many looks built in (Black, Liquid Glass, MacDock, Windows 7 and more), and you can make your own.
</p>

<p align="center">
  <a href="https://github.com/heyEnvy/DesktopPlus/releases/latest"><b>Download</b></a> ·
  <a href="#features">Features</a> ·
  <a href="#themes">Themes</a> ·
  <a href="#build-from-source">Build</a> ·
  <a href="CONTRIBUTING.md">Contribute</a>
</p>

![Desktop+ with glass widgets: calendar, media player with synced lyrics, system stats, volume mixer, clock, weather, to-do and notes](docs/screenshots/Desktop.png)

## Highlights

- **Taskbar+**: a bar on any screen edge with live previews, magnifying icons, its own Start and a search dock.
- **The Dock**: a second bar you fill yourself, floating or edge to edge.
- **Desktop widgets**: clock, weather, calendar with events and goals, media with lyrics, system stats, notes, to-do, gallery and more.
- **Live wallpaper**: a looping video behind your desktop icons, on every monitor.
- **Themes**: Liquid Glass, Prism Glass, Acrylic, Windows XP, Vista and 7, MacDock, and a theme editor.
- **Light**: about 110 MB of RAM in Task Manager with a live wallpaper running. It gets out of the way of fullscreen games.

## Install

1. Download `DesktopPlus-Setup.exe` from the [latest release](https://github.com/heyEnvy/DesktopPlus/releases/latest).
2. Run it. It installs for your user only, so it needs no admin rights, and nothing else needs installing.

Prefer no installer? Download `DesktopPlus-win-x64.zip` instead, unzip it into a folder you keep, and run `DesktopPlus.exe`.

The app isn't signed yet, so Windows SmartScreen may warn you the first time. Choose **More info** → **Run anyway**.

You need Windows 11, 64-bit.

## Getting started

- Right-click the bar and choose **Desktop+ settings** to change anything. Settings are searchable.
- On first run Desktop+ copies your Windows taskbar's settings. Settings has a button to copy them again.
- Turn on **Start Desktop+ when I sign in** to have it start with Windows.
- To quit, right-click the bar and choose **Exit Desktop+**.

## Features

Every item below can be turned off in Settings.

<details open>
<summary><b>Taskbar</b></summary>

- A bar on every monitor (or just the main one), on any screen edge, with auto-hide if you want it.
- Pinned and running apps on the same row. Buttons combine always, when the bar is full, or never, with optional labels.
- Optional Dock-style magnification: the icon under the mouse grows (30% by default) and its two neighbors a little (8%).
- Live window previews on hover. Progress bars, badges and flashing work the same as on the Windows taskbar.
- Right-click an app for a new window, pin or unpin, close, or End task.
- Win+1 to Win+9 open or switch to the apps on the bar. Shift starts a new window.
- The system tray with an overflow menu. Wi-Fi, volume and battery open Windows Quick Settings. Scroll on the volume icon to change the volume.
- Clock and date (seconds optional), the input language, and a Show desktop strip.
- Scroll over the tray to change the volume, or over the clock to change screen brightness (laptop screens and DDC/CI monitors).
- Media controls: what's playing (Spotify, browsers, most players) with play, pause and skip.
- Window tabs: one tab per window of the app you are using.
- Task View, Widgets and Copilot buttons open the real Windows panels.
- Bar color: pick a swatch or type any hex color, with alpha to see through it.
- Move the app icons left or right with an offset, and have them slide (or bounce) to their new place when apps open or close.
- When a game or video goes fullscreen, the bar gets out of the way. It draws nothing and its keyboard hook is removed, so it can't add input lag.

</details>

<details>
<summary><b>Start and search</b></summary>

- Its own Start: pinned apps, every installed app, power options, and search as you type that also finds settings pages and system tools ("display settings", "bluetooth", "uninstall", "environment variables"). You can switch back to the Windows Start menu.
- A floating search dock for apps, files (from the Windows Search index) and settings pages. Start with `=` to calculate (Enter copies the answer) or `/` to search the web. Arrows pick, Enter opens, Ctrl+Enter shows the file, Esc closes.
- Type `>` in search to get a list of commands, and keep typing to filter it. You can show or hide any widget, change the theme, play, pause or skip music, open Downloads or Documents, run a QoL tool, or lock or shut down the PC without touching the mouse. `>settings dock` opens Settings with "dock" already in its search box.
- If [Arke](https://github.com/Koimsurai/Arke) is installed, search adds a result that looks the name up in Arke, which keeps an index of every file name on your local drives. Folders that Desktop+ opens go to whichever file manager Windows is set to use, so they open in Arke if you made it your default.
- The Win key opens search too. Settings can set it to Desktop+ Start or Windows Start instead, and can switch the Search button back to Windows search.
- Pick the Start icon (Windows, Windows blue, moon, dots, orb) and the Search button (magnifier, sparkle, or a Windows 11-style search box), or use your own picture. A square PNG with a transparent background works best, 256 x 256 px (at least 64 x 64). ICO, JPG and BMP also work; SVG doesn't.

</details>

<details>
<summary><b>The Dock</b></summary>

- A second bar on any edge that you fill yourself: Start, Search, Task View, your app icons, window tabs, media controls, tray icons, language, clock, show desktop, a CPU and memory readout, separators and spacers, in any order.
- Anything on the Dock leaves the taskbar.
- It can span the edge or shrink to fit its items and float.
- It has its own theme, color, height, gap, corner roundness, background opacity and auto-hide.
- Turn off "Keep windows out of the Dock" to let windows go under it.

</details>

<details>
<summary><b>Desktop widgets</b></summary>

- Clock, system monitor (CPU, memory, GPU), media with lyrics and a visualizer, weather (Open-Meteo), calendar, notes, to-do, network speed, battery, storage (free space per drive), focus timer, quick launch, volume mixer and gallery.
- **Calendar**: click a day to add an event or a goal in a color you pick. Hover a marked day to see what's on it.
- **Gallery**: show a photo or a looping video, with your own size, corner radius and shadow.
- **Notes** start one line tall and grow as you write.
- They sit on the desktop under your windows, stay through Win+D, and can be dragged anywhere and resized.
- They can use any taskbar theme (glass included) or a widget-only look, any installed font and several shapes.
- Auto contrast switches their text between black and white so it stays readable over the wallpaper.

</details>

<details>
<summary><b>Live wallpaper</b></summary>

- A looping video behind your desktop icons. Each display can show the main video, its own video or none.
- It plays muted and decodes each file once, even when several displays show it.
- It pauses while a window is maximized, while the PC is locked and in Extreme performance mode.
- Color controls: saturation, vibrance and contrast.

</details>

<details>
<summary><b>Customizing and system</b></summary>

- Theme editor: change colors, corners, material and glass with a live preview, and save the result as your own theme.
- Accent color from your wallpaper (it follows wallpaper changes), from Windows, or from the theme.
- App rules: hide the taskbar, or switch to another theme, while a chosen app is in front.
- Performance mode, with separate choices plugged in, on battery and with energy saver: Minimal stops animations, Extreme also pauses glass and widget updates. Fullscreen games always get Extreme.
- Back up and restore all settings, your own themes and custom icons in one file.

</details>

## Screenshots

The taskbar and a few Settings pages:

![The Desktop+ taskbar](docs/screenshots/bar-main.png)

| | |
|---|---|
| ![Taskbar+ layout](docs/screenshots/taskbar.png) | ![Theme and theme editor](docs/screenshots/taskbar-appearance.png) |
| ![The Dock](docs/screenshots/taskbar-dock.png) | ![Widgets](docs/screenshots/widgets.png) |
| ![QoL Features](docs/screenshots/qol.png) | ![Performance](docs/screenshots/performance.png) |
| ![General](docs/screenshots/general.png) | |

## Your Windows taskbar is safe

Desktop+ hides the Windows taskbar while it runs and puts it back when it exits. It also does this if it crashes or gets killed in Task Manager: a small watchdog copy of Desktop+ waits in the background to restore it.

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

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```
dotnet build
dotnet test
dotnet publish src/DesktopPlus -c Release -o publish
```

Settings live in `%AppData%\DesktopPlus\settings.json`, and the log is `desktopplus.log` in the same folder. Set `DESKTOPPLUS_DEBUG=1` before launching to also get ManagedShell's own trace. With `DESKTOPPLUS_GLASS_DEBUG=1`, glass refracts the screen just past the bar instead of under it and stays visible in screenshots, which makes it possible to check the look.

## Contributing

Bug reports, ideas and pull requests are welcome. Read [CONTRIBUTING.md](CONTRIBUTING.md) first. Issues labelled [good first issue](https://github.com/heyEnvy/DesktopPlus/labels/good%20first%20issue) are a good place to start.

## License

Desktop+ is free software under the [GNU General Public License v3.0](LICENSE). You may use, change and share it; versions you share must stay open source under the same license.

It includes code adapted from Apache-2.0 projects and ships MIT and SIL OFL assets. See [NOTICE](NOTICE) and the [licenses](licenses) folder.

## Credits

Desktop+ is built on [ManagedShell](https://github.com/cairoshell/ManagedShell) and adapts parts of [RetroBar](https://github.com/dremin/RetroBar). Both are Apache-2.0. See [NOTICE](NOTICE). The bar styles, color, icon offset and slide animation follow the feature list of [BetterTaskBar](https://github.com/Duui3111/BetterTaskBar) (MIT). Media controls, widgets, the wallpaper accent, performance mode and the Bubbles and Floating themes follow features of [Seelen UI](https://github.com/eythaann/Seelen-UI). All of these are written fresh for Desktop+; no code is copied. Icons are from [Tabler Icons](https://github.com/tabler/tabler-icons) (MIT).
