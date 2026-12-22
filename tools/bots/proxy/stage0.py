#!/usr/bin/env python3
"""Audit the two fixed Stage 0 runs. Run from the repository root with the results directory as argument."""
import argparse
import json
import math
from collections import Counter, defaultdict
from itertools import zip_longest
from pathlib import Path
from statistics import median

ROOT = Path(__file__).resolve().parents[3]
PASSES = {"pass", "passAllBattles"}


def require(ok, message):
    if not ok:
        raise ValueError(message)


def replay_scores(directory):
    split = json.loads((ROOT / "docs/bots/highlander/holdout.json").read_text())
    files = set(split["diagnosis"])
    require(not files.intersection(split["heldOut"]), "diagnosis and holdout overlap")
    index = {g["file"]: g for g in json.loads((ROOT / "replays/index.json").read_text())["games"]}
    paths = {p.stem + ".json": p for p in directory.glob("*.jsonl")}
    require(paths.keys() == files, f"expected only the {len(files)} diagnosis games, got {len(paths)}")
    scores = defaultdict(Counter)
    totals = Counter()
    problems = []
    for name in sorted(files):
        h, *rows, end = map(json.loads, paths[name].read_text().splitlines())
        game = index[name]
        require(h["header"] and h["game"] == name and h["botLevel"] == "Hard" and h["search"], name)
        require(end["footer"] and end["refused"] == 0 and len(rows) == h["commands"] == game["commands"], name)
        require(all(i == r["i"] for i, r in enumerate(rows)), name)
        pair = game.get("reverified") or {}
        matched = end["digest"] == end["finalDigest"]
        reverified = end["digest"] == pair.get("replayed") and end["finalDigest"] == pair.get("recorded")
        if (end["winner"] != game["winner"] or end["turn"] != game["turns"] or not end["digest"]
                or not (matched or reverified)):
            problems.append(name)
        totals.update(games=1, decisions=len(rows), searched=end["searched"], over=end["overLimit"],
                      reverified=int(not matched and reverified))
        for row in rows:
            if row["seat"] or row["forced"]:
                continue
            raw = row["agree"]
            historical = raw or (row["type"] in PASSES and row["hardType"] in PASSES)
            require(not historical or row["equivalent"], f"{name} lost a previously equivalent answer")
            for key in ("all", row["type"]):
                scores[key].update(n=1, raw=int(raw), historical=int(historical), equivalent=int(row["equivalent"]))
    print("Replay totals", dict(totals), "mismatches", problems)
    print("Human decision  n  raw  historical  equivalent")
    for key, counts in sorted(scores.items(), key=lambda x: -x[1]["n"]):
        n = counts["n"]
        print(key, n, *(f"{counts[k]} ({100*counts[k]/n:.2f}%)" for k in ("raw", "historical", "equivalent")))
    require(not problems and abs(scores["all"]["historical"] / scores["all"]["n"] - .428) <= .02,
            "investigate the replay reproduction before modelling")


def one_sided_limit(first, traces):
    """Find a fallback for exactly one copy at the first differing version and seat."""
    if not all(first):
        return None
    version, seat, _ = first[0].split()
    if first[1].split()[:2] != [version, seat]:
        return None
    matches = [(i, entry) for i, trace in enumerate(traces) for entry in trace["Fallbacks"]
               if entry.startswith(seat + " ") and f" {version} " in entry and "over the limit" in entry]
    return matches[0] if len(matches) == 1 else None


def mirror_scores(path):
    rows = json.loads(path.read_text())["games"]
    pairs = defaultdict(dict)
    decks = defaultdict(Counter)
    require(len(rows) == 152, "not the registered sample")
    # The pool lists 18 opponents per deck, in pool order with the pilot itself omitted.
    expected = set()
    for i in range(19):
        for offset in (1, 5, 9, 13):
            j = (i + offset) % 19
            expected.add(131000000 + 18*i + j - int(j > i))
    require({g["Seed"] for g in rows} == expected, "unexpected block or cyclic pair selection")
    for g in rows:
        seed, seat = g["Seed"], g["ChallengerSeat"]
        require(seat in (0, 1), "unexpected seat")
        require(seat not in pairs[seed] and g.get("Audit") and g["Audit"]["Commands"], "duplicate or unaudited game")
        pairs[seed][seat] = g
        decks[g[f"Deck{seat}"]].update(games=1, decided=int(g["Winner"] is not None), won=int(g["Winner"] == seat))
    require(len(decks) == 19 and all(d["games"] == 8 for d in decks.values()), "unbalanced deck schedule")
    require(len(pairs) == 76 and all(len(p) == 2 for p in pairs.values()), "missing pairs")
    different = []
    limits = 0
    for seed, pair in sorted(pairs.items()):
        a, b = pair[0], pair[1]
        diff = [k for k in ("Deck0", "Deck1", "Winner", "Reason", "Turn", "Honor", "ProvincesLeft",
                            "Personalities", "Actions", "Refused", "Error") if a[k] != b[k]]
        ta, tb = a["Audit"], b["Audit"]
        require(ta["FinalDigest"] and tb["FinalDigest"], "missing final digest")
        hit = None
        if ta["FinalDigest"] != tb["FinalDigest"]:
            diff.append("final state")
        if ta["Commands"] != tb["Commands"]:
            first = next((x, y) for x, y in zip_longest(ta["Commands"], tb["Commands"]) if x != y)
            hit = one_sided_limit(first, (ta, tb))
            diff.append(f"first unequal commands {first}")
        if diff:
            different.append(seed)
            if hit:
                limits += 1
                print("Divergence", seed, diff, "fallback in copy", *hit)
            else:
                print("Divergence", seed, diff, "inspect both traces", ta["Fallbacks"], tb["Fallbacks"])
    decided = [g for g in rows if g["Winner"] is not None]
    n = len(decided)
    require(n, "no decided games")
    wins = sum(g["Winner"] == g["ChallengerSeat"] for g in decided)
    p, z = wins / n, 1.96
    center = (p + z*z/(2*n)) / (1 + z*z/n)
    half = z*math.sqrt(p*(1-p)/n + z*z/(4*n*n)) / (1 + z*z/n)
    turns = sorted(g["Turn"] for g in decided)
    print(f"Hard {wins}/{n} ({100*p:.2f}%), descriptive Wilson {100*(center-half):.2f}–{100*(center+half):.2f}%")
    print("Different pairs", len(different), "fallbacks", sum(len(g["Audit"]["Fallbacks"]) for g in rows),
          "refusals", sum(g["Refused"] for g in rows))
    print("First differing command had one search fallback", limits, "winner changed",
          sum(pair[0]["Winner"] != pair[1]["Winner"] for pair in pairs.values()))
    print("Turns median", median(turns), "p90", turns[math.ceil(.9*n)-1], "outcomes", dict(Counter(g["Reason"] for g in rows)))
    for deck, counts in sorted(decks.items()):
        print(deck, dict(counts))
    errors = [(g["Seed"], g["Reason"], g["Error"]) for g in rows if g["Error"] or g["Winner"] is None]
    print("Flagged games", errors)
    require(abs(p - .5) <= .02 and not different and not errors, "investigate mirror discrepancies before modelling")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--part", choices=("replay", "mirror"))
    args = parser.parse_args()
    if args.part != "mirror":
        replay_scores(args.directory / "positions")
    if args.part != "replay":
        mirror_scores(args.directory / "mirror.json")
