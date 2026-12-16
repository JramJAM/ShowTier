# Contributing to JAM Video Library Sorter

The Windows app is called **Video Library Organizer**. Use 64-bit Windows 11,
Windows PowerShell 5.1, .NET Framework 4.8 or 4.8.1 and Git for Windows.
The build uses the Windows C# compiler and Windows metadata. No NuGet restore
or personal profile is needed. Run commands from the checkout root.

## Build and run

Edit C# and WPF XAML in `src/`. The compiler embeds the window, theme picker, theme collection and icon.
Keep the reviewed x64 MediaInfo library and license in `assets/`.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tools\Build.ps1
& '.\dist\windows\Video Library Organizer\Video Library Organizer.exe'
```

The app uses the same per-user presets and move history as earlier builds.
Use the automated tests below for isolated runs. For a manual check, use a
test Windows account and disposable media. Never apply moves to a real library.

Build a standalone ZIP in `dist/packages/` with the following command.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tools\Build.ps1 -Package
```

Each build stages only the app, runtime dependency, license and manual.
Both modes protect existing outputs. To repeat, pass `-OutputDirectory` with
an existing empty folder. Use `-AppFolder` with the resulting application
folder for the Appearance, MediaInfo and Staging tests. Launch the new build from `dist/windows/`.
Keep the executable beside its matching `app/` folder. Leave older builds with their original `data/` folder.

## Color themes

Use the palette beside the sun or moon to select a theme. Arrow keys change
the selection immediately. Press Escape or choose Done to close the gallery.
System Default follows Windows again. The sun means light mode is active and
the moon means dark mode is active. The tooltip describes the next action.
Click to switch to the opposite Windows mode, even from a custom theme.
Choosing the mode Windows currently uses restores automatic updates.
The other choice is saved as an app-only override.
In a contrast theme the button restores System Default and keeps contrast colors.

The appearance service maps roles from `assets/modern-color-schemes.json`
to live WPF resources. Only update the catalog on explicit request. From
Modern Color Schemes, check the sibling checkout with
`npm run catalog -- --only JAM-Video-Library-Sorter`. Use `--checkout <path>`
for a different checkout. Review the export and its SHA-256 before appending
`--apply <reviewed-sha256>`. Review the JSON and `tests/catalog.sha256`
together. The approval file is used only by tests. Run the Appearance and
Package checks against fresh builds to verify the embedded data.

## Test

After a default build, run each check in a fresh process.

```powershell
foreach ($test in 'Appearance','MediaInfo','Staging','Package','Privacy','Sync') {
    powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -STA -File ".\tests\Test-$test.ps1"
    if ($LASTEXITCODE) { throw "$test failed." }
}
```

The tests use synthetic folders and settings, generated audio, isolated builds
and disposable repositories. For Linux or WSL, see [privacy tests](docs/Linux-Privacy.md).
The desktop app requires Windows.

## Submit a change

Create a topic branch and open a pull request against `main`. Explain the
problem, the behavior change and the checks you ran. Include a regression
test where practical. Review `git diff --check` and the staged files. Keep
presets, media paths, profiles, logs, generated apps and archives out of Git.
Use your own identity. The owner sync procedure in [AGENTS.md](AGENTS.md)
is for the maintainer's checkout.
