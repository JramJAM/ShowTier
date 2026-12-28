#!/usr/bin/env bash
# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0
set -euo pipefail
work=$(mktemp -d)
trap 'rm -rf -- "$work"; test ! -e "$work"' EXIT
curl -fsSL --retry 3 https://github.com/rhysd/actionlint/releases/download/v1.7.12/actionlint_1.7.12_linux_amd64.tar.gz -o "$work/lint.tar.gz"
echo "8aca8db96f1b94770f1b0d72b6dddcb1ebb8123cb3712530b08cc387b349a3d8  $work/lint.tar.gz" | sha256sum -c -
tar -xzf "$work/lint.tar.gz" -C "$work" actionlint
"$work/actionlint"
python3 - <<'PY'
from pathlib import Path
import re
import yaml

guard = "github.repository == 'JramJAM/ShowTier' && github.repository_id == '1502554296' && github.event.repository.visibility == 'public'"
for path in Path(".github/workflows").glob("*.y*ml"):
    workflow = yaml.load(path.read_text(), Loader=yaml.BaseLoader)
    for name, job in workflow["jobs"].items():
        condition = job["if"]
        assert (condition == guard or condition.startswith(guard + " && ")) and "||" not in condition
        assert job["runs-on"] in ("windows-2025", "ubuntu-24.04")
        assert "timeout-minutes" in job
        if job.get("permissions", {}).get("contents") == "write":
            assert "github.event_name == 'push'" in condition and "github.ref_type == 'tag'" in condition
        for step in job["steps"]:
            if "uses" in step:
                assert re.fullmatch(r"(actions/(checkout|setup-dotnet)|github/codeql-action/(init|analyze))@[0-9a-f]{40}", step["uses"])
print("Public-only jobs, runner types and pinned actions passed.")
PY
