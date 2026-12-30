# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0
"""Transfer tested packages through a GitHub release draft, without Actions storage."""
import datetime
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys

REPO = "JramJAM/ShowTier"
API = f"repos/{REPO}"
URL = f"https://github.com/{REPO}"


def require(ok):
    if not ok:
        raise RuntimeError("Release identity, source or integrity check failed")


def run(*args):
    return subprocess.check_output(args).decode().strip()


def api(endpoint, *args):
    return json.loads(run("gh", "api", f"{API}/{endpoint}", *args))


def verify(tag, commit):
    require(re.fullmatch("[0-9]{8}", tag))
    datetime.datetime.strptime(tag, "%Y%m%d")
    require(os.environ["GITHUB_EVENT_NAME"] == "push" and
            os.environ["GITHUB_REF"] == f"refs/tags/{tag}")
    repo = json.loads(run("gh", "api", API))
    require(repo["id"] == 1502554296 and repo["full_name"] == REPO and
            repo["visibility"] == "public" and repo["private"] is False and
            repo["default_branch"] == "main")
    require(run("git", "rev-parse", "HEAD") == commit == api(f"commits/{tag}")["sha"])
    subprocess.run(["git", "merge-base", "--is-ancestor", commit, "origin/main"], check=True)


def digest(data):
    return hashlib.sha256(data).hexdigest()


def check_assets(release, tag, expected, draft=True):
    require(release["tag_name"] == release["name"] == tag and
            release["draft"] is draft and not release["prerelease"])
    require(len(release["assets"]) == len(expected))
    for asset in release["assets"]:
        checksum = expected[asset["name"]]
        require(asset["state"] == "uploaded" and asset["digest"] == "sha256:" + checksum)
        data = subprocess.check_output(["gh", "api", f"{API}/releases/assets/{asset['id']}",
                                        "-H", "Accept: application/octet-stream"])
        require(digest(data) == checksum)


def notes(tag, commit, linux, windows):
    gtk = next(line for line in Path("src/linux/GtkSharp.NOTICE").read_text().splitlines()
               if line.startswith("https://codeload.github.com/GtkSharp/GtkSharp/tar.gz/"))
    require('Include="GtkSharp" Version="3.24.24.95"' in Path("src/linux/ShowTier.csproj").read_text())
    return f"""## JAM ShowTier {tag}

[Changes and source revision]({URL}/commits/{commit}) · [User manual]({URL}/blob/{commit}/README.md)

- Windows 11 x64 with .NET Framework 4.8 or later. Extract the ZIP and open `JAM ShowTier.exe`.
- Linux x64 with GTK 3 and .NET 10 Runtime. Extract the tar.gz and run `"./JAM ShowTier"`.
  Install libmediainfo.so.0 for bitrate scans and xdg-open for folder actions.

Open **Color themes** to preview light and dark versions on miniature ShowTier
results. The installed defaults live in `app/assets/JAM Themes.json`. Imports go
to a separate `User Themes.json` in your settings folder. Removing a theme edits
the file shown beside it. A new installation brings its own defaults. Older
combined libraries are left untouched and can be imported manually.

Keep the lowercase app folder beside the launcher. To upgrade, finish moves, save
your preset and close ShowTier. Extract into a fresh folder and verify your presets
and Move History under the same account before removing the earlier installation.

## SHA-256

- Windows ZIP `{windows}`
- Linux tar.gz `{linux}`

## Corresponding source

[ShowTier]({URL}/archive/refs/tags/{tag}.zip) · [Build instructions]({URL}/blob/{commit}/CONTRIBUTING.md#corresponding-source)
· [MediaInfoLib 26.10 and dependencies](https://mediaarea.net/download/source/libmediainfo/26.10/libmediainfo_26.10_AllInclusive.7z)
· [GtkSharp 3.24.24.95]({gtk})
"""


def main(mode):
    env = os.environ
    tag, commit = env["GITHUB_REF_NAME"], env["GITHUB_SHA"]
    verify(tag, commit)
    temp = Path(env["RUNNER_TEMP"])
    linux = temp / f"JAM ShowTier-Linux-{tag}.tar.gz"
    windows = temp / f"JAM ShowTier-Windows-{tag}.zip"
    if mode == "stage":
        # Never adopt or overwrite an earlier release, even on a rerun.
        releases = json.loads(run("gh", "api", "--paginate", "--slurp", f"{API}/releases"))
        require(all(item["tag_name"] != tag for page in releases for item in page))
        checksum = digest(linux.read_bytes())
        run("gh", "release", "create", tag, "--repo", REPO, "--draft", "--verify-tag",
            "--target", commit, "--title", tag, "--notes", "Pending verification", str(linux))
        draft = json.loads(run("gh", "release", "view", tag, "--repo", REPO,
                               "--json", "databaseId"))["databaseId"]
        check_assets(api(f"releases/{draft}"), tag, {linux.name.replace(" ", "."): checksum})
        with open(env["GITHUB_OUTPUT"], "a", encoding="ascii") as output:
            output.write(f"draft={draft}\ndigest={checksum}\n")
        return

    require(mode == "publish")
    endpoint = "releases/" + str(int(env["DRAFT_ID"]))
    expected = {linux.name.replace(" ", "."): env["LINUX_SHA256"]}
    check_assets(api(endpoint), tag, expected)
    checksum = digest(windows.read_bytes())
    message = temp / "release.md"
    message.write_text(notes(tag, commit, env["LINUX_SHA256"], checksum), encoding="utf-8")
    result = run("powershell.exe", "-NoProfile", "-ExecutionPolicy", "RemoteSigned",
                 "-File", "tools/Test-ReleasePrivacy.ps1", "-PackagePath", str(windows),
                 "-MessageFile", str(message))
    require(result.lower().endswith(checksum))
    run("gh", "release", "upload", tag, str(windows), "--repo", REPO)
    expected[windows.name.replace(" ", ".")] = checksum
    check_assets(api(endpoint), tag, expected)
    verify(tag, commit)
    published = api(endpoint, "-X", "PATCH", "-F", "draft=false", "-F", f"body=@{message}")
    require(published["body"].strip() == message.read_text(encoding="utf-8").strip())
    check_assets(api(endpoint), tag, expected, draft=False)


if __name__ == "__main__":
    main(sys.argv[1])
