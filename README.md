# JAM Video Library Sorter

Video Library Organizer is a Windows desktop app for sorting show folders into Gigas, High and Low libraries by episode size or bitrate. It previews proposed moves, lets you choose which moves to apply, and records them for undo.

The private GitHub repository is [JramJAM/JAM-Video-Library-Sorter](https://github.com/JramJAM/JAM-Video-Library-Sorter). Use `master` to continue the same line of development across computers.

## Set up another Windows computer

1. Install Git for Windows, GitHub CLI and Codex. For building and running, use 64-bit Windows with Windows PowerShell 5.1, .NET Framework 4.8 or 4.8.1, WPF and the Windows system WinMetadata files. The build uses the 64-bit Framework compiler included with this setup.
2. In PowerShell, sign in to a GitHub account with access to the private repository. Choose GitHub.com, HTTPS and browser authentication. Clone once per computer into a folder of your choice.

   ```powershell
   gh auth login --hostname github.com --git-protocol https --web
   gh auth setup-git --hostname github.com
   gh repo clone JramJAM/JAM-Video-Library-Sorter
   Set-Location JAM-Video-Library-Sorter
   ```

3. Configure a local commit identity if needed. These commands use the signed-in account's public login and GitHub-provided no-reply address.

   ```powershell
   $account = gh api user | ConvertFrom-Json
   git config --local user.name $account.login
   git config --local user.email "$($account.id)+$($account.login)@users.noreply.github.com"
   ```

4. Open the cloned folder as the project in Codex. Subsequent development requests use the synchronization instructions in [AGENTS.md](AGENTS.md).

## Build, test and run

From the repository root, close any running instance from this checkout, then run the following in PowerShell.

```powershell
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\Source\Build.ps1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -STA -File .\Tests\Test-Appearance.ps1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -STA -File .\Tests\Test-ThemeLibrary.ps1
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -STA -File .\Tests\Test-Staging.ps1
& '.\Video Library Organizer.exe'
```

Build once after cloning and rebuild after source changes. The executable is a local build product. Keep it beside the versioned 64-bit `MediaInfo.dll` (26.10.0.0) and `MediaInfo.License.html`. The build embeds `Source/ThemeCatalog/modern-color-schemes-1.0.0.json` and runs offline. To build with another collection in the same format, pass its JSON file to `Source/Build.ps1 -ThemeLibraryPath`.

Open **Themes** to choose from the 22 Modern Color Schemes or select **System Default** to follow Windows. The picker previews each theme's five swatches. Choosing a theme applies it immediately and saves it for the next launch. A saved selection from the previous catalog falls back to System Default. Windows contrast themes take priority.

## Local configuration and data

On first launch, browse to three distinct, existing Gigas, High and Low folders. Optionally choose a separate **Staging** folder for incoming shows, then use **Save preset**. Leave Staging blank to scan just the three libraries. Drive letters and network shares can differ between machines.

Put each incoming show in its own subfolder of Staging. **Scan library** previews its destination using the same episode size or bitrate rules as the three libraries. **Apply moves** moves checked show folders into Gigas, High or Low, including their extras. Staging empties when all its shows have been moved. Unchecked shows and shows needing review stay there. Undoing a staged move returns the show to Staging.

Library media stays in the folders you select. Each Windows account stores its presets and tier paths (`presets.json`), appearance choice (`appearance.json`), duration cache (`episode-durations-v1.json`) and move/undo records (`MoveHistory\`) under `%LOCALAPPDATA%\Intelligent Anime Library Organizer\`. Git synchronization covers the project source and build inputs. Configure library locations separately on each computer and use the originating computer for its move history. GitHub credentials stay in that computer's credential store.

## Working across computers

At the start of a development task Codex checks the working tree and private remote, fetches, and fast-forwards when safe. It reviews and commits validated changes, pushes them, and verifies the local and remote revisions match. Wait for the verified commit before switching computers. Synchronization runs during Codex tasks. Uncommitted edits and commits awaiting a successful push are available only in their original checkout.

If a connection or sign-in fails, Codex keeps local commits and retries during the next task. If the branches have diverged or incoming files would collide with local work, Codex preserves both sides and reports the revisions or files that need attention.
