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

4. Open **Library settings**. Use the button beside each folder field to choose its location. **Staging** is the fourth field.
5. Under **Sort by**, choose **File size** and leave the limits at their defaults. Select **Scan library**.
6. Select the show and choose **Explain decision**. In the example above, the two episodes count toward the decision. The trailer goes with the show if you move it.

To sort an existing collection, choose your three library folders and leave **Staging** blank. When you do use Staging, ShowTier scans all four folders together.

## How to Use

### Read the move preview

Read across a row to see where a show is now and where ShowTier suggests putting it. Look for **Current** and **Destination**. A narrow Linux window shows **From** and **To** instead. Select a row and open **Decision** to see the reason and a chart of the episodes.

![Windows file size preview with four checked moves and Paper Kite Club selected for review](docs/screenshots/organizer.png)

In this example, five of the six episodes of **Apricot Airship** fall in **High**, so ShowTier suggests moving the whole show there from **Gigas**. **Paper Kite Club** splits evenly between High and Low. It stays in Staging for you to decide.

| Decision | What it means |
| --- | --- |
| **Move** | ShowTier has checked this folder for the next move. Clear its box to leave it in place. |
| **Keep** | The show already fits its library. |
| **Review** | The folder stays in place. Open **Decision** or choose **Explain decision** to find out why. |
| **Manual move** | You picked a destination for this scan. ShowTier checks the box automatically. |
| **Moved** or **Failed** | Select the row to see the outcome of a move. |

Drag the divider for more room. Use **Library settings** to hide or reopen the folder pane. The **Decision**, **Compare** and **History** tabs share the review pane. Press **1**, **2** or **3** to switch tabs when you are outside a text field.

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

Select a show, open **Compare** and choose a second folder to compare episodes and bitrates. To inspect the files yourself, right-click a row and choose the option to open the folder. On Linux you can also select a row and use **Folder actions** or the keyboard’s **Menu** key.

If two shows would end up in the same folder, choose **Conflicts**. Select a conflict and choose **Preview merge**. This shows how the files compare without combining folders or overwriting anything.

In this Linux example, both copies of **Orchid Bay** qualify for **Low**. Moving both would put them in the same folder, so ShowTier marks them **Review**. The two checked shows from Staging can still move.

![Linux preview with two Orchid Bay folders marked Duplicate and two checked moves from Staging](docs/screenshots/linux.png)

To move a **Review** folder yourself, first check the reason for the warning. ShowTier needs to be able to read the folder, and the destination name must be free. Choose a library under **Override decision** in the **Decision** pane. You can also use the folder menu.

- **Windows** — Right-click the row, choose **Override decision** and pick a library.
- **Linux** — Select the row, open **Folder actions** and choose **Plan move to** followed by the library name.

This checks the move for the current scan. Choose **Restore Review decision** from the same menu to take it off the list of planned moves.

### Move only the shows you want

**Checked moves still count when a search or filter hides them.** Selecting all moves or clearing checks also affects the entire list.

1. Clear the search box and choose **All folders**.
2. Select **Clear checks**. Check the box beside one show to try a single move.
3. Look for **Apply 1 move**. If the number is larger than you expect, check the list again.
4. Select the button, review the totals for each destination and confirm. Leave the folders alone while the move runs.

When moving between drives, ShowTier copies and verifies the files before removing the originals.

If you select **Cancel**, wait for ShowTier to stop. The status shows how many moves finished, failed or are still pending. Completed moves stay in place. Clear any filters and review the remaining checks before choosing **Apply** again. Each confirmation creates a separate batch in **Move history**.

### Undo a move

1. Open **History** on the same computer under the same account.
2. Select a record. Choose **Undo selected** to return one folder or **Undo batch** for eligible moves you confirmed together.
3. Confirm and scan again. A show that came from Staging returns there.

### Save a library setup

Choose **Save preset…**. On Windows, open the **…** menu beside **Preset** first. Give the setup a name or reuse an existing name to replace it. Selecting a preset restores the folders, sorting method, limits and number of shows scanned together.

**Parallel Scan** on Windows and **Shows at once** on Linux let you scan 1 to 5 shows at a time. The default is 4. Try a lower number if the drive struggles during scans.

Deleting a preset leaves your shows in place. ShowTier keeps presets, themes, cached durations and move history on your computer. Set up Windows and Linux separately.

### Change the colors

Open the **palette** beside the sun or moon. **Color themes** lists **System Default** first, then your themes in alphabetical order. The download includes 13 light and dark pairs. Each card shows a miniature ShowTier move preview with sample folders. System Default follows your desktop. High contrast takes priority over your saved choice.

