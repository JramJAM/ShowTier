# JAM ShowTier

## Overview

JAM ShowTier checks the file size or bitrate of your TV episodes and suggests a library for each show. Sort an existing collection or bring in new shows from **Staging**.

**Scanning only creates a preview.** You decide which moves to confirm. Each move takes the whole show folder, including seasons, subtitles, artwork and extras.

## System Requirements

- **Windows** requires Windows 11 x64 and .NET Framework 4.8 or 4.8.1. The Windows package includes MediaInfo.
- **Linux** requires an x86-64 desktop with GTK 3.24, .NET 10 Runtime, glibc 2.28 or newer, Linux kernel 5.8 or newer and a mounted proc filesystem. Use a case-sensitive filesystem with UTF-8 names. Install MediaInfo (`libmediainfo.so.0`) for bitrate scans and video details, and `xdg-open` to open folders.
- On either system, you need permission to read the folders. Moving shows also requires write access to the destination and permission to remove the originals.

## Installation

Open the [latest JAM ShowTier release](https://github.com/JramJAM/ShowTier/releases/latest). Under **Assets**, choose the JAM ShowTier download for your operating system. The source code downloads are for developers.

### Windows

1. Download the **Windows ZIP**. Right-click it in File Explorer and choose **Extract All**.
2. Extract into a new location. Open **ShowTier** and double-click **JAM ShowTier.exe**.

### Linux

1. Install the dependencies with your distribution's software manager. On Ubuntu 26.04, you can use this command.

   ```sh
   sudo apt install dotnet-runtime-10.0 libgtk-3-0t64 libmediainfo0v5 xdg-utils
   ```

2. Download the **Linux tar.gz**. Extract the entire archive into a new location in your home folder.
3. Open the extracted **ShowTier** folder. Run **JAM ShowTier**, or open a terminal in that folder and run `"./JAM ShowTier"`.

Keep the launcher and the lowercase `app` folder together. The offline guide is in `app/README.md`.

**Upgrading on Windows?** Save your preset changes, let moves finish and close the old copy. Extract separately and use the same account on the same computer. Check your presets and **Move history** before scanning again. Earlier built-in themes are no longer bundled. If your old selection is unavailable, the app follows Windows. You can import a compatible JSON theme if you have one.

## Getting Started

For your first scan, try a copy of one show in Staging and three empty destination folders.

1. Create three separate folders for **Gigas**, **High** and **Low**. Choose each with its three-dot button or type the full path.
2. Optionally choose **Staging** for incoming shows. On Windows it's above the preview. On Linux it's in the **Library** pane. Leave it empty to scan just the three libraries. None of these folders can contain another.
3. Give each show its own folder directly inside a library or Staging. Season subfolders are fine. Loose files at the top level are skipped.

   ```text
   Staging
   └── Example Show
       ├── Season 01
       │   ├── Episode 01.mkv
       │   └── Episode 02.mkv
       └── Extras
           └── Trailer.mp4
   ```

4. Under **Sort by**, choose **File size** or **Bitrate**. The two episodes in this example determine the decision. The trailer travels with the show.
5. Choose **Save preset…** to reuse the settings. On Windows, open the three-dot menu beside **Preset** first.
6. Select **Scan library**. Select a show to see the reason for its decision.

## How to Use

### Read the preview

Drag the divider to resize the library pane. Hide or restore it with **«** and **»** on Windows or **Library** on Linux. The examples below use fictional shows and folders.

On Windows, read **Current**, **Destination** and **Note**. In this bitrate scan, **Paper Kite Club** has three episodes in High and three in Low. A tie in Staging leaves the folder there for review.

![Windows bitrate scan showing four moves, two kept shows and one tie](docs/screenshots/organizer.png)

On Linux, read **From**, **To** and **Note**. **Main** counts the episodes used for sorting. Both copies of **Orchid Bay** would move into the same folder, so ShowTier leaves them for review.

![Linux file size scan showing two proposed moves, an empty folder and two duplicate folders](docs/screenshots/linux.png)

| Decision | What happens |
| --- | --- |
| **Move** | ShowTier proposes moving the folder. It starts checked. |
| **Keep** | The show already fits its library. |
| **Review** | The folder stays where it is. Select it to see why. |
| **Manual move** | You chose a destination for this scan. Check the box to include it. |
| **Moved** or **Failed** | The move finished or needs attention. Select the row for details. |

Select **Explain decision** for the individual files. Recognized extras, specials, OVAs, empty videos and disc images do not count in the decision.

### Choose how episodes are measured

File size uses decimal gigabytes (GB). Bitrate uses the whole file size, including audio, and the running time to calculate megabits per second (Mbps).

| Library | Default size per episode | Default bitrate per episode |
| --- | --- | --- |
| Gigas | 4 GB or more | 40 Mbps or more |
| High | 2 GB to under 4 GB | 20 Mbps to under 40 Mbps |
| Low | Under 2 GB | Under 20 Mbps |

A library qualifies when **at least half** the main episodes fall in its range. Six 3 GB episodes and four 1 GB episodes put a show in **High**.

- If two libraries qualify, the current library wins if it qualifies. Otherwise the show needs review.
- If none qualify, the show needs review.
- Edit the limits to change the ranges. Ranges cannot overlap. A shared cutoff goes to the higher tier. Episodes in gaps count toward the total without qualifying for a tier.
- **Parallel Scan** on Windows and **Shows at once** on Linux control how many shows are scanned together. Choose 1 to 5. The default is 4.

### Compare folders and resolve conflicts

- Right-click a row to open the folder. On Linux you can also select **Folder actions**.
- Choose **Compare folders** and a second show to compare coverage and bitrate.
- Use **Merge conflicts** on Windows or **Conflicts** on Linux to see competing moves. Double-click a conflict or select **Preview merge** to compare the videos. The preview never merges or overwrites files.
- To change a **Review** decision, right-click the row. On Windows choose **Override decision** and a destination. On Linux choose **Plan move to** the desired library. The folder must be readable and the destination free. Choose **Restore Review decision** to cancel this override.

### Apply selected moves

**Filters can hide checked moves.** Applying, checking all or clearing checks affects the entire list.

1. Use the result filter and search box to find shows. Press **Esc** in the search box to clear the name. Return to **All results** on Windows or **All shows** on Linux.
2. Select **Clear checks**, then check only the shows you want to move. Try one first.
3. Select the button showing the number of moves. Review the totals for each destination and choose **Yes** to proceed.

**Cancel** stops further work. Completed moves stay in place. Avoid editing the folders while ShowTier is moving them.

Across drives, ShowTier copies and verifies files before removing originals. On Linux, a move can stop if it cannot preserve ownership, permissions, timestamps, hard links, extended attributes or access control lists. Use native Linux storage that supports safe renames. Symbolic links, special files and mounted folders inside a show require review.

### Undo a move

1. Open **Move history** under the same account on the same computer.
2. Select a record. Choose **Undo selected move** for one show or **Undo batch** for eligible moves confirmed together.
3. Confirm the restore and scan again. A show that came from Staging returns there.

### Save and reuse settings

Select a preset to reload its folders, sorting method, limits and scan parallelism. Choose **Save preset…** with the same name to replace it, or enter a new name to keep both. Deleting a preset leaves your shows in place.

ShowTier stores presets, appearance, imported themes, cached durations and history locally. Set up folders separately on each computer. Keep Windows and Linux profiles separate.

### Change the appearance

**Windows** — Open the palette beside the sun or moon. Choose **Add/remove themes** and **Add from JSON** to import themes or collections. Use **Remove selected** to remove imported themes and **Save changes** to keep your edits. The example shows two imported themes.

![Windows Color themes gallery with two imported previews and Midnight Lake selected](docs/screenshots/color-themes.png)

Click a card or use the arrow keys to apply it immediately. **Home** selects **System Default**. Choose **Done** or press **Esc** to close the gallery. The sun or moon switches light and dark mode. Right-click it and choose **Follow Windows** to restore automatic changes.

**Linux** — Open **Themes**. Choose **Import…** to add JSON files, or select a theme and choose **Remove**. Select a theme and choose **Apply** to save. Choose **System Default** to follow GTK. The **Light** or **Dark** button changes only ShowTier.

Both versions accept compatible schema 2 JSON themes or collections with five swatches and named color roles. Duplicate IDs are skipped when importing an existing theme again. Removing a theme leaves the source file alone. Desktop high contrast takes priority.

## Troubleshooting

| Problem | What to try |
| --- | --- |
| The app will not open. | Check the requirements, close any running copy and extract the complete archive again. On Linux, check that the launcher has permission to run. |
| A folder is unavailable. | Check the drive or network share. Choose separate folders without symbolic links or junctions. |
| The preview is empty. | Clear search and filters. Put each show one folder below a selected location, then scan again. |
| Bitrate is unavailable. | On Windows check for `app/MediaInfo.dll`. On Linux install the MediaInfo library. Use **Explain decision** to locate unreadable files or switch to **File size**. |
| A move failed. | Select the row for details. Check permissions, available space and the destination before rescanning. |
| Undo failed or a move was interrupted. | Check both locations. The original name must be free and the moved folder unchanged. Preserve any recovery folders starting with `.__ialo-` until you have verified the contents. |

## Third-party notices

Windows includes MediaInfo and its notices in `app/MediaInfo.License.html`. See the [MediaInfoLib source and dependencies](https://mediaarea.net/download/source/libmediainfo/26.10/libmediainfo_26.10_AllInclusive.7z).

Linux includes the [GtkSharp libraries](https://github.com/GtkSharp/GtkSharp/tree/964cb9c31506adf7c1c68fe8a6ac8c8076237f3a) with `app/GtkSharp.NOTICE` and `app/GtkSharp.LICENSE`.

## License

This software is source-available under the [MIT License with Commons Clause v1.0](LICENSE).
