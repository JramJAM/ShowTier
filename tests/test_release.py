# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0
import os
from pathlib import Path
import sys
import unittest
from unittest.mock import patch

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "tools"))
import release


class ReleaseTests(unittest.TestCase):
    tag = "20240229"
    commit = "a" * 40

    def setUp(self):
        env = patch.dict(os.environ, GITHUB_REF="refs/tags/" + self.tag,
                         GITHUB_EVENT_NAME="push", GITHUB_REF_NAME=self.tag,
                         GITHUB_SHA=self.commit, RUNNER_TEMP=".")
        env.start()
        self.addCleanup(env.stop)

    def test_reject_invalid_date_and_manual_dispatch(self):
        with self.assertRaises(ValueError):
            release.verify("20230229", self.commit)
        os.environ["GITHUB_EVENT_NAME"] = "workflow_dispatch"
        with self.assertRaises(RuntimeError):
            release.verify(self.tag, self.commit)

    @patch("release.run")
    def test_visibility(self, run):
        for visibility in ("private", "internal", "", None):
            run.return_value = release.json.dumps(dict(id=1502554296, full_name=release.REPO,
                                                       visibility=visibility, private=False))
            with self.assertRaises(RuntimeError):
                release.verify(self.tag, self.commit)

    @patch("release.verify")
    @patch("release.run")
    def test_existing_release_is_untouched(self, run, verify):
        run.return_value = '[[{"tag_name":"20240229"}]]'
        with self.assertRaises(RuntimeError):
            release.main("stage")
        run.assert_called_once()

    @patch("release.subprocess.check_output")
    def test_draft_integrity(self, download):
        download.return_value = b"package"
        checksum = release.digest(download.return_value)
        asset = dict(id=1, name="sample.zip", state="uploaded", digest="sha256:" + checksum)
        draft = dict(tag_name=self.tag, name=self.tag, draft=True, prerelease=False, assets=[asset])
        expected = {asset["name"]: checksum}
        release.check_assets(draft, self.tag, expected)
        for change in (dict(draft=False), dict(tag_name="other"), dict(assets=[]),
                       dict(assets=[asset, asset]), dict(assets=[dict(asset, digest="changed")])):
            with self.assertRaises(RuntimeError):
                release.check_assets({**draft, **change}, self.tag, expected)
        download.return_value = b"tampered"
        with self.assertRaises(RuntimeError):
            release.check_assets(draft, self.tag, expected)

    def test_source_links(self):
        body = release.notes(self.tag, self.commit, "linux-hash", "windows-hash")
        for text in ("archive/refs/tags/20240229.zip", "libmediainfo_26.10_AllInclusive.7z",
                     "GtkSharp/GtkSharp/tar.gz/", "linux-hash", "windows-hash"):
            self.assertIn(text, body)


if __name__ == "__main__":
    unittest.main()
