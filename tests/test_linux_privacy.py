# SPDX-FileCopyrightText: 2026 JAM ShowTier contributors
# SPDX-License-Identifier: LicenseRef-MIT-Commons-Clause-1.0

"""Exercise the portable privacy scanner with isolated repositories and profiles."""
import json
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest

SCANNER = Path(__file__).resolve().parents[1] / "tools" / "linux_privacy.py"
LABEL = "SyntheticPresetOnly"
LOCATION = "SyntheticDrive" + chr(92) + "Sample"


class Privacy(unittest.TestCase):
    def setUp(self):
        workspace = tempfile.TemporaryDirectory(prefix="organizer-linux-privacy-")
        self.addCleanup(workspace.cleanup)
        root = Path(workspace.name)
        self.repo = root / "test checkout"
        self.repo.mkdir()
        self.env = dict(os.environ, XDG_CONFIG_HOME=str(root / "config"),
                        XDG_DATA_HOME=str(root / "data"), LOCALAPPDATA=str(root / "local"),
                        GIT_ALLOW_PROTOCOL="file", GIT_CONFIG_GLOBAL=os.devnull,
                        GIT_CONFIG_NOSYSTEM="1")
        for key in ("GIT_DIR", "GIT_INDEX_FILE", "GIT_WORK_TREE", "GIT_COMMON_DIR"):
            self.env.pop(key, None)
        self.settings = root / "config" / "jam-video-library-sorter" / "presets.json"
        self.settings.parent.mkdir(parents=True)
        self.note = self.repo / "note"
        self.git("init", "-b", "main")
        self.git("config", "user.name", "Test")
        self.git("config", "user.email", "test@example.invalid")
        self.stage(b"Public Anime Library label")
        self.git("commit", "-m", "Public fixture")
        self.base = self.git("rev-parse", "HEAD")

    def git(self, *args):
        return subprocess.check_output(["git", *args], cwd=self.repo, env=self.env,
                                       stderr=subprocess.PIPE).decode().strip()

    def stage(self, data):
        self.note.write_bytes(data)
        self.git("add", "note")

    def check(self, *args, blocked=False):
        result = subprocess.run([sys.executable, "-I", "-B", str(SCANNER), *args],
                                cwd=self.repo, env=self.env, capture_output=True, timeout=30)
        self.assertEqual(result.returncode, int(blocked))
        self.assertEqual(result.stdout, b"")
        self.assertNotIn(LABEL.encode(), result.stderr)
        if blocked:
            self.assertEqual(result.stderr.strip(), b"Privacy check blocked. Review local settings, "
                             b"Git history and proposed changes privately.")
        else:
            self.assertEqual(result.stderr, b"")

    def test_only_reviewed_catalog_bytes_and_path(self):
        relative = "assets/JAM Themes.json"
        target = self.repo / relative
        target.parent.mkdir()
        public = (SCANNER.parents[1] / relative).read_bytes()
        target.write_bytes(public + b" ")
        self.git("add", relative)
        self.check("--staged", blocked=True)
        target.write_bytes(public)
        self.git("add", relative)
        self.check("--staged")
        self.stage(public)
        self.check("--staged", blocked=True)

    def test_only_reviewed_screenshot_bytes_and_paths(self):
        folder = self.repo / "docs/screenshots"
        folder.mkdir(parents=True)
        for name in ("organizer.png", "color-themes.png", "linux.png"):
            image = folder / name
            image.write_bytes((SCANNER.parents[1] / "docs/screenshots" / name).read_bytes())
            self.git("add", ".")
            self.check("--staged")
            image.write_bytes(b"unreviewed")
            self.git("add", ".")
            self.check("--staged", blocked=True)
            image.unlink()
            self.git("add", ".")
        self.stage((SCANNER.parents[1] / "docs/screenshots/organizer.png").read_bytes())
        self.check("--staged", blocked=True)

    def save_presets(self):
        presets = [dict(Name=LABEL, Paths=[LOCATION, "", ""]),
                   dict(Name="Anime Library", Paths=["", "", "", ""])]
        self.settings.write_text(json.dumps(dict(Presets=presets)), encoding="utf-8")

    def test_clean_without_profile_and_malformed_profile(self):
        self.check("--staged")
        self.check("--range", "HEAD")
        self.settings.write_text("{")
        self.check("--staged", blocked=True)
        self.settings.write_text(json.dumps(dict(Presets=[dict(Name=LABEL, Paths=[""])])))
        self.check("--range", "HEAD", blocked=True)

    def test_staged_content_and_profile_values(self):
        self.save_presets()
        self.note.write_text(LABEL)
        self.check("--staged")
        for text in (LABEL.lower(), LOCATION.replace(chr(92), "/"), json.dumps(LOCATION)):
            self.stage(text.encode())
            self.note.write_text("Unstaged clean note")
            self.check("--staged", blocked=True)

    def test_unconfigured_machine(self):
        bad = ["gh" + "p_" + "x" * 36, json.dumps(dict(Presets=[])),
               "X:" + chr(92) + "Example", chr(92) * 2 + "fixture" + chr(92) + "share",
               "/" + "home/" + LABEL, "/" + "srv/" + LABEL, "/" + "Volumes/" + LABEL,
               "https://example" + ":value@example.invalid"]
        for text in bad:
            self.stage(text.encode())
            self.check("--staged", blocked=True)
        self.stage(b"Safe")
        for name in ("presets.json", "cache.sqlite3", ".env", "data.key", "appearance.json",
                     "JAM ShowTier.exe", "Video Library Organizer.exe", "Intelligent Anime Library Organizer.exe"):
            (self.repo / name).write_text("{}")
            self.git("add", "-f", name)
            self.check("--staged", blocked=True)
            self.git("rm", "-f", name)

    def test_messages_paths_and_tags(self):
        self.save_presets()
        self.note.write_text(LABEL)
        self.check("--message", str(self.note), blocked=True)
        self.check("--ref", "refs/tags/" + LABEL, blocked=True)
        self.git("tag", "-a", "annotated", "-m", LABEL)
        self.check("--range", self.git("rev-parse", "annotated"), blocked=True)
        self.git("mv", "note", LABEL)
        self.check("--staged", blocked=True)

    def test_deleted_data_and_commit_metadata(self):
        self.save_presets()
        self.stage(LABEL.encode("utf-16-le"))
        self.check("--staged", blocked=True)
        self.git("commit", "-m", "Binary fixture")
        self.stage(b"Restored")
        self.git("commit", "-m", "Restore")
        self.check("--staged")
        self.check("--range", self.base + "..HEAD", blocked=True)

    def test_history_includes_base(self):
        self.save_presets()
        self.git("commit", "--allow-empty", "-m", LABEL)
        base = self.git("rev-parse", "HEAD")
        self.git("commit", "--allow-empty", "-m", "Public fixture")
        self.check("--range", base + "..HEAD", blocked=True)

    def assert_private(self, *examples):
        for example in examples:
            with self.subTest(example=example):
                self.stage(example.encode())
                self.check("--staged", blocked=True)
                self.check("--message", str(self.note), blocked=True)

    def save_move(self, title="SyntheticSeries", note="Synthetic move detail"):
        folder = Path(self.env["LOCALAPPDATA"]) / "Intelligent Anime Library Organizer" / "MoveHistory"
        folder.mkdir(parents=True, exist_ok=True)
        move = dict(Id="1234567890abcdef" * 2, Batch="fedcba0987654321" * 2,
                    Show=title, Original="/fixtureVolume/olderStage/" + title,
                    Destination="/fixtureVolume/olderRoot/" + title,
                    State=1, StartedUtc="/Date(1704067200000)/", Fingerprint="Synthetic+Digest/Example=",
                    Note=note)
        (folder / (move["Id"] + ".json")).write_text(json.dumps(move))
        return move

    def test_saved_stage_and_json_escapes(self):
        name = LABEL + chr(233) + ' "sample"'
        stage = "/fixtureVolume/synthetic" + chr(233) + "Stage"
        self.settings.write_text(json.dumps(dict(Presets=[dict(Name=name, Paths=["", "", "", stage])],
                                                 Selected="SyntheticSelectedName")))
        self.check("--staged")
        self.assert_private("SyntheticSelectedName", stage.upper(), stage.replace("/", chr(92)), json.dumps(name),
                            json.dumps(stage).replace("/", chr(92) + "/"))

    def test_history_without_presets(self):
        move = self.save_move()
        self.check("--staged")
        self.assert_private(*(value for value in move.values() if isinstance(value, str)),
                            "1/1/2024 12:00 AM", "01/01/2024 00:00", "1704067200000", "2024-01-01T00:00:00.000Z", "2024-01-01 00:00:00",
                            "12345678-90ab-cdef-1234-567890abcdef",
                            "/fixtureVolume/olderStage", "/fixtureVolume/OLDERROOT", move["Show"].lower())
        self.stage(b"Normal text")
        self.git("mv", "note", move["Show"] + ".txt")
        self.check("--staged", blocked=True)
        self.check("--ref", "refs/tags/" + move["Batch"], blocked=True)
        self.git("commit", "-m", "Synthetic filename fixture")
        self.git("rm", move["Show"] + ".txt")
        self.git("commit", "-m", "Remove fixture")
        self.check("--range", "HEAD", blocked=True)

    def test_cache_and_deleted_history(self):
        folder = Path(self.env["XDG_DATA_HOME"]) / "jam-video-library-sorter"
        folder.mkdir(parents=True)
        cache = folder / "episode-durations-v1.json"
        cache.write_text(json.dumps([dict(Path="/fixtureVolume/cacheStage/Example/Season 1/sample.mkv")]))
        self.check("--staged")
        self.assert_private("/fixtureVolume", "/fixtureVolume/cacheStage", "/fixtureVolume/cacheStage/Example",
                            "/fixtureVolume/cacheStage/other")
        self.git("commit", "-m", "Cache fixture")
        self.stage(b"Normal text")
        self.git("commit", "-m", "Remove fixture")
        self.check("--staged")
        self.check("--range", self.base + "..HEAD", blocked=True)

    def test_history_message_and_public_note(self):
        self.save_move(title="Two Words", note="Canceled.")
        self.stage(b'var status = "Canceled.";')
        self.check("--staged")
        self.assert_private("Canceled.", "old Two Words example")
        self.stage(b"Clean")
        self.git("commit", "-m", "Two Words")
        self.check("--staged")
        self.check("--range", "HEAD", blocked=True)

    def test_untrusted_vocabulary(self):
        self.save_move(title="SyntheticToken")
        self.stage(b"PrefixSyntheticTokenSuffix")
        self.check("--staged")
        source = self.repo / "src"
        source.mkdir()
        (source / "Organizer.cs").write_text("public class SyntheticToken {}")
        self.git("add", "src")
        self.check("--staged", blocked=True)

    def test_public_vocabulary_still_blocks_disclosures(self):
        # The trust decision uses the historical object, even after source edits.
        public = "c6a8b0ce3730aa3e0c17a48f347da0bd6ab92e50"
        old = subprocess.run(["git", "--no-replace-objects", "cat-file", "blob", public],
                             cwd=SCANNER.parents[1], capture_output=True, env=self.env)
        if old.returncode:
            self.skipTest("Reviewed vocabulary blob unavailable in this checkout")
        oid = subprocess.check_output(["git", "hash-object", "-w", "--stdin"], input=old.stdout,
                                      cwd=self.repo, env=self.env).decode().strip()
        self.assertEqual(oid, public)
        title = "inter" + "nal"
        self.save_move(title=title)
        self.stage(("An " + title + " variable").encode())
        self.check("--staged")
        self.check("--message", str(self.note), blocked=True)
        self.assert_private(title, json.dumps(title), "Show: " + title, "folder/" + title + "/episode")

    def test_runtime_files_and_renamed_serialized_data_without_profile(self):
        for name in ("MoveHistory/other.txt", "episode-durations-v1.json", "presets.json",
                     "report.ZIP", "test.tar.gz", "test.7z"):
            path = self.repo / name
            path.parent.mkdir(exist_ok=True)
            path.write_text("{}")
            self.git("add", "-f", name)
            self.check("--staged", blocked=True)
            self.git("rm", "-f", name)
        self.assert_private(json.dumps(dict(Name=LABEL, Paths=["", "", ""])),
                            json.dumps(dict(Show="Example", Original="a", Destination="b")),
                            json.dumps(dict(Id="one", Batch="two", Fingerprint="three")),
                            json.dumps(dict(Batch="one", Note="sample")),
                            json.dumps(dict(Fingerprint="sample")),
                            json.dumps([dict(Path="file", Milliseconds=5, LastUsed=6)]),
                            json.dumps(dict(StartedUtc="date")).replace("S", chr(92) + "u0053"),
                            json.dumps(json.dumps(dict(Presets=[]))))

    def test_unreadable_profile_data(self):
        folder = self.settings.parent / "MoveHistory"
        folder.mkdir()
        file = folder / "record.json"
        for data in ("{", "null", "[]", json.dumps(dict(Show="Missing fields"))):
            file.write_text(data)
            self.check("--staged", blocked=True)
        file.unlink()
        cache = self.settings.parent / "episode-durations-v1.json"
        for data in ("{", "{}", "[{}]", json.dumps([dict(Path=None)])):
            cache.write_text(data)
            self.check("--range", "HEAD", blocked=True)
        cache.unlink()
        self.check("--staged")


if __name__ == "__main__":
    unittest.main()
