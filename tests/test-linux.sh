#!/usr/bin/env bash
# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

set -euo pipefail
root=$(cd -- "$(dirname -- "$0")/.." && pwd)
cd "$root"
export_path=${1:-}
work=$(mktemp -d)
trap 'rm -rf -- "$work"; test ! -e "$work"' EXIT
dotnet run --project tests/CoreTests.csproj --artifacts-path "$work/core" -c Release
dotnet build src/linux/ShowTier.csproj --artifacts-path "$work/gui" -c Release \
    -p:DesktopTests=true -p:RestoreLockedMode=true
bash tools/build-linux.sh --package "$work/packages"
mkdir "$work/Relocated é"
archive=("$work/packages/"*.tar.gz)
python3 - "${archive[0]}" <<'PY'
from pathlib import Path
import sys, tarfile

files = {"JAM ShowTier", "app/ShowTier.dll", "app/ShowTier.deps.json", "app/ShowTier.runtimeconfig.json",
         "app/assets/JAM Themes.json", "app/LICENSE", "app/README.md", "app/GtkSharp.LICENSE", "app/GtkSharp.NOTICE",
         "app/docs/screenshots/color-themes.png", "app/docs/screenshots/organizer.png", "app/docs/screenshots/linux.png"}
files.update("app/" + name + "Sharp.dll" for name in ("Gtk", "Gdk", "GLib", "Atk", "Gio", "Cairo", "Pango"))
dirs = {"ShowTier", "ShowTier/app", "ShowTier/app/assets", "ShowTier/app/docs", "ShowTier/app/docs/screenshots"}
with tarfile.open(sys.argv[1]) as archive:
    assert len(archive.getmembers()) == len(files) + len(dirs)
    assert {m.name for m in archive if m.isdir()} == dirs
    assert {m.name for m in archive if m.isfile()} == {"ShowTier/" + path for path in files}
    for m in archive:
        assert m.mode == (0o755 if m.isdir() or m.name == "ShowTier/JAM ShowTier" else 0o644)
        assert not m.uid and not m.gid
    for path in ("assets/JAM Themes.json", "LICENSE", "README.md", "docs/screenshots/organizer.png", "docs/screenshots/color-themes.png", "docs/screenshots/linux.png"):
        assert archive.extractfile("ShowTier/app/" + path).read() == Path(path).read_bytes()
    launcher = archive.extractfile("ShowTier/JAM ShowTier").read()
    assert b"\r" not in launcher and launcher == Path("src/linux/launch.sh").read_bytes()
    assert b"RunChecks" not in archive.extractfile("ShowTier/app/ShowTier.dll").read()
print("Linux package layout, launcher, permissions, manual, screenshots and notices passed.")
PY
tar -C "$work/Relocated é" -xzf "${archive[0]}"
export GSETTINGS_BACKEND=memory HOME="$work/profile" XDG_CONFIG_HOME="$work/profile/config"
export XDG_CACHE_HOME="$HOME/cache" XDG_DATA_HOME="$HOME/data" SHOWTIER_TEST_HOME="$HOME"
export SHOWTIER_TEST_LICENSE="$work/Relocated é/ShowTier/app/LICENSE"
mkdir "$HOME"
cd "$HOME"
timeout 45s dotnet "$work/gui/bin/ShowTier/release/ShowTier.dll"
launcher="$work/Relocated é/ShowTier/JAM ShowTier"
# Start the actual distribution twice, reusing isolated settings and a non-default working directory.
timeout 20s "$launcher" --check-startup
GTK_THEME=Adwaita:dark GDK_DPI_SCALE=1.25 timeout 20s "$launcher" --check-startup
echo 'Relocated GTK startup and restart passed.'
if [[ -n $export_path ]]; then
    (set -C; cat "${archive[0]}" > "$export_path")
    sha256sum "$export_path"
fi
