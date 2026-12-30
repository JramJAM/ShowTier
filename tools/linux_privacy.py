"""Check the Organizer's staged tree, messages and reachable Git history on Linux."""
import argparse
from datetime import datetime, timezone
import json
import os
from pathlib import Path
import re
import subprocess
import sys
from uuid import UUID

GIT = ["git", "--no-replace-objects"]
APP = "Intelligent Anime Library Organizer"
VENDOR = b"8d999343dd13cbec73f3fcbc3062d4aac723c5d8"
# Keep approved blob/path pairs for every reachable revision.
CATALOG = b"a3e56837eafca7adc385a0f15fba795693cfe481"
SCREENSHOTS = {
    b"8ffda409c7e09e3c74ead4bb40f32ee377cf9a7f": "docs/screenshots/organizer.png",
    b"ab82d1f41b33e56372a97c84b102b23f44c52c4a": "docs/screenshots/color-themes.png",
    b"bce9e1e64eeea2d0a7253b614f7ab3adb626a80b": "docs/screenshots/color-themes.png",
    b"7e90ea6d05e86073ec2dcd9be0772e3e94a0adcf": "docs/screenshots/linux.png",
    b"e352f4d40b1e58e04a4370fd2f0eabefa90d4163": "docs/screenshots/linux.png",
    b"72e0bbf99fcaadd90d563d1b19fd61750d0c56e4": "docs/screenshots/color-themes.png",
    b"2eca2b5dc9a3dbe2389b33197337f2d5b64ca174": "docs/screenshots/linux.png",
    b"298ce84c5a0c037d20e9f0ba71dc97be1a5f8abe": "docs/screenshots/organizer.png",
    b"9bf0603779eeb386b1bec0b500f0c28ee9506761": "docs/screenshots/color-themes.png",
    b"071b83dbfe8cb2c870a292f0de00ef74f0bf9ac4": "docs/screenshots/organizer.png",
    b"7adcf272a9db18c4325e2f9d8abd5eb19d0d5039": "docs/screenshots/organizer.png",
    b"acde0221836ffe5ceda902309af48ed9602dfd52": "docs/screenshots/organizer.png",
    b"e4fadf49b90b0bf397cbbeb4b6113c94e2e8f64c": "docs/screenshots/color-themes.png",
}
PRIVATE_FILE = re.compile(
    r"presets\.json|appearance\.json|episode-durations-v1\.json|MoveHistory|"
    r"Intelligent Anime Library Organizer|jam-video-library-sorter|"
    r"(?:Video|Intelligent Anime) Library Organizer\.exe|"
    r"\.env(?:\.(?!example$).*)?|\.git-credentials|\.ssh|hosts\.yml|"
    r".*\.(?:tmp|log|bak|local\.json|sqlite3?(?:-wal|-shm)?|db|pfx|p12|key|pem|exe|pyc|"
    r"zip|7z|rar|tar|tgz|tbz2?|txz|gz|bz2|xz|zst|cab|iso|jar)",
    re.I,
)
SENSITIVE = re.compile(
    r"gh[pousr]_[a-z0-9]{20,}|github_pat_[a-z0-9_]{20,}|"
    r"-----BEGIN (?:[A-Z0-9]+ )*PRIVATE KEY-----|https?://[^/\s@]+@|"
    r'["\x27](?:Presets|Paths)["\x27]\s*:\s*\[|(?<!\w)[a-z]:[\\/]+[\w .-]|'
    r"[\\]{2,}[\w.-]+[\\]+[\w.$-]+|"
    r"(?<![\w:/])/(?:home|mnt|media|run/media|Users|srv|Volumes)/[^/\s]",
    re.I,
)
RECORD_KEY = re.compile(
    r'["\x27](StartedUtc|Original|Destination|LastUsed|Batch|Id|Fingerprint|Show|State|Note)["\x27]\s*:', re.I)
UNICODE_ESCAPES = re.compile(r"(?:\\u[0-9a-fA-F]{4})+")
PUBLIC_ORGANIZER = "c6a8b0ce3730aa3e0c17a48f347da0bd6ab92e50"
PUBLIC_NOTES = {"Canceled.", "Verified the folder location after an interrupted operation."}
LABELED_TITLE = re.compile(r"(?:show|title|name|series|anime)\b[\"']?\s*[:=]\s*$")


