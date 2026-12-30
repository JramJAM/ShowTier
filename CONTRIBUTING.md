# Contributing to JAM ShowTier

Both desktops use the same sorting, comparison, cache, move and undo code in `src/`.
For GTK builds, tests and packaging, see [Linux development](docs/Linux.md).

## Windows prerequisites

Use 64-bit Windows 11,
Windows PowerShell 5.1, .NET Framework 4.8 or 4.8.1 and Git for Windows.
The build uses the Windows C# compiler and Windows metadata. No NuGet restore
or personal profile is needed. Run commands from the checkout root.

## Build and run

Edit C# and WPF XAML in `src/`. The compiler embeds the window, theme picker, theme manager and icon.
Keep the reviewed x64 MediaInfo library and license in `assets/`.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tools\Build.ps1
& '.\dist\windows\ShowTier\JAM ShowTier.exe'
```

The app uses the same per-user presets and move history as earlier builds.
Use the automated tests below for isolated runs. For a manual check, use a
test Windows account and disposable media. Never apply moves to a real library.

Build a standalone ZIP in `dist/packages/` with the following command.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tools\Build.ps1 -Package
```

Each build stages only the app, runtime dependency, bundled themes, license and manual.
Both modes protect existing outputs. To repeat, pass `-OutputDirectory` with
an existing empty folder. Use `-AppFolder` with the resulting application
folder for the Appearance, MediaInfo and Staging tests. Launch the new build from `dist/windows/`.
Keep the executable beside its matching `app/` folder. Leave older builds with their original `data/` folder.

## Privacy checks

After reviewing the Windows hooks, use `git config --local core.hooksPath .githooks` in a new clone with no custom hooks. Preserve existing hooks and resolve conflicts first. The checks inspect the staged snapshot, commit messages, tag and branch names being pushed, and the history behind them. The push guard also requires the maintainer's verified origin. Linux uses [a separate scanner](docs/Linux-Privacy.md).

Windows reads local settings, Move History and the episode cache under the original application data folder in memory. Checks cover saved presets and folders, staging paths, move details, copied values and common serialized forms. A missing profile limits what the scanner can recognize. If a file is unreadable, preserve it and investigate privately. Never copy personal data into a test or another checkout. Review common words, transformed text and data known only on other devices yourself.

The ZIP build scans the source inputs and finished archive. It requires the expected nine files, exact support file contents and reviewed images. Use only screenshots captured with disposable data. Check each image visually and inspect its metadata before registering its path and Git blob ID in both scanners. Keep previous approvals for history checks.

