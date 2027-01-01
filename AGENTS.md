# Repository Guidelines

## Project Structure

JAM ShowTier is a desktop app with a shared C# organizer. Windows uses WPF and .NET Framework 4.8. Linux uses GTK 3 and .NET 10. The app source is in `src/`, tests in `tests/`, tools in `tools/` and the user manual in `README.md`.

- `App.cs` handles startup, window events, and scan and move progress. `MainWindow.xaml` defines the interface and result row styles.
- `SystemAppearance.cs` maps Windows colors, light and dark mode, and accessibility settings to shared WPF resources. Use dynamic resources for new controls and attach new windows to the same appearance service.
- `Organizer.cs` owns presets, episode classification, scan results and folder moves. `Preview.cs`, `DuplicateComparison.cs` and `MergePreview.cs` are shared. Keep filesystem operations in `WindowsPath.cs` and `linux/LinuxPath.cs`. Preserve no-overwrite renames and verification before removing originals.
- `MediaMetadata.cs` reads episode durations. `MediaCache.cs` caches them and `MoveHistory.cs` records moves and handles undo. On Windows keep `MediaInfo.dll` and `MediaInfo.License.html` inside the `app` folder next to the executable. Linux loads the system MediaInfo library.
- `src/linux/Core.props` selects shared sources for the GTK app and console tests. Keep C# in the top level of `src/` compatible with the Windows build. Use the `LINUX` conditional only where needed for differences in the frameworks or native APIs.
- `Build.ps1` generates the icon, embeds it and the XAML, and stages `JAM ShowTier.exe` and its `app/` files under `dist/windows/ShowTier/`. Keep `assets/MediaInfo.dll` at its approved repository path. Keep compiled programs under `dist/`. See [contributor instructions](CONTRIBUTING.md).

## Build and Run

Run these commands from the repository root in PowerShell on 64-bit Windows. Use a fresh destination for each build. Existing outputs are protected.

- `& '.\tools\Build.ps1'` builds the app with the Windows .NET Framework compiler. Use `-Package` for a ZIP in `dist/packages/` or `-OutputDirectory` for an existing alternate directory.
- `& '.\dist\windows\ShowTier\JAM ShowTier.exe'` launches the built app. You can also double-click it in Explorer.

For native Linux builds use `bash tools/build-linux.sh` and launch `./dist/linux/ShowTier/JAM\ ShowTier`. See [Linux development](docs/Linux.md) for dependencies, packaging and isolation. Keep both platforms together in this checkout. WSL on Windows is for builds and tests only.

## Coding Style

Use four spaces in C# and PowerShell and two spaces per nesting level in XAML. Use PascalCase for C# types, methods, properties, and XAML control names. Use camelCase for C# locals and private instance fields. Keep C# compatible with the compiler invoked by `Build.ps1`. When renaming a XAML control, update its lookup in `App.cs`. The repository has no configured formatter or linter.

## Testing

Always delete all temporary files and folders you create for testing, including those outside the repository. Clean up after every run, even if tests fail or are interrupted. Use `try`/`finally` in test scripts and verify cleanup before finishing. Preserve pre-existing files and user data.

Run `tests/Test-Core.ps1` on Windows and `bash tests/test-linux.sh` in a Linux graphical session. Both compile `tests/CoreTests.cs` against the production organizer. Run the Windows checks below separately. Linux must use synthetic XDG profiles and disposable libraries, including for GTK appearance tests.

Run `tests/Test-Package.ps1` to check the isolated distribution. After building, run `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -STA -File .\tests\Test-Appearance.ps1` to check live Windows settings, light and dark mode, dialogs and saved choices without changing desktop preferences. Run `tests/Test-MediaInfo.ps1` in a fresh 64-bit Windows PowerShell process to verify the bundled DLL and duration reading. For library operations, use `tests/Test-Staging.ps1` in Windows PowerShell with `-STA` to scan disposable Gigas, High, Low and Staging folders, verify the preview, then apply and undo moves.

- For classification changes, check that shared cutoffs go to the higher tier. Check overlaps, half-episode thresholds, ties, and excluded supplements. For bitrate tests, use valid media and an unreadable file.
- For result display changes, check duplicate names and empty folders. Empty duplicates should appear red.
- For scan scheduling changes, compare results at one worker and several workers.
- For move changes, check selection, collisions, and undo. Verify the entire show folder arrives and returns. Include a two-volume fixture when changing cross-volume behavior.

