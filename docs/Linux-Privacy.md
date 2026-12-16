# Video Library Organizer privacy checks on Linux

The Python scanner protects the development checkout. The Windows application continues to use its existing PowerShell checks. Keep the repository private.

## Local profiles

With Python 3.9 or later, the scanner looks for `presets.json` in the `jam-video-library-sorter` and `Intelligent Anime Library Organizer` folders under each of the following locations.

- `XDG_CONFIG_HOME` or its default `~/.config`
- `XDG_DATA_HOME` or its default `~/.local/share`
- `LOCALAPPDATA` when set

A new computer can work without a profile. Any existing profile must be readable and contain valid presets. Repair malformed files privately and retain the original for recovery. Do not copy profiles between computers to satisfy a check.

The scanner reads local preset labels and locations in memory. The default label **Anime Library** is part of the application and is allowed, but its saved locations are protected. Keep all real preset labels and media paths out of source, test data and Git messages. A computer cannot recognize an arbitrary nickname stored only on another device. Check the outgoing changes manually on every machine.

## Verification

Run these commands at the repository root.

```sh
python3 -I -B tests/test_linux_privacy.py -v
python3 -I -B tools/linux_privacy.py --staged
python3 -I -B tools/linux_privacy.py --range HEAD
```

The tests create disposable repositories and use synthetic profiles. The staged check inspects Git's index. The history check scans all reachable commits, their complete file trees, messages and annotated tag contents when a tag object is supplied. Giving a base and tip checks ancestry and still scans the full history of the tip. Shallow history, missing objects, unsupported files, invalid settings and suspected private content stop the check.

Even without settings the checks cover runtime filenames, serialized preset lists, credential patterns, Windows drive and network locations, common Linux home and mount paths, and binary files. The reviewed MediaInfo library is accepted at its current or historical path. Check redistribution terms before approving a replacement. The manual screenshots are accepted only at their reviewed paths with their exact Git object IDs. Inspect new captures for private information before adding approvals. Retain historical approvals and coordinate any scanner change with the shared checksum.

Use the reviewed synchronization workflow in [the project instructions](../AGENTS.md) to publish. Running the scanner alone does not verify the destination or publish anything.
