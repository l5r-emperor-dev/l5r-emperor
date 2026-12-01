#!/usr/bin/env python3
"""Prune what can be regenerated from the L5R Emperor worktrees on this machine (issue #1394, P1).

Dry run by default: it prints what it would remove, how big it is and why. --delete removes it and appends what it removed to
artifacts/prune/prune.log in the main checkout.

What it removes, per worktree of this repository:
  worktree     a whole worktree whose branch is merged into origin/main, with no uncommitted or untracked work, nothing unpushed, no process
               running in it and no activity for --days. Its arena results are copied to artifacts/arena-archive/<worktree>/ in the main
               checkout first, its symbolic links are unlinked (never followed), and it is removed with `git worktree remove` without --force,
               so Git itself refuses if there is anything to lose.
  build        bin/ and obj/ under src, tests and tools, in a worktree idle for --days.
  godot-cache  src/L5R.Client/.godot (Godot's import cache), in a worktree idle for --days.
  artifacts    entries of artifacts/ untouched for --days: captures, frames, check logs, probe fixtures. Never artifacts/bots (arena results),
               artifacts/arena-archive, a launcher (*.app), anything else named "Latest", or anything that is or holds
               a written document (.md, .docx, .doc, .pdf, .rtf, .odt, .pages); a worktree whose artifacts/ holds one is kept whole.
  arena-logs   per-game arena logs (artifacts/bots/logs-*) untouched for --days. Results (.json, .md, .games.jsonl, summary.txt) are kept.
  art-packs    catalogue art packs in .cache/catalogue-art other than the one content/catalogue-art-pack.json pins, and stale download-* folders.
  installers   .tools/downloads archives once .tools/dotnet and .tools/godot are installed.

What it never removes:
  anything Git does not report as ignored (`git check-ignore`): tracked files and untracked work are never touched;
  anything reached through a symbolic link or junction, or outside the worktree being pruned;
  anything in a worktree where a process is running or has its working directory (on Windows, where that cannot be seen, no worktree is removed and
               no build output goes);
  anything at all when origin/main cannot be fetched (merged status cannot be evaluated).
"""
from __future__ import annotations

import argparse
import datetime as dt
import json
import os
import shutil
import subprocess
import sys
import time
from dataclasses import dataclass, field
from pathlib import Path

ARENA_RESULT_SUFFIXES = (".json", ".md", ".games.jsonl", ".args", ".out")
KEEP_IN_ARTIFACTS = {"bots", "arena-archive", "prune"}
# Written documents (notes, scripts, messages) are someone's work, not regenerable output, even when they sit in the ignored artifacts/ folder.
DOCUMENTS = {".md", ".docx", ".doc", ".pdf", ".rtf", ".odt", ".pages"}


def holds_document(path: Path) -> bool:
    """Whether a path is, or contains, a written document; links are never followed."""
    if is_link(path):
        return False
    if path.is_file():
        return path.suffix.lower() in DOCUMENTS
    for _root, _dirs, files in os.walk(path, followlinks=False):
        if any(Path(f).suffix.lower() in DOCUMENTS for f in files):
            return True
    return False


@dataclass
class Item:
    category: str
    path: Path
    size: int
    reason: str


@dataclass
class Worktree:
    path: Path
    branch: str | None
    main: bool
    notes: list[str] = field(default_factory=list)


def git(cwd: Path, *args: str, check: bool = True) -> subprocess.CompletedProcess:
    return subprocess.run(["git", *args], cwd=cwd, capture_output=True, text=True, check=check)


def size_of(path: Path) -> int:
    if is_link(path):
        return 0
    if path.is_file():
        return path.stat().st_size
    total = 0
    for root, dirs, files in os.walk(path, followlinks=False):
        for name in files:
            p = Path(root, name)
            if not is_link(p):
                try:
                    total += p.stat().st_size
                except OSError:
                    pass
    return total


def newest_mtime(path: Path) -> float:
    """The newest modification time in a tree (the path itself when it is a file), never following links."""
    newest = path.lstat().st_mtime
    if path.is_dir() and not is_link(path):
        for root, dirs, files in os.walk(path, followlinks=False):
            for name in dirs + files:
                try:
                    newest = max(newest, Path(root, name).lstat().st_mtime)
                except OSError:
                    pass
    return newest


def list_worktrees(main: Path) -> list[Worktree]:
    out = git(main, "worktree", "list", "--porcelain").stdout
    result: list[Worktree] = []
    current: dict[str, str] = {}
    for line in out.splitlines() + [""]:
        if not line:
            if "worktree" in current:
                path = Path(current["worktree"])
                result.append(Worktree(path, current.get("branch", "").removeprefix("refs/heads/") or None, path.resolve() == main.resolve()))
            current = {}
            continue
        key, _, value = line.partition(" ")
        current[key] = value
    return result


