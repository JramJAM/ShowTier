"""Check the Organizer's staged tree, messages and reachable Git history on Linux."""
import argparse
import json
import os
from pathlib import Path
import re
import subprocess
import sys

GIT = ["git", "--no-replace-objects"]
APP = "Intelligent Anime Library Organizer"
VENDOR = b"8d999343dd13cbec73f3fcbc3062d4aac723c5d8"
# Keep approved blob/path pairs for every reachable revision.
SCREENSHOTS = {
    b"7adcf272a9db18c4325e2f9d8abd5eb19d0d5039": "docs/screenshots/organizer.png",
    b"acde0221836ffe5ceda902309af48ed9602dfd52": "docs/screenshots/organizer.png",
    b"e4fadf49b90b0bf397cbbeb4b6113c94e2e8f64c": "docs/screenshots/color-themes.png",
}
PRIVATE_FILE = re.compile(
    r"presets\.json|appearance\.json|episode-durations-v1\.json|MoveHistory|"
    r"Intelligent Anime Library Organizer|(?:Video|Intelligent Anime) Library Organizer\.exe|"
    r"\.env(?:\.(?!example$).*)?|\.git-credentials|\.ssh|hosts\.yml|"
    r".*\.(?:tmp|log|bak|local\.json|sqlite3?(?:-wal|-shm)?|db|pfx|p12|key|pem|exe|pyc)",
    re.I,
)
SENSITIVE = re.compile(
    r"gh[pousr]_[a-z0-9]{20,}|github_pat_[a-z0-9_]{20,}|"
    r"-----BEGIN (?:[A-Z0-9]+ )*PRIVATE KEY-----|https?://[^/\s@]+@|"
    r'["\x27]Presets["\x27]\s*:\s*\[|(?<!\w)[a-z]:[\\/]+[\w .-]|'
    r"[\\]{2,}[\w.-]+[\\]+[\w.$-]+|"
    r"(?<![\w:/])/(?:home|mnt|media|run/media|Users)/[^/\s]",
    re.I,
)


def require(ok):
    if not ok:
        raise ValueError()


def git(*args):
    return subprocess.check_output(GIT + list(args), stdin=subprocess.DEVNULL,
                                   stderr=subprocess.DEVNULL).strip()


def normalized(text):
    return re.sub(r"[\\/]+", "/", text).casefold()


def preset_files():
    home = Path.home()
    locations = [Path(os.environ.get("XDG_CONFIG_HOME") or home / ".config"),
                 Path(os.environ.get("XDG_DATA_HOME") or home / ".local" / "share")]
    if os.environ.get("LOCALAPPDATA"):
        locations.append(Path(os.environ["LOCALAPPDATA"]))
    for base in locations:
        require(base.is_absolute())
        for folder in (APP, "jam-video-library-sorter"):
            yield base / folder / "presets.json"


def local_values():
    values = set()
    for path in preset_files():
        try:
            raw = path.read_bytes()
        except FileNotFoundError:
            require(not path.is_symlink())
            continue
        presets = json.loads(raw)["Presets"]
        require(isinstance(presets, list))
        for preset in presets:
            name, paths = preset["Name"], preset["Paths"]
            require(isinstance(name, str) and name.strip())
            require(isinstance(paths, list) and len(paths) in (3, 4))
            if name.casefold() != "anime library":
                values.add(normalized(name.strip()))
            for path_value in paths:
                require(isinstance(path_value, str))
                location = normalized(path_value.strip())
                if not re.fullmatch(r"[a-z]:/", location):
                    location = location.rstrip("/")
                if location:
                    values.add(location)
    return values


def check_text(text, values):
    require("\x00" not in text and not SENSITIVE.search(text))
    if values:
        clean = normalized(text)
        require(not any(value in clean for value in values))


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
        check_text(path, values)
        require(not PRIVATE_FILE.fullmatch(path.rsplit("/", 1)[-1]))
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
                check_vendor(data, values)
            else:
                require(kind in (b"commit", b"tag", b"blob"))
                check_text(data.decode(), values)
                if kind == b"commit":
                    require(data.startswith(b"tree "))
                    trees.add(data.splitlines()[0][5:])
        proc.stdin.close()
        require(proc.wait() == 0)
    require(trees)
    for tree in trees:
        check_names(tree.decode("ascii"), values)


def main():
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
        check_text(options.message.read_bytes().decode(), values)
    elif options.ref is not None:
        check_text(options.ref, values)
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
