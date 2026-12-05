# One keyboard hook for Win and Win+number, removed during fullscreen

Opening DuskBar's Start with the Win key needs a low-level keyboard hook. Every keypress on the PC passes through it, games included. The same hook also handles Win+1…9. RetroBar takes those from Explorer instead by reading Explorer's hotkey table out of explorer.exe's binary, which breaks whenever Windows changes that file. The hook runs on its own thread, so a busy UI can never delay a keypress. It is removed completely, not just ignored, while any fullscreen app is open, so it can't add input lag to games. To stop Windows Start opening after a Win press DuskBar handles, the Win-up is held back and replayed after an unassigned key (0xE8).

## Consequences

- Win+number doesn't work in fullscreen apps. That's fine because the bar is hidden then anyway.
- DuskBar ignores injected keys (scripts, remote tools, its own SendInput), so automation can't trigger it.