## Commits and Pull Requests

Use a short imperative subject such as `Highlight empty show folders`. In pull requests, summarize the behavior change, list the checks you ran, link related issues when available, and include screenshots for visible UI changes.

## Windows appearance

Use Windows Personalization as the default source of light/dark mode, accent variants, typography, transparency and accessibility settings. Follow Windows 11 Fluent Design and prefer native controls. Use dynamic WPF resources and the existing appearance service for live changes across all windows, title bars, menus, dialogs, inputs and scrollbars. Preserve the light/dark toggle and its Follow Windows command. Additional independent appearance settings require an explicit request.

Keep System Default available without a theme collection. Embed `src/ThemeGallery.xaml` and `src/ThemeManager.xaml` in the executable. Keep imported themes in the user's private `themes.local.json` alongside the appearance preference. Never bundle user imports or modify their source files. Use synthetic JSON fixtures to verify import, removal, keyboard access, live dialogs, saved choices, System Default, contrast and Windows overrides in isolation.

## Preset and library privacy

Preset names, settings, library and staging locations, cached media paths and Move History contents are private, regardless of repository visibility. Protect copied details including show names, source and destination paths, record and batch IDs, times, notes and fingerprints. Never put them in source, examples, tests, filenames, messages, tags or build products. Use disposable synthetic fixtures. Keep the organizer executable and runtime data out of Git.

On a new checkout, review the hooks and sync helper before running them. On Windows, before committing or pushing, verify that `git config --get core.hooksPath` reports `.githooks`. Preserve any custom hooks and resolve conflicts before uploading. If a check blocks an operation, correct the contents or settings and retry. Do not bypass the checks.

The hooks read local presets, Move History and the episode cache in memory. They check the staged snapshot, commit message and full history of the branches and tags being pushed. On Windows run `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tests\Test-Privacy.ps1` to verify the hooks using disposable local repositories. On Linux run `python3 -I -B tests/test_linux_privacy.py -v`. See [Linux privacy checks](docs/Linux-Privacy.md) for profile locations and coverage. Never copy another computer's settings to satisfy the checks.