def is_link(path: Path) -> bool:
    """A symbolic link, or on Windows a directory junction (issue #1409: docs/PITFALLS.md suggests junctions for sharing .tools/.cache there, and is_symlink() is False for one)."""
    return path.is_symlink() or path.is_junction()


# Issue #1409: what busy_paths() returns when this system cannot show which folders processes are working in (Windows has neither lsof nor `ps -axo`).
UNSEEN = "running processes cannot be checked on this system"


def busy_paths() -> list[Path] | None:
    """Working directories and command lines of running processes (lsof and ps), to find worktrees something is running in; None when they cannot be seen,
    and then every worktree counts as one something may be running in."""
    if os.name == "nt":
        return None
    paths: list[Path] = []
    try:
        out = subprocess.run(["lsof", "-a", "-d", "cwd", "-Fn"], capture_output=True, text=True, timeout=60).stdout
        paths += [Path(line[1:]) for line in out.splitlines() if line.startswith("n/")]
    except (OSError, subprocess.TimeoutExpired):
        return None
    try:
        out = subprocess.run(["ps", "-axo", "command="], capture_output=True, text=True, timeout=30).stdout
        for line in out.splitlines():
            for token in line.split():
                if token.startswith("/"):
                    paths.append(Path(token.split("=", 1)[-1]))
    except (OSError, subprocess.TimeoutExpired):
        pass
    return paths


def inside(path: Path, root: Path) -> bool:
    try:
        path.resolve(strict=False).relative_to(root.resolve())
        return True
    except ValueError:
        return False


def is_ignored(worktree: Path, path: Path) -> bool:
    rel = os.path.relpath(path, worktree)
    return git(worktree, "check-ignore", "-q", "--", rel, check=False).returncode == 0


def last_activity(wt: Path) -> float:
    """The latest sign of work in a worktree: its last commit, or anything written in artifacts/ or a project's obj/ (a build, a check, a run)."""
    times = [float(git(wt, "log", "-1", "--format=%ct", check=False).stdout.strip() or 0)]
    for candidate in [wt / "artifacts", *(wt / "src").glob("*/obj"), *(wt / "tests").glob("*/obj")]:
        if candidate.exists() and not is_link(candidate):
            times.append(candidate.lstat().st_mtime)
            if candidate.is_dir():
                for child in candidate.iterdir():
                    try:
                        times.append(child.lstat().st_mtime)
                    except OSError:
                        pass
    return max(times)


def safe_target(wt: Worktree, path: Path) -> str | None:
    """Why a path must not be removed, or None when it may."""
    if is_link(path):
        return "a symbolic link"
    if not inside(path, wt.path):
        return "outside the worktree"
    if not is_ignored(wt.path, path):
        return "not ignored by Git (tracked or untracked work)"
    return None


def candidates(wt: Worktree, idle_days: float, days: float, pinned_pack: str | None, now: float) -> list[Item]:
    items: list[Item] = []
    idle = (now - last_activity(wt.path)) / 86400
    cutoff = now - days * 86400

    def add(category: str, path: Path, reason: str) -> None:
        if not path.exists() and not is_link(path):
            return
        why_not = safe_target(wt, path)
        if why_not:
            wt.notes.append(f"kept {path}: {why_not}")
            return
        items.append(Item(category, path, size_of(path), reason))

    if idle >= idle_days:
        for top in ("src", "tests", "tools"):
            base = wt.path / top
            if base.is_dir() and not is_link(base):
                for root, dirs, _ in os.walk(base, followlinks=False):
                    for d in list(dirs):
                        if d in ("bin", "obj"):
                            add("build", Path(root, d), f"build output; worktree idle {idle:.0f} days")
                            dirs.remove(d)
                        elif d == ".godot":
                            add("godot-cache", Path(root, d), f"Godot import cache; worktree idle {idle:.0f} days")
                            dirs.remove(d)

    artifacts = wt.path / "artifacts"
    if artifacts.is_dir() and not is_link(artifacts):
        for entry in sorted(artifacts.iterdir()):
            if entry.name in KEEP_IN_ARTIFACTS or entry.suffix == ".app" or "Latest" in entry.name or holds_document(entry):
                continue
            if newest_mtime(entry) < cutoff:
                add("artifacts", entry, f"untouched for {days:g}+ days")
        bots = artifacts / "bots"
        if bots.is_dir() and not is_link(bots):
            for entry in sorted(bots.iterdir()):
                if entry.is_dir() and entry.name.startswith("logs-") and newest_mtime(entry) < cutoff:
                    add("arena-logs", entry, f"per-game arena logs untouched for {days:g}+ days (results kept)")

    art = wt.path / ".cache" / "catalogue-art"
    if pinned_pack and art.is_dir() and not is_link(art) and not is_link(wt.path / ".cache"):
        for entry in sorted(art.iterdir()):
            if entry.suffix == ".zip" and entry.stem != pinned_pack:
                add("art-packs", entry, "an art pack version no longer pinned by content/catalogue-art-pack.json")
            elif entry.is_dir() and entry.name.startswith("download-") and newest_mtime(entry) < now - 86400:
                add("art-packs", entry, "a download that never finished")

    tools = wt.path / ".tools"
    if tools.is_dir() and not is_link(tools) and (tools / "dotnet").is_dir() and (tools / "godot").is_dir():
        downloads = tools / "downloads"
        if downloads.is_dir():
            for entry in sorted(downloads.iterdir()):
                add("installers", entry, "an installer archive for a tool that is installed")
    return items


