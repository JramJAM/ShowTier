# Developing JAM ShowTier on Linux

Linux uses GTK 3 through GtkSharp and the .NET 10 runtime. The Windows WPF and Linux GTK interfaces compile the same C# organizer, threshold editor, filters, episode matching, duplicate comparisons, metadata cache, theme definitions and history code. The two platforms build from one checkout. Keep edits to common behavior in the shared files and add cases to `tests/CoreTests.cs`.

## Prerequisites

Use a 64-bit x86 Linux desktop with glibc 2.28 or later, kernel 5.8 or later, a mounted proc filesystem and GTK 3.24. Use a desktop session with Wayland or X11. WSL 2 with WSLg works for development. Run as a regular user. Windows users should keep Git and synchronization in their Windows checkout and run the build and tests from its directory in Ubuntu.

On Ubuntu 26.04, install the build and test dependencies with the following command.

```sh
sudo apt-get install dotnet-sdk-10.0 libgtk-3-0t64 libmediainfo0v5 xdg-utils python3
```

The runtime needs .NET 10, GTK 3 and its usual desktop libraries. The system `libmediainfo.so.0` provides bitrate and video information. File size sorting works without it. The folder action uses `xdg-open`. No Windows DLL is used on Linux.

## Build and run

Run from the repository root. The initial restore downloads the GtkSharp packages in `src/linux/packages.lock.json` from NuGet. The built app needs no network access for local media.

```sh
bash tools/build-linux.sh
"./dist/linux/ShowTier/JAM ShowTier"
```

Keep the launcher beside its lowercase `app/` folder and copy the complete folder when relocating a build. The builder refuses to replace an existing output. Pass a different output directory as its final argument for another build.

The Linux interface uses the desktop GTK theme by default. Open **Color themes** for the paired picker and **Add/remove themes** for imports, removals and exports. The toolbar sun or moon switches partners or applies a local GTK variant. Right-click or Shift-click it to restore **System Default**. Desktop high contrast takes priority. Resize the library pane with the splitter or hide it with **Library settings**. Folder fields accept absolute local paths. Staging is optional.

Use **Scan library** for the preview. Select a row for its reason. **Explain decision** shows each episode. **Compare folders** compares coverage and bitrate. For a merge conflict, **Preview merge** compares the actual files without changing them. **Folder actions** can open the selected folder or propose a destination for a Review row. A manual decision lasts for one scan. A scan or a filter never moves files.

Review the checkboxes before applying moves. Checking all moves includes hidden rows. The confirmation lists the total for each destination. Use **Move history** to restore a single move or an eligible batch. After undo, scan again.

## Data and safety

The Linux profile is `$XDG_CONFIG_HOME/jam-video-library-sorter`, defaulting to `~/.config/jam-video-library-sorter`. It contains the presets, appearance, imported themes, duration cache and Move History. A lock protects the active profile. Keep it private. The launcher uses a restrictive umask. Windows continues to use its original application data directory. Never share a profile between the two platforms. See the [privacy checks](Linux-Privacy.md).

Use separate library roots and UTF-8 filenames on a case-sensitive filesystem. Linux uses `statx` mount IDs and `renameat2` with no replacement. Linked entries, special files and nested mounts require review. A filesystem without the required operations may reject a scan or move. Avoid concurrent writers and untrusted writable library trees.

For a cross-volume move, ShowTier copies into a temporary directory, verifies file contents, Unix permissions and modification times, then checks the snapshot again. It refuses to discard hard links, extended attributes or ACLs, or to change ownership and special permissions. Some network and Windows-mounted filesystems cannot meet these requirements. Use native Linux filesystems for the move tests. If interrupted, inspect both locations and any folders beginning with `.__ialo-`. Preserve recovery folders until the contents and history have been verified.

## Test and package

```sh
bash tests/test-linux.sh
python3 -I -B tests/test_linux_privacy.py -v
bash tools/build-linux.sh --package
```

To verify native Wayland, run `env -u DISPLAY GDK_BACKEND=wayland bash tests/test-linux.sh` in a Wayland session.
The GTK checks print the mapped window's display type and require `GdkWaylandDisplay` in this mode.
For X11 coverage run `GDK_BACKEND=x11 bash tests/test-linux.sh` under X11 or XWayland.
The tests exercise GTK signals. Check right-click placement, the keyboard menu key and window positioning
manually on the target compositor.

The first command runs the same core tests as Windows, including a cross-volume fixture using `/dev/shm` when available. It opens GTK windows in an isolated profile, checks preview and undo, tests a temporary archive, then launches the relocated app twice. The GTK checks use widget signals and generated data. For a core-only check use `dotnet run --project tests/CoreTests.csproj -c Release`. The privacy tests need Git and the historical public source object for full coverage.

The packaging command writes a local tar.gz under `dist/packages/`. It uses GNU tar, gzip, coreutils and the GNU Library General Public License version 2 text from `/usr/share/common-licenses/LGPL-2`. On other distributions set `LGPL2_FILE` to the equivalent license text. Both build modes use the same explicit support files. The bundled README covers both desktops and links to the screenshots under `app/docs/screenshots/`.

GtkSharp and its related managed libraries remain separate, replaceable assemblies. See [the upstream project](https://github.com/GtkSharp/GtkSharp) and [the notice](../src/linux/GtkSharp.NOTICE). Before distributing binaries, verify and provide the matching library sources and build instructions alongside the ShowTier source, review the exact package for privacy and complete the release checks. The Windows ZIP scanner is specific to the Windows package.