def require(ok):
    if not ok:
        raise ValueError()


def git(*args):
    return subprocess.check_output(GIT + list(args), stdin=subprocess.DEVNULL,
                                   stderr=subprocess.DEVNULL).strip()


def normalized(text):
    return re.sub(r"[\\/]+", "/", text).casefold()


def profile_directories():
    home = Path.home()
    locations = [Path(os.environ.get("XDG_CONFIG_HOME") or home / ".config"),
                 Path(os.environ.get("XDG_DATA_HOME") or home / ".local" / "share")]
    if os.environ.get("LOCALAPPDATA"):
        locations.append(Path(os.environ["LOCALAPPDATA"]))
    for base in locations:
        require(base.is_absolute())
        for folder in (APP, "jam-video-library-sorter"):
            directory = base / folder
            require(not directory.is_symlink())
            yield directory


def read_json(path):
    def unique_keys(pairs):
        obj = dict(pairs)
        require(len(obj) == len(pairs))
        return obj

    require(not path.is_symlink() and path.is_file())
    return json.loads(path.read_bytes(), object_pairs_hook=unique_keys)


def required_string(value):
    require(isinstance(value, str) and value.strip())
    return value.strip()


def read_presets(settings, values):
    presets = settings["Presets"]
    require(isinstance(presets, list))
    selected = settings.get("Selected")
    if selected is not None:
        require(isinstance(selected, str))
        if selected.strip() and selected.strip().casefold() != "anime library":
            values.add(normalized(selected.strip()))
    for preset in presets:
        name, paths = required_string(preset["Name"]), preset["Paths"]
        require(isinstance(paths, list) and len(paths) in (3, 4))
        if name.casefold() != "anime library":
            values.add(normalized(name))
        for path_value in paths:
            require(isinstance(path_value, str))
            location = normalized(path_value.strip())
            if not re.fullmatch(r"[a-z]:/", location):
                location = location.rstrip("/")
            if location:
                values.add(location)


def read_timestamp(stamp, values):
    # DataContractJsonSerializer stores milliseconds since the Unix epoch.
    match = re.fullmatch(r"/Date\((-?\d+)(?:[+-]\d{4})?\)/", stamp)
    if match:
        milliseconds = int(match.group(1))
        when = datetime.fromtimestamp(milliseconds / 1000, timezone.utc)
    else:
        when = datetime.fromisoformat(stamp.replace("Z", "+00:00"))
        if when.tzinfo is None:
            when = when.replace(tzinfo=timezone.utc)
        milliseconds = round(when.timestamp() * 1000)
    values.add(normalized(stamp))
    if len(str(milliseconds)) >= 10:
        values.add(str(milliseconds))
    for dt in (when, when.astimezone(timezone.utc), when.astimezone()):
        # Common Windows short-date and short-time display forms. Custom
        # Windows regional formats are only available to the Windows hook.
        values.add(dt.strftime("%m/%d/%Y %H:%M"))
        values.add(dt.strftime("%d/%m/%Y %H:%M"))
        hour = dt.hour % 12 or 12
        period = "am" if dt.hour < 12 else "pm"
        values.add(f"{dt.month}/{dt.day}/{dt.year} {hour}:{dt.minute:02d} {period}")
        for separator in ("T", " "):
            values.add(dt.replace(tzinfo=None).isoformat(separator, "seconds").casefold())


def read_move(record, values, words, notes):
    show = normalized(required_string(record["Show"]))
    # Don't match a one-word title inside an unrelated identifier.
    (words if re.fullmatch(r"\w+", show) else values).add(show)
    for key in ("Original", "Destination"):
        folder = normalized(required_string(record[key])).rstrip("/")
        root, _, leaf = folder.rpartition("/")
        require(root and leaf == show)
        values.add(root + "/" if re.fullmatch("[a-z]:", root) else root)
    for key in ("Id", "Batch"):
        identifier = required_string(record[key]).casefold()
        values.add(identifier)
        if re.fullmatch(r"[a-f0-9]{32}", identifier):
            values.add(str(UUID(identifier)))
    values.add(normalized(required_string(record["Fingerprint"])))
    read_timestamp(required_string(record["StartedUtc"]), values)
    note = record.get("Note")
    if note is not None:
        require(isinstance(note, str))
        if note.strip():
            notes.add(note.strip())


