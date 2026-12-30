#!/usr/bin/env python3
"""Highlander (issue #1556): split the Hard games of replays/index.json into a diagnosis set and a held-out fifth.

The held-out games are for measuring agreement with Mendon's moves later; nobody reads them while diagnosing.
The split is fixed by a rule, not a choice: within each of Mendon's Strongholds, games are ordered by
SHA-256 of "highlander-holdout:<name>.json" (the ending replays had when the rule was made) and every fifth one (ranks 0, 5, 10, ...) is held out, so the held-out
games spread across his decks. Games the bot won stay in the diagnosis set, since they are the only evidence of
what Conan does well. Games added to the corpus later are assigned by the same rule when the split is rebuilt
with --refresh; games already assigned keep their side.

    python3 tools/bots/highlander/holdout.py            # print the split
    python3 tools/bots/highlander/holdout.py --write    # write docs/bots/highlander/holdout.json
"""
import hashlib
import json
import sys
from collections import defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
INDEX = ROOT / "replays" / "index.json"
OUT = ROOT / "docs" / "bots" / "highlander" / "holdout.json"


# "Hard" was Conan until the ladder change of 2026-12-25 (PR #1686, docs/decisions/2026-12-22-bot-ladder-gideon.md) and is Highlander after it. The split and the
# benchmark are about games against Conan, so later games are left out. Export names carry the UTC time.
LADDER_CHANGE = "practice-20261225-101158"


def hard_games():
    data = json.loads(INDEX.read_text())
    games = data["games"] if isinstance(data, dict) else data
    return [g for g in games if (g.get("practice") or {}).get("botLevel") == "Hard" and g["file"] < LADDER_CHANGE]


def split(games, keep=None):
    keep = keep or {}
    groups = defaultdict(list)
    for g in games:
        groups[g["decks"][0]["stronghold"]].append(g)
    held = []
    for stronghold, members in sorted(groups.items()):
        members.sort(key=lambda g: hashlib.sha256(f"highlander-holdout:{Path(g['file']).stem}.json".encode()).hexdigest())
        rank = 0
        for g in members:
            if g["file"] in keep:
                if keep[g["file"]]:
                    held.append(g["file"])
                continue
            if g["winner"] == 1:
                continue  # the bot's wins stay in the diagnosis set
            if rank % 5 == 0:
                held.append(g["file"])
            rank += 1
    return sorted(held)


def main():
    games = hard_games()
    keep = {}
    if "--refresh" in sys.argv and OUT.exists():
        old = json.loads(OUT.read_text())
        keep = {f: True for f in old["heldOut"]} | {f: False for f in old["diagnosis"]}
    held = set(split(games, keep))
    record = {
        "rule": "Within each of Mendon's Strongholds, Hard games ordered by SHA-256 of 'highlander-holdout:<file>'; every fifth (ranks 0, 5, ...) of the games he won is held out; the bot's wins stay in the diagnosis set (tools/bots/highlander/holdout.py).",
        "heldOut": sorted(held),
        "diagnosis": sorted(g["file"] for g in games if g["file"] not in held),
    }
    print(f"{len(games)} Hard games: {len(record['diagnosis'])} diagnosis, {len(record['heldOut'])} held out")
    if "--write" in sys.argv or "--refresh" in sys.argv:
        OUT.parent.mkdir(parents=True, exist_ok=True)
        OUT.write_text(json.dumps(record, indent=1) + "\n")
        print(f"wrote {OUT.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