Before each release, build from the reviewed commit with `tools/Build.ps1 -Package`. Check the exact archive and final notes together with `tools/Test-ReleasePrivacy.ps1 -PackagePath $zip -MessageFile $notes`. Recheck after any change. Compare the reported SHA-256 with the upload. Review the extracted package, notes and screenshots privately. Never publish on a failed check or unresolved match. Never use real profiles for screenshots. Inspect the pixels and metadata of each capture before approving its exact Git blob ID and path in both scanners. Keep historical approvals and update this repository’s Linux policy and renew independent local approval. See [the release checks](CONTRIBUTING.md#privacy-checks).

On another computer with a copy from before the privacy cleanup, preserve any uncommitted work locally and start with a fresh clone. Review any changes before transferring them. Never merge or push the old history.

## Automatic Git synchronization for Codex

Routine fetches, fast-forwards, local commits and pushes to the personal GitHub repository `JramJAM/ShowTier` are authorized for every development task on every computer. The GitHub default and shared development branch is `main`, tracking `origin/main` on Windows and Linux. Use the current branch's corresponding upstream when working on an explicitly requested feature branch.

On Windows, run the following automatically from the project root on each development task. Use the Linux workflow on Linux. The helper handles the remote checks, fetch, safe fast-forward and verified push described below. Continue to review files, commits and test results yourself. Never upload unreviewed work.

- Before editing, inspect the working tree, branch and upstream. Run `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tools\Sync-Project.ps1 -Phase Start`. This checks the approved destination and installs the reviewed hooks when a fresh clone has no custom hooks. Local commits wait for review.
- After validation and a review of every outgoing commit, run `powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tools\Sync-Project.ps1 -Phase Finish`. Only the current branch is synchronized. Confirm the reported commit and run `git status --short --branch` to account for local files.
- Stop uploads if the helper or privacy checks fail. Resolve the reported issue and retry. Use a GitHub noreply address for local commits. For an explicitly requested new branch with no upstream, complete the first reviewed push with tracking as described below.
- Verify changes to synchronization with `tests/Test-Privacy.ps1` and `tests/Test-Sync.ps1`. Both use disposable repositories.

1. Before editing, run `git status --short --branch`, inspect the current branch and its upstream, and verify the origin fetch URL and all push URLs point exclusively to this repository. Check `gh api --hostname github.com repos/JramJAM/ShowTier` for the exact owner/name, ID `1502554296`, public or private visibility and default branch `main`. Stop remote operations if any check fails. Never change visibility.
2. Fetch origin. Compare the current branch with its upstream using `git rev-list --left-right --count HEAD...@{upstream}` (quote the revision expression in PowerShell). If only behind, fast-forward with `git merge --ff-only '@{upstream}'` when local work is safe. Check tracked, untracked and ignored local files for overlap with incoming changes. Preserve staged and unstaged work, avoid automatic stashing, and stop on a collision or divergence. Establish a reviewed local baseline for eligible pre-task changes before making edits. Keep unrelated or incomplete user work separate.
3. Use descriptive, focused commits at validated milestones. Review candidate files, tracked files and the staged diff for secrets, private data, machine settings and generated output before committing. Inspect all outgoing history before pushing. If sensitive history is found, stop before upload and explain remediation. Keep credentials and runtime data local.
4. After validation, commit completed changes, recheck the destination and privacy, and push normally to the matching branch on origin. Set upstream tracking on the first push of an intended new branch. Fetch again and verify the local and upstream commit IDs match, the ahead/behind counts are both zero, and any remaining working-tree changes are accounted for. Report the commit ID, checks and sync status.
5. On a rejected push, fetch and compare again. Fast-forward when safe. Preserve both sides of divergence and report the competing commits before integration. Never force-push, destructively reset, rewrite history or delete a branch without explicit authorization. Prefer a revert commit for rollback.
6. If network access or authentication fails, preserve local work and commits, report what could not be verified or pushed, and retry at the start of the next task. Confirm synchronization before handing development to another computer.

## Shared Linux workflow

For the owner's linked Linux checkout, run these steps automatically on authorized development and synchronization tasks. Skip them for read-only requests. Use the existing Windows procedure on Windows.

Before cloning, check both ~/Projects and ~/Documents/ChatGPT for Smart-Show-Sorter and ShowTier. Preserve both if present. Verify the repository ID and history before migrating an old folder or origin. For a clean master checkout, fetch main, prove origin/main contains the local tip, then switch to main tracking origin/main. Preserve custom fetch rules and unpublished work. Replace only exact previous managed hooks.

Linux privacy policy (one JSON line for the owner helper)

```json
{"repository":"ShowTier","id":1502554296,"branch":"main","scanner":"tools/linux_privacy.py","sha256":"5d6c3211b664513df1e14d2c34030cc18d8100d37bf5bec9238dfea2d9c959d7","mode":"message","previous":"Smart-Show-Sorter"}
```

Set `helper="${CODEX_HOME:-$HOME/.codex}/shared/project_sync.py"`. Before first use or a policy change, independently verify the destination, scanner, mode and SHA-256 against reviewed history. During migration compare with the previous trusted pin. After review run `python3 -I -B "$helper" --approve-policy DIGEST` with the SHA-256 of the exact JSON line without its newline. Never approve based solely on checkout contents. Keep approvals outside this repository on each computer. Changes to this scanner require an updated policy here and a fresh local review. Preserve existing hooks throughout migration.

1. From the project root, check status, current branch, upstream and origin URLs. Run `python3 -I -B "$helper"` before editing. It verifies the repository, fetches, fast-forwards when safe and installs or verifies the reviewed local hooks. Preserve custom hooks. Stop on conflicts or an unrecognized scanner.
2. Review staged files and identities, test affected behavior, then commit only the task. Run the helper again. After the privacy checks pass, inspect every outgoing commit, message, file and binary in the reported range. Check for private data known only on other computers. Keep profiles local.
3. For the exact reviewed range run `python3 -I -B "$helper" --publish BASE TIP` with the two full commit IDs. Verify the shared branch matches GitHub. Never force, skip protection or publish unrelated work. Keep local commits pending if access, validation or review fails.
