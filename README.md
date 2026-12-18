# JAM ShowTier

## Overview

JAM ShowTier sorts TV shows into three libraries based on the size or bitrate of individual episodes. It scans your existing collection and can include new shows from an optional **Staging** folder.

**Scanning leaves your files in place.** You review the proposed moves and choose which ones to confirm. Each show moves as a whole folder, including seasons, subtitles, artwork and extras. You can undo eligible moves from **Move history**.

## System Requirements

- A 64-bit Windows PC with Windows PowerShell 5.1 and .NET Framework 4.8 or 4.8.1. The steps below were tested on Windows 11.
- Access to the [ShowTier repository](https://github.com/JramJAM/ShowTier) to download the app.
- Read access to scan your folders and permission to move files between them.

## Installation

If you used Video Library Organizer on this Windows account, JAM ShowTier uses your existing presets, appearance and move history. Close the older app before starting JAM ShowTier.

If you already have a folder containing `JAM ShowTier.exe` and `app`, keep them together and go to **Getting Started**. Older versions use `data` instead. Keep each version in a separate folder with its matching files.

1. Sign in to GitHub, open the repository and select **Code → Download ZIP**.
2. In File Explorer, right-click the ZIP file and select **Extract All**. Choose a folder where you can save files.
3. Open the extracted folder that contains the `src` and `tools` folders. Stay in that folder for the next steps.
4. Click the File Explorer address bar, type `powershell` and press **Enter**.
5. Paste this command into PowerShell and press **Enter**.

   ```powershell
   powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\tools\Build.ps1
   ```

6. When the command finishes, open `dist`, then `windows`, then `ShowTier`. You can move this whole folder anywhere you have write access. Keep `JAM ShowTier.exe` beside `app`. The `app` folder contains `MediaInfo.dll` and its license.

## Getting Started

![JAM ShowTier showing the four library locations and move preview](docs/screenshots/organizer.png)

1. Double-click `JAM ShowTier.exe`.
2. Under **Library locations**, use **Browse…** to choose an existing folder for each of **Gigas**, **High** and **Low**. Create empty folders in File Explorer if needed. The folders can have any names, but they must be separate. None can be inside another.
3. For incoming shows, choose a fourth, separate folder for **Staging**. The app can move shows out of Staging. Leave it blank to scan just the three libraries.
4. Put each show in its own folder directly inside a library or Staging. The app looks inside season folders and skips loose videos at the top level.
5. Leave **Sort by** set to **File size** for your first scan. Select **Save preset…**, enter a name and select **Save**.
6. Select **Scan library**. Look under **Move preview** to see the current and proposed locations for each show.

This example appears as one show with two main episodes. The trailer travels with the show but does not affect the decision.

```text
Staging
└── Example Show
    ├── Season 01
    │   ├── Episode 01.mkv
    │   └── Episode 02.mkv
    └── Extras
        └── Trailer.mp4
```

## How to Use

### Choose how shows are sorted

Use **Sort by** to choose **File size** in decimal gigabytes (GB) or **Bitrate** in megabits per second (Mbps). Bitrate uses the whole file, including audio, and its running time.

| Library | Default file size per episode | Default bitrate per episode |
| --- | --- | --- |
| Gigas | 4 GB or more | 40 Mbps or more |
| High | 2 GB to under 4 GB | 20 Mbps to under 40 Mbps |
| Low | Under 2 GB | Under 20 Mbps |

A library qualifies when **at least half** of the main episodes fit its range. For example, if six of ten episodes are 3 GB each and the other four are 1 GB each, the show qualifies for **High**.

- If two libraries tie, the show stays in its current library if it qualifies. Other ties, including ties in Staging, go to **Review**. The same applies if no library qualifies.
- Edit the limits beside each library to change the ranges. A shared cutoff goes to the higher library. Ranges cannot overlap. Episodes in a gap count toward the total without qualifying for any library.
- **Parallel shows** controls how many shows the app scans at once. Choose 1 to 5. The default is 4.

### Review and apply moves

> **Checked shows hidden by a filter still move.** Both **Select all moves** and **Clear checks** affect the full list.

1. Use **Show** to filter the results. **Move** rows start checked. **Keep** rows stay in place. Select a **Review** row to read the reason below the list.
2. Select **Explain decision** to see which files counted. The app excludes recognized extras, specials, OVAs, empty videos and disc images.
3. For a small first batch, select **Clear checks**, then check just the shows you want to move.
4. Select the button showing the number of moves, such as **Apply 2 moves**. Check the totals for each destination and select **Yes** to confirm.

**Cancel** stops further work. Moves that already finished stay in place.

### Resolve duplicates and review decisions

- To inspect a show, right-click its row and choose **Open folder in Explorer**. To compare episodes across two shows, select **Compare folders** and choose a second folder under **Compare with**.
- If a move would combine same-name folders, select **Merge conflicts** and double-click a conflict or select **Preview merge**. The preview compares videos, including bonus videos. It never merges or overwrites files.
- To choose a destination for a **Review** row, right-click it and select **Override decision**, then a destination such as **Move to High**. The app must be able to read the folder, and the destination must be free. This checks a **Manual move** for the current scan. To cancel it before applying, right-click the row and select **Restore Review decision**.

### Undo a move

1. On the same computer and Windows account, open **Move history** and select a record.
2. Select **Undo selected move** for one show or **Undo batch** for all eligible moves from the same confirmation.
3. Confirm the restore, then scan again. Shows originally moved from Staging return there.

### Manage presets

- Choose a **Preset** to reload your folders, sorting mode, limits for both modes and **Parallel shows** setting. Save under the same name to update it or a new name to keep both. **Delete** removes only the saved preset.
- Presets, appearance, cached episode durations and move history are stored locally for your Windows account. Set up the folders separately on another computer.

### Choose colors

Select the **palette** at the bottom right to open **Color themes**. Click a card or use the arrow keys to apply and save a theme immediately. Press **Home** for **System Default** or **End** for the last theme. **Done** and **Esc** close the list and keep your choice.

![Color themes with Graphite Blush selected and five sample colors per theme](docs/screenshots/color-themes.png)

The **sun** means light mode is active. The **moon** means dark mode is active. Click that button to leave a custom theme and switch directly to the opposite Windows appearance. This changes only JAM ShowTier. When the chosen mode matches Windows, the app follows Windows again. Otherwise it remembers your choice.

To follow Windows at any time, choose **System Default** or right-click the sun or moon and choose **Follow Windows**. Windows contrast colors take priority. In contrast mode, clicking the button clears your saved override.

## Troubleshooting

| Problem | What to try |
| --- | --- |
| PowerShell cannot find the script | Open PowerShell in the folder containing `src` and `tools`, then repeat step 5 of Installation. |
| Windows says the script is unsigned | If you trust the download, open `tools`. Right-click `Build.ps1` and select **Properties**. If **Unblock** appears, select it, click **OK** and retry step 5 from the folder containing `src` and `tools`. |
| The app cannot use a folder | Check that the drive or network share is available. Choose separate folders and avoid symbolic links and junctions. |
| No shows appear | Choose **All results**. Check that each show has its own folder one level below the selected location. |
| Bitrate fails or an episode has no duration | Check that `app` is beside the executable and contains `MediaInfo.dll`. If you updated an older copy, close the app and repeat the build in step 5. Use **Explain decision** to identify unreadable files or try **File size**. |
| A move failed | Choose **Needs review**, select the failed row and read the details. Check permissions and whether the destination is occupied, then scan again. |
| Undo is blocked | Check that both locations are available, nothing occupies the original folder name and the moved folder is unchanged. After an interruption, inspect both locations before moving anything again. |
