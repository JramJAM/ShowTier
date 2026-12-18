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
            self.assertIn(b"Privacy check blocked", result.stderr)
        else:
            self.assertEqual(result.stderr, b"")

    def test_only_reviewed_screenshot_bytes_and_paths(self):
        folder = self.repo / "docs/screenshots"
        folder.mkdir(parents=True)
        for name in ("organizer.png", "color-themes.png"):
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
               "/" + "home/" + LABEL, "https://example" + ":value@example.invalid"]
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


if __name__ == "__main__":
    unittest.main()
