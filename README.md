# JAM ShowTier

## Overview

JAM ShowTier helps you organize TV shows into three libraries by episode size or bitrate. You can sort shows you already have or use **Staging** as an inbox for new ones.

**Scanning only creates a preview.** You choose which moves to confirm. Each move takes the whole show folder, including seasons, subtitles, artwork and extras.

New here? [Check the requirements](#system-requirements) and [install ShowTier](#installation) first. The screenshots use fictional shows and folders.

## Getting Started

Try your first scan with a copy of one show. You can see where it would go before moving anything.

1. Open **JAM ShowTier.exe** on Windows or run `"./JAM ShowTier"` in the extracted **ShowTier** folder on Linux.
2. Create four empty folders side by side. Use **Gigas**, **High** and **Low** for your libraries and **Staging** for incoming shows. Keep each folder outside the other three.
3. Copy a show folder into **Staging**. Put each show directly inside its library or Staging. Season folders can go inside the show. ShowTier skips loose files at the top level.

   ```text
   Staging
   └── Example Show
       ├── Season 01
       │   ├── Episode 01.mkv
       │   └── Episode 02.mkv
       └── Extras
           └── Trailer.mp4
   ```

4. Use the **…** button beside each folder field to choose its location. On Windows, look above **Move preview** for **Staging**. On Linux, open **Library** to find all four fields.
5. Under **Sort by**, choose **File size** and leave the limits at their defaults. Select **Scan library**.
6. Select the show and choose **Explain decision**. In the example above, the two episodes count toward the decision. The trailer goes with the show if you move it.

To sort an existing collection, choose your three library folders and leave **Staging** blank. When you do use Staging, ShowTier scans all four folders together.

## How to Use

### Read the move preview

Read across a row to see where a show is now and where ShowTier suggests putting it. Look for **Current** and **Destination** on Windows or **From** and **To** on Linux. Select the row for a longer explanation below the list.

![Windows bitrate preview with four checked moves and Paper Kite Club selected for review](docs/screenshots/organizer.png)

In this example, five of the six episodes of **Apricot Airship** fall in **High**, so ShowTier suggests moving the whole show there from **Gigas**. **Paper Kite Club** splits evenly between High and Low. It stays in Staging for you to decide.

| Decision | What it means |
| --- | --- |
| **Move** | ShowTier has checked this folder for the next move. Clear its box to leave it in place. |
| **Keep** | The show already fits its library. |
| **Review** | The folder stays in place. Read **Note** or choose **Explain decision** to find out why. |
| **Manual move** | You picked a destination for this scan. ShowTier checks the box automatically. |
| **Moved** or **Failed** | Select the row to see the outcome of a move. |

Drag the divider for more room. Hide or reopen the folder pane with **«** or **»** on Windows or **Library** on Linux.

### Choose how to sort episodes

Use **File size** to group episodes by how much space each one takes. Use **Bitrate** to account for running time. ShowTier calculates the average megabits per second (Mbps) from the entire file, including audio.

| Library | Default file size per episode | Default bitrate per episode |
| --- | --- | --- |
| Gigas | 4 GB or more | 40 Mbps or more |
| High | 2 GB to under 4 GB | 20 Mbps to under 40 Mbps |
| Low | Under 2 GB | Under 20 Mbps |

ShowTier counts how many main episodes fall in each range. It skips recognized extras, specials, OVAs, empty videos and disc images. A library qualifies when **at least half** the main episodes fit.

- If two libraries qualify, the show stays in its current library if that’s one of them. Otherwise you’ll see **Review**.
- If none qualify, you’ll also see **Review**. For example, a show with one episode in each range has no winner.
- To change the ranges, edit the limits beside the library names and scan again. Ranges can’t overlap. A shared cutoff goes to the higher library, so exactly 4 GB counts as Gigas by default. Episodes in gaps still count toward the total.

### Compare copies and choose a destination

Choose **Compare folders** and select a second show to compare episodes and bitrates. To inspect the files yourself, right-click a row and choose the option to open the folder. On Linux you can also select a row and use **Folder actions** or the keyboard’s **Menu** key.

If two shows would end up in the same folder, choose **Merge conflicts** on Windows or **Conflicts** on Linux. Select a conflict and choose **Preview merge**. This shows how the files compare without combining folders or overwriting anything.

In this Linux example, both copies of **Orchid Bay** qualify for **Low**. Moving both would put them in the same folder, so ShowTier marks them **Review**. The two checked shows from Staging can still move.

![Linux preview with two Orchid Bay folders marked Duplicate and two checked moves from Staging](docs/screenshots/linux.png)

To move a **Review** folder yourself, first check the reason for the warning. ShowTier needs to be able to read the folder, and the destination name must be free.

- **Windows** — Right-click the row, choose **Override decision** and pick a library.
- **Linux** — Select the row, open **Folder actions** and choose **Plan move to** followed by the library name.

This checks the move for the current scan. Choose **Restore Review decision** from the same menu to take it off the list of planned moves.

### Move only the shows you want

**Checked moves still count when a search or filter hides them.** Selecting all moves or clearing checks also affects the entire list.

1. Clear the search box and choose **All results** on Windows or **All shows** on Linux.
2. Select **Clear checks**. Check the box beside one show to try a single move.
3. Look for **Apply 1 move**. If the number is larger than you expect, check the list again.
4. Select the button, review the totals for each destination and confirm. Leave the folders alone while the move runs.

When moving between drives, ShowTier copies and verifies the files before removing the originals.

If you select **Cancel**, wait for ShowTier to stop. The status shows how many moves finished, failed or are still pending. Completed moves stay in place. Clear any filters and review the remaining checks before choosing **Apply** again. Each confirmation creates a separate batch in **Move history**.

### Undo a move

1. Open **Move history** on the same computer under the same account.
2. Select a record. Choose **Undo selected move** to return one folder or **Undo batch** for eligible moves you confirmed together.
3. Confirm and scan again. A show that came from Staging returns there.

### Save a library setup

Choose **Save preset…**. On Windows, open the **…** menu beside **Preset** first. Give the setup a name or reuse an existing name to replace it. Selecting a preset restores the folders, sorting method, limits and number of shows scanned together.

**Parallel Scan** on Windows and **Shows at once** on Linux let you scan 1 to 5 shows at a time. The default is 4. Try a lower number if the drive struggles during scans.

Deleting a preset leaves your shows in place. ShowTier keeps presets, themes, cached durations and move history on your computer. Set up Windows and Linux separately.

### Change the colors

On Windows, select the **sun or moon** to switch between light and dark. Right-click it and choose **Follow Windows** to follow the desktop again.

Open the **palette** to choose a color theme. The example shows two imported themes with **Midnight Lake** active.

![Windows Color themes gallery with Midnight Lake selected and Harbor Mist beside it](docs/screenshots/color-themes.png)

- **Windows** — Choose **Add/remove themes** → **Add from JSON…** to import a theme or collection. Use **Remove selected** to remove one. Choose **Save changes**, then click a card or use the arrow keys to apply it. Select **Done** to close the gallery.
- **Linux** — Use **Light** or **Dark** to change ShowTier’s appearance. Open **Themes** to choose a theme, **Import…** to add one or **Remove** to take one off the list. Select **Apply** to save.

Choose **System Default** to follow your desktop. High contrast takes priority. Both versions accept compatible schema 2 JSON themes and collections. Removing a theme leaves the original file alone.

## System Requirements

You need permission to read the folders you scan. To move a show, you also need permission to write to the destination and remove the original.

- **Windows** — 64-bit Windows 11 with .NET Framework 4.8 or 4.8.1. MediaInfo is included.
- **Linux** — An x86-64 desktop with GTK 3.24, .NET 10 Runtime, glibc 2.28 or later, Linux kernel 5.8 or later and a mounted `/proc`. Use case-sensitive storage with UTF-8 filenames. Install MediaInfo (`libmediainfo.so.0`) for bitrate scans and video details, and `xdg-open` to open folders.

## Installation

Open the [latest JAM ShowTier release](https://github.com/JramJAM/ShowTier/releases/latest). Under **Assets**, choose the download for your system. Skip the source code archives.

### Windows

1. Download the **JAM ShowTier Windows ZIP**.
2. Right-click the ZIP in File Explorer, choose **Extract All** and select a new location.
3. Open the extracted **ShowTier** folder and double-click **JAM ShowTier.exe**.

### Linux

1. Download the **JAM ShowTier Linux TAR.GZ**.
2. Install any missing packages. On Ubuntu 26.04, run the following command in a terminal.

   ```sh
   sudo apt install dotnet-runtime-10.0 libgtk-3-0t64 libmediainfo0v5 xdg-utils
   ```

3. Extract the entire archive into your home folder. Open a terminal in the extracted **ShowTier** folder and run the launcher as your regular user.

   ```sh
   "./JAM ShowTier"
   ```

On either system, keep the launcher beside the lowercase **app** folder. The included manual is at `app/README.md`. Once ShowTier opens, follow [Getting Started](#getting-started).

### Upgrade ShowTier

1. Let any moves finish, save your preset and close the old copy.
2. Extract the new download into a separate folder. Open it on the same computer under the same account.
3. Check your presets and **Move history** before scanning again. Keep the old copy until you’ve checked the new one.

If you used an older built-in Windows theme that’s no longer available, ShowTier follows Windows. You can import a compatible theme from **Color themes**.

## Troubleshooting

### ShowTier won’t open

Close any running copy and check the [system requirements](#system-requirements). Extract the entire download again if the **app** folder is missing. On Linux, run the launcher from a terminal to see any error. If it lost permission to run, use `chmod +x "JAM ShowTier"` in the extracted folder.

### A show is missing or the preview is empty

Clear the search and filters. Check that the drive or network share is available and that each show is in its own folder directly inside a selected location. Keep library folders separate and avoid symbolic links and junctions. Scan again.

### A bitrate scan says the duration is unavailable

Choose **Explain decision** to find the affected episode. One unreadable duration can put the entire show in **Review**. On Windows, check for `app/MediaInfo.dll`. On Linux, install `libmediainfo.so.0`. You can also switch to **File size** and scan again.

### A move failed or won’t undo

Select the row for details. Check free space, permissions and both folder locations. Undo needs the original name to be free and the moved folder to be unchanged.

On Linux, links, special files and mounted folders inside a show can prevent a move. Some network shares and Windows-mounted drives can’t safely rename folders or preserve permissions and timestamps. Try native Linux storage.

If a move was interrupted, reopen **Move history** and check both locations. Keep any recovery folders beginning with `.__ialo-` until you’ve verified the contents.

---

Windows includes MediaInfo and its notices in `app/MediaInfo.License.html`. See the [MediaInfoLib source and dependencies](https://mediaarea.net/download/source/libmediainfo/26.10/libmediainfo_26.10_AllInclusive.7z).

Linux includes the [GtkSharp libraries](https://github.com/GtkSharp/GtkSharp/tree/964cb9c31506adf7c1c68fe8a6ac8c8076237f3a) with `app/GtkSharp.NOTICE` and `app/GtkSharp.LICENSE`.

This software is source-available under the [MIT License with Commons Clause v1.0](LICENSE).
