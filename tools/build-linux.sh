#!/usr/bin/env bash
# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

set -euo pipefail
root=$(cd -- "$(dirname -- "$0")/.." && pwd)
cd "$root"
package=false
if [[ ${1:-} == --package ]]; then package=true; shift; fi
if (( $# > 1 )); then echo 'Usage: build-linux.sh [--package] [output-directory]' >&2; exit 2; fi
if $package; then
    output=${1:-dist/packages}
    name="JAM ShowTier-Linux-$(date +%Y%m%d).tar.gz"
else
    output=${1:-dist/linux}
    name=ShowTier
fi
mkdir -p -- "$output"
target="$output/$name"
if [[ -e $target || -L $target ]]; then echo 'Choose a fresh output directory.' >&2; exit 1; fi
work=$(mktemp -d -- "$output/.showtier-XXXXXXXX")
trap 'rm -rf -- "$work"' EXIT
stage="$work/ShowTier"
app="$stage/app"
mkdir -p "$app/docs/screenshots" "$app/assets"
install -m 644 "assets/JAM Themes.json" "$app/assets/"
dotnet publish src/linux/ShowTier.csproj -c Release --artifacts-path "$work/build" \
    -p:RestoreLockedMode=true -p:DesktopTests=false -o "$work/publish"
# Only the launcher is executable. Include neither test code nor SDK outputs.
install -m 755 src/linux/launch.sh "$stage/JAM ShowTier"
install -m 644 "$work/publish"/{ShowTier.dll,ShowTier.deps.json,ShowTier.runtimeconfig.json} "$app/"
install -m 644 "$work/publish"/{Atk,Cairo,Gdk,Gio,GLib,Gtk,Pango}Sharp.dll "$app/"
install -m 644 LICENSE README.md src/linux/GtkSharp.NOTICE "$app/"
install -m 644 "${LGPL2_FILE:-/usr/share/common-licenses/LGPL-2}" "$app/GtkSharp.LICENSE"
install -m 644 docs/screenshots/{organizer,color-themes,linux}.png "$app/docs/screenshots/"
if $package; then
    # DrvFS can report every file as executable. Set the archive modes explicitly.
    (
        cd "$work"
        tar --owner=0 --group=0 --numeric-owner --mode=0755 --no-recursion -cf package.tar \
            ShowTier 'ShowTier/JAM ShowTier' ShowTier/app ShowTier/app/assets ShowTier/app/docs ShowTier/app/docs/screenshots
        find ShowTier/app -type f -print0 | tar --owner=0 --group=0 --numeric-owner --mode=0644 \
            --null -rf package.tar -T -
        gzip -n -c package.tar > "$name"
    )
    stage="$work/$name"
fi
mv --no-clobber --no-target-directory "$stage" "$target"
if [[ -e $stage ]]; then echo 'Output appeared during the build.' >&2; exit 1; fi
echo "Created $target"
