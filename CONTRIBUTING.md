# Contributing to Desktop+

Thanks for helping. Bug reports, ideas, themes and pull requests are all welcome.

## Code of conduct

Be kind and assume good intent. Criticize code, not people. Harassment, insults and personal attacks aren't tolerated in issues, pull requests or anywhere else in this project; such comments are removed and repeat offenders are blocked.

## Reporting a bug

Open an [issue](https://github.com/heyEnvy/DesktopPlus/issues) and include:

- What you did, what you expected, and what happened instead.
- Your Windows version, and how many monitors you have and their scaling.
- The theme you use and whether live wallpaper or widgets are on.
- The end of the log, `%AppData%\DesktopPlus\desktopplus.log`, if anything in it looks related.

A screenshot or short video helps a lot with anything visual.

## Suggesting a feature

Open an issue that describes the problem the feature solves, not only the feature. If another app does it well, say which one.

## Pull requests

1. Fork the repo and create a branch from `master`.
2. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).
3. Make your change. Keep each pull request to one fix or feature.
4. Run `dotnet build` and `dotnet test`. Both must pass; the CI runs them on every pull request.
5. Try the change in the app on a real desktop, and add a screenshot to the pull request if it changes how something looks.
6. Open the pull request and describe what changed and why.

New logic (a parser, a calculation, a branch that can go wrong) should come with a small test in `tests/DesktopPlus.Tests`.

## Coding style

- Follow the code around you: file layout, naming and patterns.
- C# with nullable reference types on. Always use braces, even for one-line `if` bodies.
- Settings go in `Config/Settings.cs` through `Set(...)`, so they save and notify. Replace a list or dictionary with a new instance instead of changing it in place.
- Keep widget text effect-free: an effect on text blurs the glyphs. Shadows and glows are drawn as a separate layer behind the text.
- Anything that redraws often (glass, video, animations) must pause when Performance mode asks for it and when a fullscreen app is in front.
- Comments explain why, not what. Keep them to a line where you can.
- Don't add a NuGet package for something a few lines can do.

## Themes

Themes are XAML resource files in `src/DesktopPlus/Themes/`. To share a theme, add your file there, register it in the theme list in `Themes/ThemeManager.cs`, and include a screenshot of the bar using it.

## License

By contributing, you agree that your contribution is licensed under the [GNU General Public License v3.0](LICENSE), the same as the rest of Desktop+.