![ShowTier move previews with Blueberry Dark selected and Banana previewing its light version](docs/screenshots/color-themes.png)

- **Preview a version** by clicking the sun or moon on a card. Only that card changes. In the picture, Banana shows its light version while ShowTier still uses Blueberry Dark.
- **Apply a version** by selecting its card. The check mark and the text at the bottom show the active choice. Other paired cards follow the new light or dark mode. **Done** closes the picker.
- **Switch modes** with the sun or moon on the main toolbar. It shows the current mode. If your theme has a linked partner, the button switches to it. Otherwise it switches to the opposite standard light or dark mode.
- **Follow the desktop again** by right-clicking or Shift-clicking the toolbar sun or moon, or by choosing **System Default**.

With the keyboard, press **Tab** to reach a preview button and **Space** to switch that preview. With a card focused, the arrow keys, **Home** and **End** select and apply cards. **Enter** or **Space** applies the displayed version. **Esc** closes the picker.

### Add, remove or export themes

Open **Color themes** and choose **Add/remove themes**. This list shows the light and dark versions separately.

- **Add themes…** reads a Theme Builder JSON file up to 16 MiB. ShowTier saves new themes in `User Themes.json` in your settings folder. It creates this file on the first successful import. It skips unchanged defaults and IDs already in your personal file.
- **Remove…** asks you to confirm before deleting one version from the file named under it. Removing a built-in version edits `app/assets/JAM Themes.json` in that copy of ShowTier. Removing the active one restores System Default. A remaining version has a fixed mode label until you add its partner again.
- **Export…** beside a version saves that version alone or, for a linked pair, both versions together or separately. For separate files, choose a folder. Import both files to restore the link.
- **Export collection…** saves all your versions in one file. Pick new filenames to protect existing files.

ShowTier reads both files when it starts and whenever you reopen **Color themes**. Two themes can share a name. If their IDs match, even with different capitalization, your personal version takes priority. Remove that version to reveal the installed one again.

To restore all the built-in themes, copy `app/assets/JAM Themes.json` from a fresh download into the same location in your installation. This replaces any changes you made to the installed collection. Your personal themes stay separate.

## System Requirements

You need permission to read the folders you scan. To move a show, you also need permission to write to the destination and remove the original.

- **Windows** — 64-bit Windows 11 with .NET Framework 4.8 or 4.8.1. MediaInfo is included.
- **Linux** — An x86-64 desktop with GTK 3.24, .NET 10 Runtime, glibc 2.28 or later, Linux kernel 5.8 or later and a mounted `/proc`. Use case-sensitive storage with UTF-8 filenames. Install MediaInfo (`libmediainfo.so.0`) for bitrate scans and video details, and `xdg-open` to open folders.

## Installation

Open the [latest JAM ShowTier release](https://github.com/JramJAM/ShowTier/releases/latest). Under **Assets**, choose the download for your system. Skip the source code archives.

### Windows

1. Download the **JAM.ShowTier-Windows** file ending in **.zip**.
2. Right-click the ZIP in File Explorer, choose **Extract All** and select a new location.
3. Open the extracted **ShowTier** folder and double-click **JAM ShowTier.exe**.

### Linux

1. Download the **JAM.ShowTier-Linux** file ending in **.tar.gz**.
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

Each new copy uses the defaults that came with it. Updated defaults can change colors and names, add or remove themes, and bring back built-in themes you deleted. Export any edited defaults you want to keep before switching copies.

Your personal `User Themes.json` stays in your settings folder. ShowTier leaves older libraries such as `color-themes-v1.local.json` and `themes.local.json` untouched and ignores them. To recover older themes, choose **Add themes…** and select a compatible file. You can find your settings in `%LOCALAPPDATA%\Intelligent Anime Library Organizer` on Windows or, by default, `~/.config/jam-video-library-sorter` on Linux.

## Troubleshooting

### ShowTier won’t open

Close any running copy and check the [system requirements](#system-requirements). Extract the entire download again if the **app** folder is missing. On Linux, run the launcher from a terminal to see any error. If it lost permission to run, use `chmod +x "JAM ShowTier"` in the extracted folder.

### My color themes are missing

If a file is missing or damaged, ShowTier still reads the other file. You can import personal themes even without the installed collection. If your selected theme is unavailable, ShowTier follows System Default. You can still switch between light and dark.

Back up a damaged file before repairing it. For missing defaults, restore `app/assets/JAM Themes.json` from the download. Reopen **Color themes** to see the changes. If removal fails, check that you can edit the file and its folder. If another window changed the file, reopen the picker before trying again.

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
