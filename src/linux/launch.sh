#!/bin/sh
# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

set -eu
umask 077
base=$(dirname -- "$(readlink -f -- "$0")")
if ! command -v dotnet >/dev/null 2>&1; then
    echo 'Install the .NET 10 runtime to start JAM ShowTier.' >&2
    exit 1
fi
if [ ! -r "$base/app/ShowTier.dll" ]; then
    echo 'Extract the complete ShowTier folder, including app/.' >&2
    exit 1
fi
exec dotnet "$base/app/ShowTier.dll" "$@"
