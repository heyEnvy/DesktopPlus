# C# and WPF on ManagedShell, not Rust

The user's other tray tools are small Rust exes, so Rust was the obvious pick. We chose C# and WPF on ManagedShell instead. A taskbar replacement's hard bugs live in shell plumbing: catching tray icons from other apps, AppBar space, window tracking, fullscreen detection and Explorer restarts. ManagedShell (Apache-2.0, from the Cairo Desktop and RetroBar authors) already solves those. WPF also makes themes cheap. The cost is about 60–120 MB of RAM instead of about 10 MB. On a 16 GB gaming PC that doesn't matter.

## Considered Options

- **Rust and Win32/Direct2D**: lightest, but every piece of shell plumbing would be ours to rewrite and debug.
- **Fork RetroBar**: it already works, but it copies the classic Windows look, so most of its UI would have gone.
- **Tauri/Electron**: too heavy for something that runs all the time.
