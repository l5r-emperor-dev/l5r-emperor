"""Safety rules of tools/prune.py (issue #1394, P1), on throwaway Git repositories: what may go goes, and nothing it must keep is touched."""
import io
import os
import subprocess
import sys
import tempfile
import time
import unittest
from unittest import mock
from contextlib import redirect_stdout, redirect_stderr
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import prune  # noqa: E402

OLD = time.time() - 60 * 86400


def run(cwd, *args, env=None):
    subprocess.run(args, cwd=cwd, check=True, capture_output=True, env={**os.environ, **(env or {})})


def age(path: Path) -> None:
    """Make a path and everything under it look untouched for sixty days."""
    for root, dirs, files in os.walk(path, followlinks=False):
        for name in dirs + files:
            p = Path(root, name)
            if not p.is_symlink():
                os.utime(p, (OLD, OLD))
    if not path.is_symlink():
        os.utime(path, (OLD, OLD))


def link(target: Path, at: Path) -> None:
    """Links a worktree's shared cache as people do. Windows creates symbolic links only for administrators or with Developer Mode (WinError 1314), so there
    the link is a directory junction, which docs/PITFALLS.md suggests for sharing .tools/.cache (issue #1409)."""
    try:
        os.symlink(target, at, target_is_directory=True)
    except OSError:
        if os.name != "nt":
            raise
        import _winapi
        _winapi.CreateJunction(str(target), str(at))


def is_link(path: Path) -> bool:
    return path.is_symlink() or path.is_junction()