def read_cache(entries, values):
    require(isinstance(entries, list))
    for entry in entries:
        raw = required_string(entry["Path"])
        location = normalized(raw)
        # Episodes may be several subdirectories below the show. Retain the
        # common prefix above them, without indexing every file in a large cache.
        parts = location.lstrip("/").split("/", 2)
        require(len(parts) == 3 and all(parts))
        prefix = "/" if location.startswith("/") else ""
        values.add(prefix + "/".join(parts[:2]))
        if raw.startswith("/") and not raw.startswith("//") and len(parts[0]) >= 4 and parts[0] not in {
                "home", "mnt", "media", "run", "srv", "volumes", "users", "var", "tmp", "opt", "usr"}:
            # A custom root can be directly under the filesystem root.
            values.add("/" + parts[0])


class LocalValues:
    def __init__(self, presets, records, words, notes):
        self.presets = presets
        self.records = records
        self.words = words
        self.notes = {normalized(note) for note in notes}
        self.common_words = set()
        self.public_notes = set()
        if not (words or notes):
            return
        # A title can be an ordinary word already in the public code. Only
        # use the exact reviewed blob, never a mutable file or a new commit.
        try:
            source = git("cat-file", "blob", PUBLIC_ORGANIZER).decode()
        except subprocess.CalledProcessError:
            source = ""
        self.common_words = words.intersection(re.findall(r"\w+", source.casefold()))
        messages = set(re.findall(r'throw new \w+Exception\("([^"]+)"\);', source))
        self.public_notes = {normalized(note) for note in notes & (PUBLIC_NOTES | messages)}

    def check(self, text, strict):
        if not (self.presets or self.records or self.words or self.notes):
            return
        clean = normalized(text)
        require(not any(value in clean for value in self.presets))
        require(not any(value in clean for value in self.records))
        for note in self.notes:
            if note in clean:
                require(not strict and note in self.public_notes)
                require(note not in clean.replace('"' + note + '"', ''))
        if self.words:
            for match in re.finditer(r"\w+", clean):
                if match[0] not in self.words:
                    continue
                require(not strict and match[0] in self.common_words)
                line_start = clean.rfind("\n", 0, match.start()) + 1
                before = clean[line_start:match.start()].rstrip()
                after = clean[match.end():match.end() + 1]
                require(not ((before.endswith(('"', "'", "`")) and after in ('"', "'", "`"))
                             or before.endswith("/")
                             or LABELED_TITLE.search(before)
                             or (not before and not clean[match.end():].split("\n", 1)[0].strip())))


def local_values():
    presets, records, words, notes = set(), set(), set(), set()
    for folder in profile_directories():
        try:
            files = list(folder.iterdir())
        except FileNotFoundError:
            continue
        for path in files:
            name = path.name.casefold()
            if name == "presets.json":
                read_presets(read_json(path), presets)
            elif name == "episode-durations-v1.json":
                read_cache(read_json(path), records)
            elif name == "movehistory":
                require(not path.is_symlink() and path.is_dir())
                for item in path.iterdir():
                    if item.suffix.casefold() == ".json":
                        read_move(read_json(item), records, words, notes)
    return LocalValues(presets, records, words, notes)


def check_text(text, values, strict):
    require("\x00" not in text and not SENSITIVE.search(text))
    keys = {key.casefold() for key in RECORD_KEY.findall(text)}
    require(keys.isdisjoint({"startedutc", "fingerprint", "lastused"}))
    require(not {"original", "destination"} <= keys)
    require(keys.isdisjoint({"batch", "original", "destination"})
            or keys.isdisjoint({"id", "show", "state", "note"}))
    values.check(text, strict)


def check_escaped_text(text, values, strict=True):
    check_text(text, values, strict)
    # Check both spellings. A literal backslash in a path may also start a
    # JSON escape, and supplementary Unicode characters use surrogate pairs.
    if "\\" in text:
        decoded = UNICODE_ESCAPES.sub(lambda m: json.loads('"' + m[0] + '"'), text)
        decoded = re.sub(r'\\+(["/])', r'\1', decoded)
        if decoded != text:
            check_text(decoded, values, strict)


