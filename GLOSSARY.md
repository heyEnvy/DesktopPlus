# DuskBar

DuskBar replaces the Windows 11 taskbar. It draws its own bars and keeps Explorer running underneath for the Windows parts it doesn't replace.

## Language

### The bar

**Bar**:
One DuskBar window docked to one edge of one monitor. Every monitor can have its own **Bar**.
_Avoid_: Taskbar (that means the Windows one), panel, dock

**Windows taskbar**:
Explorer's own taskbar. DuskBar hides it while running and always gives it back.
_Avoid_: Native bar, old taskbar

**Restore guard**:
The promise that the **Windows taskbar** comes back however DuskBar ends: a clean exit, a crash or a kill.
_Avoid_: Failsafe, recovery

**Theme**:
A named set of colors, sizes and templates that decides how every **Bar**, popup and the **Launcher** look. "Black" is built in. Other themes change only what they need.
_Avoid_: Skin, style (a WPF style is one part of a theme)

**Layout**:
How a **Theme** places the bar's contents. Full fills the bar edge to edge; Dock floats them in **Pills** with the screen visible around them.

**Pill**:
A rounded, floating group of bar contents in the Dock layout: one for Start and the apps, one for the tray and clock.

**Glass**:
A **Theme** material that bends and tints the live screen behind the bar like a slab of curved glass, clear in the middle and strongly bent at the rim.
_Avoid_: Blur, acrylic, transparency (those only soften or show through; glass refracts)

### Apps and buttons

**App**:
Something you can launch, named by its **Launch path**. An app can be pinned, running, or both.
_Avoid_: Program, application, process

**Launch path**:
The one string that names an **App**: a shortcut, an exe, or a Start menu id (`shell:AppsFolder\…`).
_Avoid_: Target, command

**Pin**:
An **App** the user keeps on the **Bar** (or in the **Launcher**) whether or not it is running.
_Avoid_: Favorite, shortcut

**Task button**:
One button on the **Bar**. It stands for a pinned or running **App** (combined), or for one window (uncombined).
_Avoid_: Icon, tab, item

**Combine mode**:
Whether an **App**'s windows share one **Task button** (Always), split until the bar is full (When full), or never share (Never).
_Avoid_: Grouping

**Overflow**:
The **Task buttons** that don't fit on the **Bar**, reached from its "⋯" button.

**Preview**:
The popup above a **Task button** showing its windows as live thumbnails or as a list.
_Avoid_: Thumbnail popup, peek (peek means seeing the desktop)

### The corner

**Tray**:
The notification icons apps put on the taskbar. **Pinned tray icons** sit on the **Bar**. The rest wait behind a chevron.
_Avoid_: Notification area, systray

**System icons**:
The Wi-Fi, volume and battery **Tray** icons that belong to Windows itself.

**Shell button**:
A **Bar** button that opens a Windows panel DuskBar doesn't rebuild: Search, Task View, Widgets, Copilot.

### Start

**Magnify**:
The option that grows **Task button** icons near the mouse, falling off over the neighbors.

**Launcher**:
DuskBar's Start: pinned apps, every installed **App**, search and power options.
_Avoid_: Start menu (that's the Windows one), app drawer

**Settings page**:
A Windows settings page or system tool the **Launcher** finds by name or by what it controls ("wallpaper" finds Background).