Before uploading a release, set `$zip` and `$notes` to the final archive and the local UTF-8 release notes file. Run this from the reviewed checkout.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tools\Test-ReleasePrivacy.ps1 -PackagePath $zip -MessageFile $notes
```

Stop if a check fails. Review the extracted files and notes, record the printed SHA-256 and upload only the verified builder output. Rerun the checks after any change. A matching hash identifies the checked archive. The scanner cannot establish where an arbitrary executable came from or read text from pixels.

## Color themes

Both platforms use `PaletteLibrary.cs`, `ColorTheme.cs` and `ThemeJson.cs`.
The picker displays one card per reciprocal light/dark pair. The manager
works with individual variants. See the [user manual](README.md#change-the-colors).

The reviewed `assets/JAM Themes.json` matches JAM Theme Builder at `afa2c52`.
Both builds copy it to `app/assets/`. Both scanners pin its public Git blob
and path so a private collection cannot replace it in the repository.

At startup and each time the picker opens, ShowTier reads the installed
`app/assets/JAM Themes.json` and the profile's `User Themes.json` independently.
Imports create or update only the personal file. A personal ID overrides
a matching installed ID regardless of case. Removal edits the owning file,
so replacing the installed file also replaces any edits to its contents.
The appearance preference stays in `appearance-v1.local.json`. Older
combined libraries stay inactive. There is no default ID history.

Run tests with disposable app folders as well as isolated settings.
The core and desktop tests exercise replacement, missing and damaged files,
previews, cross-file pairs, stale edits and all four export formats.
Use synthetic files for tests and keep profile data out of Git and packages.

## Test

After a default build, run each check in a fresh process.

```powershell
foreach ($test in 'Core','Appearance','MediaInfo','Staging','Package','Privacy','Sync') {
    powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -STA -File ".\tests\Test-$test.ps1"
    if ($LASTEXITCODE) { throw "$test failed." }
}
```

The tests use synthetic folders and settings, generated audio, isolated builds
and disposable repositories. For a cross-volume Windows check, pass
`-SecondVolumeDirectory` to `tests/Test-Core.ps1` with an existing test
directory on a different drive from the temporary directory. For Linux
or WSL, see [privacy tests](docs/Linux-Privacy.md).

## Submit a change

Create a topic branch and open a pull request against `main`. Explain the
problem, the behavior change and the checks you ran. Include a regression
test where practical. Review `git diff --check` and the staged files. Keep
presets, media paths, profiles, logs, generated apps and archives out of Git.
Use your own identity. The owner sync procedure in [AGENTS.md](AGENTS.md)
is for the maintainer's checkout.

## Corresponding source

Build each release from the clean commit targeted by its date tag. Include the links below beside the binaries in the release notes, replacing `YYYYMMDD` with the tag. GitHub generates the first archive from that tag, including the build scripts.

- [JAM ShowTier source](https://github.com/JramJAM/ShowTier/archive/refs/tags/YYYYMMDD.zip)
- [MediaInfoLib 26.10 source, dependencies and build projects](https://mediaarea.net/download/source/libmediainfo/26.10/libmediainfo_26.10_AllInclusive.7z)
- [GtkSharp 3.24.24.95 source and build projects](https://codeload.github.com/GtkSharp/GtkSharp/tar.gz/964cb9c31506adf7c1c68fe8a6ac8c8076237f3a)

Check all downloads against the release inputs. The GtkSharp archive has SHA-256 `7e1e6bc4ae1ad356f884512cc3d58f7e1c642ee5dfafc7ded547473d287f3cef`. To build its libraries with the .NET 6 SDK, run `dotnet tool restore` and `dotnet cake build.cake --BuildVersion=3.24.24.95 --BuildTarget=PackageNuGet` from the upstream source root.

The 26.10 source archive has SHA-256 `4af638ec0da9a81736a0ff02294f55edd91acf385cb4e3f8a0dd0b2f2d88fbed`. Retain matching source for as long as you distribute binaries. If an upstream download disappears, provide a verified copy and update the links and checks before distributing again. When replacing a same-day release, preserve access to the earlier source by its full commit ID.

## GitHub Actions

Use **Actions → ShowTier → Run workflow** for a development build of both desktops.
The same checks run on main, pull requests to main and Tuesday mornings (UTC).
Inspect the job logs for build and test results. Development packages expire with
the runners. No Actions artifacts or shared caches are requested. Each job requires
the original public repository and a standard hosted runner.

Weekly and manual summaries list NuGet updates and upstream versions of the
actions, actionlint and MediaInfoLib. Review changes to action commit pins,
the NuGet lockfile, library notices and scanner approvals together as applicable.
Dependency checks use the guarded workflow so no separate update runner is needed.
CodeQL reports C#, Python and workflow findings under Security.

Only push a new YYYYMMDD tag for an authorized release after reviewing the main
revision, manual, screenshots, package contents and upgrade behavior. The date
comes from the tag, independent of runner time zones. Both platforms and CodeQL
must pass first. Linux verifies third-party sources and stages the tested tarball
in a draft. Windows checks its tested ZIP with the final notes and verifies both
downloads before and after publishing. GitHub replaces spaces in asset names
with dots. Local privacy hooks remain essential because hosted jobs cannot read
your settings.

Existing tags and releases need separate review for same-day updates. The workflow
refuses to overwrite an existing release or resume a draft automatically. Inspect
any failed draft and its run before recovery. A failure after publication requires
checking the live downloads. A manual development build cannot publish.
