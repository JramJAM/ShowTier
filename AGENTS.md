# Repository Guidelines

## Project Structure

Video Library Organizer is a Windows desktop app built with WPF and .NET Framework 4.8. All source files are in `Source/`.

- `App.cs` handles startup, window events, and scan and move progress. `MainWindow.xaml` defines the interface and result row styles.
- `SystemAppearance.cs` maps Windows appearance and Personal Theme Library tokens to shared WPF resources. Use dynamic resources for new controls and attach new windows to the same appearance service. `ThemeLibrary.cs` resolves catalog IDs and light/dark families. `ThemePicker.xaml` and `ThemePicker.cs` implement the Appearance dialog.
- `Organizer.cs` owns presets, episode classification, scan results, and folder moves. `WindowsPath.cs` handles Windows path resolution and alternate data streams.
- `MediaMetadata.cs` reads episode durations. `MediaCache.cs` caches them and `MoveHistory.cs` records moves and handles undo. Keep `MediaInfo.dll` and `MediaInfo.License.html` beside the executable.
- `Build.ps1` generates the icon, embeds it and the XAML, and writes `Video Library Organizer.exe` to the repository root.

## Build and Run

Run these commands from the repository root in PowerShell on 64-bit Windows. Close the app before rebuilding so the compiler can replace the executable.

- `& '.\Source\Build.ps1'` builds the app with the Windows .NET Framework compiler and embeds the catalog from the sibling `Themes` project. Use `-ThemeLibraryPath` for a different build-time location. Add palettes to the shared catalog and rebuild to distribute them. The executable runs independently of that folder.
- `& '.\Video Library Organizer.exe'` launches the built app. You can also double-click it in Explorer.

## Coding Style

Use four spaces in C# and PowerShell and two spaces per nesting level in XAML. Use PascalCase for C# types, methods, properties, and XAML control names. Use camelCase for C# locals and private instance fields. Keep C# compatible with the compiler invoked by `Build.ps1`. When renaming a XAML control, update its lookup in `App.cs`. The repository has no configured formatter or linter.

## Testing

After building, run `powershell.exe -NoProfile -STA -File .\Tests\Test-Appearance.ps1` to check live Windows settings and exercise alternate appearances without changing desktop preferences. For library operations, smoke-test with disposable Gigas, High, and Low folders. Scan first, verify the preview, then apply moves to those fixtures.

Run `powershell.exe -NoProfile -STA -File .\Tests\Test-ThemeLibrary.ps1` for the theme cards, semantic roles, dialog coverage, Windows-mode changes, and saved preference compatibility.

- For classification changes, check that shared cutoffs go to the higher tier. Check overlaps, half-episode thresholds, ties, and excluded supplements. For bitrate tests, use valid media and an unreadable file.
- For result display changes, check duplicate names and empty folders. Empty duplicates should appear red.
- For scan scheduling changes, compare results at one worker and several workers.
- For move changes, check selection, collisions, and undo. Verify the entire show folder arrives and returns. Include a two-volume fixture when changing cross-volume behavior.

## Commits and Pull Requests

The repository has no commit history yet. Use a short imperative subject such as `Highlight empty show folders`. In pull requests, summarize the behavior change, list the checks you ran, link related issues when available, and include screenshots for visible UI changes.
