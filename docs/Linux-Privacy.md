# JAM ShowTier privacy checks on Linux

The Python scanner checks Git changes in the Linux development checkout. Windows uses separate PowerShell hooks. Treat all personal data as private, including when working in a private repository.

## Local profiles

With Python 3.9 or later, the scanner checks the `jam-video-library-sorter` and `Intelligent Anime Library Organizer` folders under each of the following locations.

- `XDG_CONFIG_HOME` or its default `~/.config`
- `XDG_DATA_HOME` or its default `~/.local/share`
- `LOCALAPPDATA` when set

The scanner reads the following local files in memory. It does not print their contents.

- `presets.json` supplies custom labels, library paths and the optional fourth staging path. The built-in label **Anime Library** is public. Its saved paths stay private.
- `MoveHistory/*.json` supplies show titles, source and destination folders and their parent directories, record and batch IDs, timestamps, fingerprints and notes.
- `episode-durations-v1.json` supplies path prefixes from cached episodes. This can catch former library and staging locations even after a preset changes. A shared prefix can flag other folders on the same storage volume.

A new computer can work without these files. Unreadable or malformed profile data can block a check. Keep the original files for recovery and repair them privately. Never copy profiles between computers to satisfy a check.

## What to review yourself

Check outgoing files, paths and messages manually on every computer. A machine cannot recognize an arbitrary title, nickname or unusual path known only on another device. Unsaved folders and values removed from all local records may also be unknown. The scanner handles differences in case, slashes and common JSON escapes. Transformed data, partial values and alternate timestamp displays can escape detection.

Single-word show titles match whole words. If a title doubles as a word in a fixed, reviewed revision of the public organizer code, the scanner checks for disclosure in file contents using context such as a separate line, a quoted title, a labeled value or a path. Ordinary prose may pass. Built-in quoted status and error strings may also appear in source. Commit messages and Git filenames get stricter checks. Review every warning privately and keep the hooks enabled.

## Verification

Run these commands at the repository root.

```sh
python3 -I -B tests/test_linux_privacy.py -v
python3 -I -B tools/linux_privacy.py --staged
python3 -I -B tools/linux_privacy.py --range HEAD
```

The tests create disposable repositories and use synthetic profiles. The staged check inspects Git's index. The history check scans all reachable commits, their complete file trees, messages and annotated tag contents when a tag object is supplied. Giving a base and tip checks ancestry and still scans the full history of the tip. Shallow history, missing objects, unsupported files, invalid settings and suspected private content stop the check.

Even without settings the checks cover runtime filenames and Move History directories, recognizable serialized presets, move and cache records, credential patterns, Windows drive and network locations, common Linux home and mount paths, archive extensions and binary files.

The reviewed MediaInfo library is accepted at its current or historical path. Check redistribution terms before approving a replacement. The scanners pin the public Theme Builder collection to its exact Git object and path. Only the reviewed display names and descriptions in that object are treated as public vocabulary. The manual screenshots are accepted only at their reviewed paths with their exact Git object IDs. Inspect new captures for private information before adding approvals. Retain historical approvals and coordinate any scanner change with the scanner checksum in AGENTS.md and renew local approval.

Use the reviewed synchronization workflow in [the project instructions](../AGENTS.md) to publish. Running the scanner alone does not verify the destination or publish anything.