class PruneSafety(unittest.TestCase):
    def setUp(self):
        # Nothing is running in these throwaway worktrees; the test of unseen processes restores the real detection.
        self.processes = mock.patch.object(prune, "busy_paths", return_value=[])
        self.processes.start()
        self.addCleanup(mock.patch.stopall)
        self.tmp = Path(tempfile.mkdtemp(prefix="prune-test-"))
        old_date = {"GIT_AUTHOR_DATE": "2026-09-01T00:00:00", "GIT_COMMITTER_DATE": "2026-09-01T00:00:00",
                    "GIT_AUTHOR_NAME": "t", "GIT_AUTHOR_EMAIL": "t@example.invalid", "GIT_COMMITTER_NAME": "t", "GIT_COMMITTER_EMAIL": "t@example.invalid"}
        self.env = old_date
        origin = self.tmp / "origin.git"
        run(self.tmp, "git", "init", "-q", "--bare", "-b", "main", str(origin))
        self.main = self.tmp / "L5R"
        run(self.tmp, "git", "clone", "-q", str(origin), str(self.main))
        (self.main / ".gitignore").write_text("artifacts/\n.cache\n**/bin/\n**/obj/\n")
        (self.main / "content").mkdir()
        (self.main / "content" / "catalogue-art-pack.json").write_text('{"sha256": "pinned"}')
        (self.main / "src" / "App").mkdir(parents=True)
        (self.main / "src" / "App" / "a.cs").write_text("// code")
        run(self.main, "git", "add", "-A", env=self.env)
        run(self.main, "git", "commit", "-qm", "base", env=self.env)
        run(self.main, "git", "push", "-q", "origin", "main", env=self.env)
        # The main checkout's shared caches, which worktrees link to.
        art = self.main / ".cache" / "catalogue-art"
        art.mkdir(parents=True)
        (art / "pinned.zip").write_text("current pack")
        (art / "oldpack.zip").write_text("old pack")

    def tearDown(self):
        subprocess.run(["chmod", "-R", "u+w", str(self.tmp)], capture_output=True)
        subprocess.run(["rm", "-rf", str(self.tmp)], capture_output=True)

    def worktree(self, name: str, merged: bool = True) -> Path:
        path = self.tmp / name
        run(self.main, "git", "worktree", "add", "-q", "-b", name, str(path), "origin/main", env=self.env)
        if not merged:
            (path / "src" / "App" / "new.cs").write_text("// unmerged")
            run(path, "git", "add", "-A", env=self.env)
            run(path, "git", "commit", "-qm", "unmerged work", env=self.env)
        link(self.main / ".cache", path / ".cache")
        bots = path / "artifacts" / "bots"
        (bots / "logs-arm").mkdir(parents=True)
        (bots / "logs-arm" / "game.log").write_text("log")
        (bots / "arm.json").write_text('{"result": 1}')
        (bots / "summary.txt").write_text("line")
        (path / "src" / "App" / "bin").mkdir()
        (path / "src" / "App" / "bin" / "App.dll").write_text("dll")
        age(path / "artifacts")
        age(path / "src" / "App" / "bin")
        return path

    def prune(self, *args) -> str:
        out, err = io.StringIO(), io.StringIO()
        with redirect_stdout(out), redirect_stderr(err):
            code = prune.main(["--main", str(self.main), "--skip-fetch", *args])
        self.last_code = code
        return out.getvalue() + err.getvalue()

    def test_dry_run_removes_nothing(self):
        wt = self.worktree("done")
        report = self.prune()
        self.assertIn("would remove", report)
        self.assertTrue(wt.exists())
        self.assertTrue((self.main / ".cache" / "catalogue-art" / "oldpack.zip").exists())

    def test_merged_clean_worktree_is_removed_and_its_results_kept(self):
        wt = self.worktree("done")
        self.prune("--delete")
        self.assertFalse(wt.exists(), "a merged, clean, idle worktree is removed")
        archive = self.main / "artifacts" / "arena-archive" / "done"
        self.assertTrue((archive / "arm.json").exists() and (archive / "summary.txt").exists(), "its arena results are kept")
        self.assertTrue((self.main / ".cache" / "catalogue-art" / "pinned.zip").exists(), "the linked shared cache is not reached through the link")
        self.assertTrue((self.main / "artifacts" / "prune" / "prune.log").exists(), "what was removed is logged")

    def test_every_worktree_is_kept_whole_when_running_processes_cannot_be_seen(self):
        # Issue #1409: Windows has neither lsof nor `ps -axo`, so a Git Bash or a game running in a merged, idle worktree went unseen and the worktree was listed for removal.
        self.processes.stop()
        wt = self.worktree("done")
        real_run = subprocess.run

        def without_process_tools(cmd, *args, **kwargs):
            if cmd and cmd[0] in ("lsof", "ps"):
                raise FileNotFoundError(cmd[0])
            return real_run(cmd, *args, **kwargs)

        with mock.patch.object(prune.subprocess, "run", without_process_tools):
            report = self.prune("--delete")
        self.assertTrue(wt.exists(), "a worktree something may be running in is not removed")
        self.assertTrue((wt / "src" / "App" / "bin" / "App.dll").exists(), "nor is its build output")
        self.assertIn("running processes cannot be checked on this system", report)

    def test_dirty_worktree_is_kept(self):
        wt = self.worktree("dirty")
        (wt / "src" / "App" / "a.cs").write_text("// edited, not committed")
        self.assertNotIn(f"worktree", [l.split()[2] for l in self.prune().splitlines() if str(wt) in l and l.startswith("would remove")], "the plan never lists a dirty worktree")
        self.prune("--delete")
        self.assertTrue((wt / "src" / "App" / "a.cs").read_text().startswith("// edited"))

    def test_untracked_work_is_kept(self):
        wt = self.worktree("untracked")
        (wt / "notes.md").write_text("work in progress")
        age(wt / "notes.md")
        self.assertNotIn(f"worktree", [l.split()[2] for l in self.prune().splitlines() if str(wt) in l and l.startswith("would remove")], "the plan never lists a worktree with untracked work")
        self.prune("--delete")
        self.assertTrue((wt / "notes.md").exists())

    def test_unmerged_branch_is_kept_but_its_old_build_output_and_logs_go(self):
        wt = self.worktree("unmerged", merged=False)
        os.utime(wt / "src" / "App" / "new.cs", (OLD, OLD))
        self.assertNotIn(f"worktree", [l.split()[2] for l in self.prune().splitlines() if l.endswith(")") and f"{wt}  (" in l and l.startswith("would remove")], "the plan never lists an unmerged worktree")
        self.prune("--delete")
        self.assertTrue(wt.exists() and (wt / "src" / "App" / "new.cs").exists(), "an unmerged worktree is kept")
        self.assertTrue((wt / "artifacts" / "bots" / "arm.json").exists() and (wt / "artifacts" / "bots" / "summary.txt").exists(), "arena results are kept")
        self.assertFalse((wt / "artifacts" / "bots" / "logs-arm").exists(), "old per-game arena logs go")

    def test_symlinked_cache_is_never_followed(self):
        wt = self.worktree("linked", merged=False)
        self.prune("--delete")
        self.assertTrue(is_link(wt / ".cache"), "the link itself is left in a kept worktree")
        self.assertTrue((self.main / ".cache" / "catalogue-art" / "pinned.zip").exists())

    def test_tracked_file_in_an_ignored_folder_is_never_removed(self):
        wt = self.worktree("tracked", merged=False)
        keep = wt / "artifacts" / "keep.txt"
        keep.write_text("tracked on purpose")
        run(wt, "git", "add", "-f", "artifacts/keep.txt", env=self.env)
        run(wt, "git", "commit", "-qm", "track one artifact", env=self.env)
        age(keep)
        self.prune("--delete")
        self.assertTrue(keep.exists())

    def test_old_art_pack_goes_and_the_pinned_one_stays(self):
        self.prune("--delete")
        art = self.main / ".cache" / "catalogue-art"
        self.assertTrue((art / "pinned.zip").exists())
        self.assertFalse((art / "oldpack.zip").exists())

    def test_written_documents_in_artifacts_are_kept(self):
        art = self.main / "artifacts"
        (art / "notes").mkdir(parents=True)
        (art / "lesson-script.docx").write_text("a script someone wrote")
        (art / "notes" / "message.md").write_text("a message someone wrote")
        (art / "old-captures").mkdir()
        (art / "old-captures" / "frame.png").write_text("png")
        age(art)
        self.prune("--delete")
        self.assertTrue((art / "lesson-script.docx").exists(), "a document is kept")
        self.assertTrue((art / "notes" / "message.md").exists(), "a folder holding a document is kept")
        self.assertFalse((art / "old-captures").exists(), "old generated output still goes")

    def test_worktree_whose_artifacts_hold_a_document_is_kept(self):
        wt = self.worktree("withnotes")
        (wt / "artifacts" / "draft.md").write_text("notes")
        age(wt / "artifacts")
        self.prune("--delete")
        self.assertTrue((wt / "artifacts" / "draft.md").exists())

    def test_nothing_happens_when_origin_cannot_be_fetched(self):
        wt = self.worktree("done")
        run(self.main, "git", "remote", "set-url", "origin", str(self.tmp / "missing.git"))
        out, err = io.StringIO(), io.StringIO()
        with redirect_stdout(out), redirect_stderr(err):
            code = prune.main(["--main", str(self.main), "--delete"])
        self.assertEqual(code, 2)
        self.assertIn("nothing done", err.getvalue())
        self.assertTrue(wt.exists())
        self.assertTrue((self.main / ".cache" / "catalogue-art" / "oldpack.zip").exists())


if __name__ == "__main__":
    unittest.main()