def check_vendor(data, values):
    # Only an exact reviewed binary is exempt from generic path
    # checks. Search installed preset values in narrow and wide strings.
    if values:
        for encoding, start in (("utf-8", 0), ("utf-16-le", 0), ("utf-16-le", 1),
                                ("utf-16-be", 0), ("utf-16-be", 1)):
            text = normalized(data[start:].decode(encoding, errors="replace"))
            require(not any(value in text for value in values))


def check_names(tree, values):
    entries = git("ls-tree", "-rzt", "--full-tree", tree)
    for item in entries.split(b"\0"):
        if not item:
            continue
        header, name = item.split(b"\t", 1)
        mode, _, oid = header.split()
        require(mode in (b"040000", b"100644", b"100755"))
        path = name.decode()
        check_escaped_text(path, values)
        require(not PRIVATE_FILE.fullmatch(path.rsplit("/", 1)[-1]))
        if oid == CATALOG or path.casefold() == "assets/jam themes.json":
            require(oid == CATALOG and path == "assets/JAM Themes.json")
        if oid in SCREENSHOTS or path in SCREENSHOTS.values():
            require(SCREENSHOTS.get(oid) == path)
        if oid == VENDOR:
            require(path in ("MediaInfo.dll", "data/MediaInfo.dll", "assets/MediaInfo.dll"))


def check_history(tip, values):
    # Do not exclude the base. Even a file deleted before the tip is checked.
    require(git("rev-parse", "--is-shallow-repository") == b"false")
    grafts = Path(os.environ.get("GIT_GRAFT_FILE") or
                  os.fsdecode(git("rev-parse", "--git-path", "info/grafts")))
    require(not grafts.exists() or not grafts.read_bytes().strip())
    ids = git("rev-list", "--objects", "--no-object-names", tip).splitlines()
    require(ids)
    trees = set()
    with subprocess.Popen(GIT + ["cat-file", "--batch"], stdin=subprocess.PIPE,
                          stdout=subprocess.PIPE, stderr=subprocess.DEVNULL) as proc:
        for oid in ids:
            proc.stdin.write(oid + b"\n")
            proc.stdin.flush()
            obj, kind, size = proc.stdout.readline().split()
            require(obj == oid and int(size) <= 32 * 1024 * 1024)
            data = proc.stdout.read(int(size))
            require(len(data) == int(size) and proc.stdout.read(1) == b"\n")
            if kind == b"tree":
                if oid == tip:
                    trees.add(oid)
            elif kind == b"blob" and (oid == VENDOR or oid in SCREENSHOTS):
                check_vendor(data, values.presets)
            else:
                require(kind in (b"commit", b"tag", b"blob"))
                text = data.decode()
                if kind == b"blob" and oid == CATALOG:
                    # Display text from the exact public Theme Builder asset at afa2c52.
                    text = re.sub(r'(?m)^      "(name|description)": "[^"\r\n]*",$', '', text)
                check_escaped_text(text, values, strict=kind != b"blob")
                if kind == b"commit":
                    require(data.startswith(b"tree "))
                    trees.add(data.splitlines()[0][5:])
        proc.stdin.close()
        require(proc.wait() == 0)
    require(trees)
    for tree in trees:
        check_names(tree.decode("ascii"), values)


def main():
    # Looking up the fixed public vocabulary must remain a local operation.
    os.environ["GIT_NO_LAZY_FETCH"] = "1"
    parser = argparse.ArgumentParser()
    args = parser.add_mutually_exclusive_group(required=True)
    args.add_argument("--staged", action="store_true")
    args.add_argument("--message", type=Path)
    args.add_argument("--ref")
    args.add_argument("--range", dest="revision")
    options = parser.parse_args()
    values = local_values()
    if options.staged:
        check_history(git("write-tree"), values)
    elif options.message is not None:
        check_escaped_text(options.message.read_bytes().decode(), values)
    elif options.ref is not None:
        check_escaped_text(options.ref, values)
    else:
        parts = options.revision.split("..")
        require(1 <= len(parts) <= 2 and all(
            re.fullmatch(r"(?:[a-fA-F0-9]{40}|HEAD)", part) for part in parts))
        if len(parts) == 2:
            git("merge-base", "--is-ancestor", *parts)
        check_history(git("rev-parse", "--verify", parts[-1]), values)


if __name__ == "__main__":
    try:
        main()
    except Exception:
        sys.exit("Privacy check blocked. Review local settings, Git history and proposed changes privately.")
