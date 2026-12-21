# JAM ShowTier

## Overview

JAM ShowTier helps you decide where to store each TV show. It checks the size or bitrate of individual episodes, then suggests one of three folders for the whole series. You can sort shows you already have or bring in new ones from a separate **Staging** folder.

**A scan only previews changes.** You choose which moves to confirm. When a show moves, its seasons, subtitles, artwork and extras go with it.

## System Requirements

- Windows 11 on an x64 PC with .NET Framework 4.8 or 4.8.1.
- Permission to read the folders you scan. To move shows, you also need permission to remove files from the original location and write to the destination.

## Installation

1. Open the [latest JAM ShowTier release](https://github.com/JramJAM/ShowTier/releases/latest).
2. Under **Assets**, download the **JAM ShowTier** ZIP for Windows. The **Source code** archives are for developers.
3. In File Explorer, right-click the downloaded ZIP, choose **Extract All** and select a new folder.
4. Open the extracted **ShowTier** folder. Double-click **JAM ShowTier.exe**.

Keep `JAM ShowTier.exe` and the `app` folder together. To move the program, close it and move the entire `ShowTier` folder. You can read this guide offline in `app/README.md`. The bundled MediaInfo library and its license, `MediaInfo.License.html`, are also in `app`.

**Upgrading?** Save any preset changes and let any moves finish before closing the old copy. Extract the new ZIP into a separate folder. Open the new copy under the same Windows account on the same computer. Check your presets and **Move history**, then scan again before moving shows. You do not need to copy settings into the new folder.

## Getting Started

For your first scan, try a copy of one show in **Staging** and three empty destination folders. That way you can see what the app will do before using your full collection.

1. Create three separate folders in File Explorer. In the **Library locations** sidebar, use the three-dot button to the right of each path under **Gigas**, **High** and **Low**. You can also type the full paths to existing folders.
2. For incoming shows, use the three-dot button beside **Staging** at the top of **Move preview**, next to **Parallel Scan**. Leave this field blank to scan only the three libraries. None of the selected folders can be inside another.
3. Put each show in its own folder directly inside one of those locations. Episodes can be inside season folders. Loose video files at the top level are skipped.

   ```text
   Staging
   └── Example Show
       ├── Season 01
       │   ├── Episode 01.mkv
       │   └── Episode 02.mkv
       └── Extras
           └── Trailer.mp4
   ```

4. Under **Sort by**, choose **Bitrate** to match the scan below. The default **File size** option works without reading episode durations. Open the three-dot menu beside **Preset**, choose **Save preset…**, enter a name and select **Save**.
5. Select **Scan library** at the bottom of the sidebar. Select a row in **Move preview** to read the explanation below the table.

In the example above, the two episodes determine where the show belongs. The trailer travels with the show but does not count toward the decision.

## How to Use

### Check the preview and move shows

Drag the divider to resize the sidebar. Select **«** to hide it and give the preview more room. Select **»** to bring it back.

The preset, folders and seven shows below are fictional examples. This **Bitrate** scan proposes four moves, keeps two shows in place and leaves one for review.

![JAM ShowTier with Bitrate selected and a completed Move preview showing four moves, two kept shows and one tie](docs/screenshots/organizer.png)

Look at **Paper Kite Club** in the selected row. Three episodes fall in **High** and three in **Low**. Because the show is in **Staging**, the tie leaves it there for you to review.

Read **Current** and **Destination** to see where a folder is and where it would go. **Note** summarizes the reason. For example, the first row shows that five of the six main episodes qualify for High.

- Show names are always bold. A proposed move also makes both folder columns and the note bold, even if you clear its check. The check determines whether the move will run.
- Every decision except **Keep** is bold. Select **Explain decision** below the table to see which files counted. The app skips recognized extras, specials, OVAs, empty videos and disc images when sorting.
- Choose a result type under **Show**, type part of a folder name in **Filter shows…**, or use both together. Press **Esc** in the search box to clear the name. In a narrow window, look for **Filter…**.

| Decision | What happens |
| --- | --- |
| **Move** | The app proposes a new location. These rows start checked. |
| **Keep** | The show already fits its current library. |
| **Review** | The show stays in place. Select the row to see what needs attention. |

> **Search and filters can hide checked moves.** The app includes all checked rows when you apply changes. **Clear checks** and **Select all moves** also affect the full list.

1. Clear the search box, choose **All results** and select **Clear checks**.
2. Check only the shows you want to move. For a first try, choose one.
3. Select the button showing the number of moves, such as **Apply 1 move**. Review the totals for each destination and select **Yes** to proceed.

**Cancel** stops further work. Completed moves stay in place. To reverse them, use **Move history**.

### Choose how episodes are measured

Use **Sort by** to switch between **File size** and **Bitrate**. File size uses decimal gigabytes (GB). Bitrate uses the size of the whole file, including audio, and the running time to calculate megabits per second (Mbps).

| Library | Default size per episode | Default bitrate per episode |
| --- | --- | --- |
| Gigas | 4 GB or more | 40 Mbps or more |
| High | 2 GB to under 4 GB | 20 Mbps to under 40 Mbps |
| Low | Under 2 GB | Under 20 Mbps |

A library qualifies when **at least half** the main episodes fall in its range. For example, six 3 GB episodes and four 1 GB episodes put a ten-episode show in **High**.

- If two libraries qualify, the show stays where it is if its current library qualifies. Otherwise the app marks it **Review**. A tie in Staging always needs review.
- If no library qualifies, the app marks the show **Review**.
- To change the ranges, edit the limits next to the library names. Ranges cannot overlap. A shared cutoff belongs to the higher range. Episodes in a gap count toward the total but do not qualify for any library.

**Parallel Scan** sets how many shows the app scans at once. Choose from 1 to 5. The default is 4.

### Compare folders and resolve conflicts

- To inspect files yourself, right-click a row and choose **Open folder in Explorer**.
- When the scan finds at least two shows, select one, choose **Compare folders** and pick the other under **Compare with**.
- If a proposed move would combine two folders with the same name, choose **Merge conflicts**. Double-click a conflict or select **Preview merge** to compare the videos, including extras. The preview never merges or overwrites files.

To choose a destination yourself, right-click a **Review** row and choose **Override decision**, then a destination such as **Move to High**. The folder must be readable and the destination free. The resulting **Manual move** is checked for this scan. To change your mind before applying it, return to **All results**, right-click the row and choose **Restore Review decision**.

### Undo a move

1. Open **Move history** on the same computer and Windows account.
2. Select a record. Choose **Undo selected move** for one show or **Undo batch** for eligible moves you confirmed together.
3. Confirm the restore and scan again. A show that came from Staging returns there.

### Save and reuse settings

Choose a **Preset** to reload its folders, sorting method, limits for both methods and **Parallel Scan** setting. Open the three-dot menu beside **Preset**. Choose **Save preset…** and use the same name to replace the settings, or enter a new name to keep both. **Delete preset…** removes the saved preset and leaves your shows in place.

JAM ShowTier stores presets, appearance, cached episode durations and move history locally. Set up your folders separately on another computer.

### Change the appearance

Select the **palette** beside the sun or moon in the upper-right corner to open **Color themes**. Click a theme or use the arrow keys to apply and save it immediately. **Home** selects **System Default** and **End** selects the last theme. Choose **Done** or press **Esc** to close the picker.

![JAM ShowTier color picker with Graphite Blush selected](docs/screenshots/color-themes.png)

The **sun** indicates light mode and the **moon** indicates dark mode. Click the button to switch to the opposite mode, including when using a custom theme. This changes only JAM ShowTier. When the selected mode matches Windows, the app follows Windows again.

To follow Windows at any time, choose **System Default** or right-click the sun or moon and select **Follow Windows**. Windows contrast settings take priority.

## Troubleshooting

| Problem | What to try |
| --- | --- |
| I cannot find the launcher. | Download the JAM ShowTier ZIP under **Assets**. Extract the whole ZIP and open **ShowTier**. A folder containing `src` and `tools` is the source code. |
| The app will not open. | Check the system requirements and close any copy already running. Extract a fresh copy and keep the `app` folder beside the launcher. |
| A folder is unavailable. | Check that its drive or network share is connected. Choose separate folders and avoid symbolic links and junctions. |
| The preview is empty. | Clear the search box and choose **All results**. Check that each show has its own folder one level below the chosen location, then scan again. |
| Bitrate is unavailable. | Check that `app/MediaInfo.dll` is present. Use **Explain decision** to find episodes with unreadable durations, or switch to **File size** and scan again. |
| A move failed. | Choose **Needs review** and select the row for details. Check permissions and whether the destination is occupied before scanning again. |
| I cannot undo a move. | Check that both locations are available, the original folder name is free and the moved folder is unchanged. After an interruption, inspect both locations before trying again. |

## License

Copyright (c) 2026 JAM ShowTier contributors.

This revision of JAM ShowTier is source-available under [MIT + Commons Clause](LICENSE). The MIT License is subject to the Commons Clause v1.0.

You can use the software personally or internally at work, study and modify the source, and freely share original copies, forks and derivative works. Keep the copyright and permission notices together with the Commons Clause notice.

The license excludes the right to "Sell" the software as defined in the Commons Clause. This includes charging third parties for a product or service whose value comes entirely or substantially from ShowTier's functionality, including qualifying hosting, consulting or support services.

Earlier versions remain subject to the terms under which you received them. Check the license for your version. Builds from this revision include the full terms in `app/LICENSE`.

For the matching source code and build instructions, open the [ShowTier release](https://github.com/JramJAM/ShowTier/releases) that matches the date on your ZIP and select **Source code (zip)** under **Assets**. See `CONTRIBUTING.md` in that download.

The bundled MediaInfo library retains its own license and third-party notices in `app/MediaInfo.License.html`. You can download the [MediaInfoLib 26.10 source and dependencies](https://mediaarea.net/download/source/libmediainfo/26.10/libmediainfo_26.10_AllInclusive.7z).
