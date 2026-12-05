# Glass reads the screen behind the bar and hides the bar from screen capture

Windows' own backdrops (Mica, Acrylic) can only blur what's behind a window. To bend it the way liquid glass does, DuskBar copies the screen behind the bar about 20 times a second (4 when nothing changes) and runs it through a pixel shader. If the bar were in that copy it would end up refracting itself, so glass themes mark the bar window "exclude from capture". As a result the bar doesn't appear in screenshots, Discord or OBS screen sharing, or recordings while a glass theme is on. Solid themes don't capture anything and stay visible as usual.

## Considered options

- **DWM backdrops (Acrylic, Mica)**: cheap and always visible in captures, but they only blur, which isn't what was asked for.
- **Windows.Graphics.Capture into a Direct3D surface**: GPU-side and cheaper per frame, but it needs a D3D interop layer under WPF for what is a 1920×100 strip.

## Consequences

- About 1–1.5% of one CPU core while a glass theme is on screen, against about 0.5% for Black. Capture stops completely while the bar is hidden for a fullscreen app.
- The shader is compiled when DuskBar starts, using Windows' own d3dcompiler_47.dll. On a GPU without pixel shader 3.0 (or over Remote Desktop) the glass falls back to a flat translucent fill.