def in_use(wt: Worktree, busy: list[Path] | None) -> str | None:
    """Why something may be running in the worktree, or None when nothing is."""
    if busy is None:
        return UNSEEN
    return "a process is running in it" if any(inside(b, wt.path) for b in busy) else None


def removable_worktree(wt: Worktree, idle_days: float, now: float, busy: list[Path] | None) -> str | None:
    """Why the whole worktree must stay, or None when it may be removed."""
    if wt.main:
        return "the main checkout"
    if why := in_use(wt, busy):
        return why
    if git(wt.path, "status", "--porcelain=v1", "--untracked-files=normal", check=False).stdout.strip():
        return "it has uncommitted or untracked work"
    if git(wt.path, "merge-base", "--is-ancestor", "HEAD", "origin/main", check=False).returncode != 0:
        return "its branch is not merged into origin/main (or has unpushed commits)"
    artifacts = wt.path / "artifacts"
    if artifacts.is_dir() and not is_link(artifacts) and any(holds_document(e) for e in artifacts.iterdir() if e.name not in KEEP_IN_ARTIFACTS):
        return "its artifacts/ folder holds a written document (.md, .docx, .pdf ...)"
    idle = (now - last_activity(wt.path)) / 86400
    if idle < idle_days:
        return f"active {idle:.0f} days ago"
    return None


def archive_arena_results(wt: Worktree, main: Path) -> int:
    bots = wt.path / "artifacts" / "bots"
    if not bots.is_dir() or is_link(bots):
        return 0
    target = main / "artifacts" / "arena-archive" / wt.path.name
    copied = 0
    for entry in bots.iterdir():
        if entry.is_file() and not is_link(entry) and (entry.name == "summary.txt" or entry.name.endswith(ARENA_RESULT_SUFFIXES)) and entry.stat().st_size < 20 * 1024 * 1024:
            target.mkdir(parents=True, exist_ok=True)
            shutil.copy2(entry, target / entry.name)
            copied += 1
    return copied


def unlink_symlinks(root: Path) -> int:
    """Unlinks every symbolic link or junction inside a worktree (the link only, never what it points to), so removing the worktree cannot reach through one."""
    count = 0
    for dirpath, dirs, files in os.walk(root, followlinks=False):
        for name in dirs + files:
            p = Path(dirpath, name)
            if is_link(p):
                p.unlink()
                count += 1
        dirs[:] = [d for d in dirs if not is_link(Path(dirpath, d))]
    return count


def remove(path: Path) -> None:
    if is_link(path):
        raise RuntimeError(f"refusing to remove a symbolic link: {path}")
    if path.is_dir():
        shutil.rmtree(path)  # rmtree never follows symbolic links inside the tree
    else:
        path.unlink()


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--delete", action="store_true", help="remove what is listed (default: dry run)")
    parser.add_argument("--days", type=float, default=14, help="age after which captures, logs and arena logs go (default 14)")
    parser.add_argument("--idle-days", type=float, default=14, help="inactivity after which a worktree's build output and caches go, and a merged worktree is removed (default 14)")
    parser.add_argument("--main", type=Path, default=Path(__file__).resolve().parent.parent, help="the main checkout (default: this script's)")
    parser.add_argument("--skip-fetch", action="store_true", help=argparse.SUPPRESS)
    parser.add_argument("--quiet", action="store_true", help="print only the totals")
    args = parser.parse_args(argv)
    main_dir = args.main.resolve()
    if git(main_dir, "rev-parse", "--is-inside-work-tree", check=False).returncode != 0:
        print(f"prune: {main_dir} is not a Git checkout; nothing done.", file=sys.stderr)
        return 2
    if not args.skip_fetch and git(main_dir, "fetch", "--quiet", "origin", "main", check=False).returncode != 0:
        print("prune: origin/main could not be fetched, so merged status cannot be evaluated; nothing done.", file=sys.stderr)
        return 2
    if git(main_dir, "rev-parse", "--verify", "--quiet", "origin/main", check=False).returncode != 0:
        print("prune: there is no origin/main; nothing done.", file=sys.stderr)
        return 2

    now = time.time()
    pinned = None
    pack_file = main_dir / "content" / "catalogue-art-pack.json"
    if pack_file.is_file():
        pinned = json.loads(pack_file.read_text(encoding="utf-8")).get("sha256")
    busy = busy_paths()
    worktrees = list_worktrees(main_dir)
    plan: list[Item] = []
    whole: list[tuple[Worktree, int]] = []
    for wt in worktrees:
        if not wt.path.is_dir():
            continue
        if (why := in_use(wt, busy)) and not wt.main:
            wt.notes.append(f"kept: {why}")
            continue
        why = removable_worktree(wt, args.idle_days, now, busy)
        if why is None:
            whole.append((wt, size_of(wt.path)))
            continue
        wt.notes.append(f"worktree kept: {why}")
        if wt.main and in_use(wt, busy):
            # The main checkout is usually in use; only its old artifacts, arena logs, art packs and installers are considered there, never its build output.
            plan += [i for i in candidates(wt, float("inf"), args.days, pinned, now) if i.category not in ("build", "godot-cache")]
        else:
            plan += candidates(wt, args.idle_days, args.days, pinned, now)

    mode = "REMOVED" if args.delete else "would remove"
    totals: dict[str, list[int]] = {}
    lines: list[str] = []
    for wt, size in whole:
        totals.setdefault("worktree", [0, 0])
        totals["worktree"][0] += 1
        totals["worktree"][1] += size
        lines.append(f"{mode:12} worktree     {size / 1048576:9.0f} MB  {wt.path}  (merged into origin/main, clean, idle {args.idle_days:g}+ days)")
    for item in plan:
        totals.setdefault(item.category, [0, 0])
        totals[item.category][0] += 1
        totals[item.category][1] += item.size
        lines.append(f"{mode:12} {item.category:12} {item.size / 1048576:9.0f} MB  {item.path}  ({item.reason})")

    if args.delete:
        log_dir = main_dir / "artifacts" / "prune"
        log_dir.mkdir(parents=True, exist_ok=True)
        log = (log_dir / "prune.log").open("a", encoding="utf-8")
        log.write(f"== {dt.datetime.now().isoformat(timespec='seconds')} prune --delete --days {args.days:g} --idle-days {args.idle_days:g}\n")
        for wt, _ in whole:
            archived = archive_arena_results(wt, main_dir)
            links = unlink_symlinks(wt.path)
            result = git(main_dir, "worktree", "remove", str(wt.path), check=False)
            ok = result.returncode == 0 and not os.path.lexists(wt.path)  # issue #1409: Git can report success and leave the folder behind
            refused = result.stderr.strip() or "the folder is still there"
            note = f"worktree {wt.path}: {'removed' if ok else 'Git refused: ' + refused}; {archived} arena result files archived, {links} links unlinked"
            log.write(note + "\n")
            if not ok:
                print("prune: " + note, file=sys.stderr)
        for item in plan:
            try:
                remove(item.path)
                log.write(f"{item.category} {item.size} {item.path}\n")
            except OSError as e:
                log.write(f"FAILED {item.category} {item.path}: {e}\n")
                print(f"prune: could not remove {item.path}: {e}", file=sys.stderr)
        git(main_dir, "worktree", "prune", check=False)
        log.close()

    if not args.quiet:
        for line in lines:
            print(line)
        for wt in worktrees:
            for note in wt.notes:
                if note.startswith("worktree kept") or note.startswith("kept:"):
                    print(f"  {wt.path.name}: {note}")
    print(f"\n{'Removed' if args.delete else 'Would remove'}:")
    for category, (count, size) in sorted(totals.items(), key=lambda kv: -kv[1][1]):
        print(f"  {category:12} {count:5} item(s) {size / 1073741824:8.2f} GB")
    print(f"  {'total':12} {sum(c for c, _ in totals.values()):5} item(s) {sum(s for _, s in totals.values()) / 1073741824:8.2f} GB")
    return 0


if __name__ == "__main__":
    sys.exit(main())
