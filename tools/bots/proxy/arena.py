#!/usr/bin/env python3
"""Summarise the registered Proxy speed, behaviour and paired strength samples."""
import argparse
import json
import math
from collections import Counter
from itertools import zip_longest
from pathlib import Path
from statistics import mean, median

from stage0 import ROOT, one_sided_limit, require

# Section 4, exactly as supplied. No trial value can replace a reference.
REFERENCES = {
    "Ahead passes": (.265, .516),
    "Battle cards with no Province result": (.57, .25),
    "Hand at turn 10": (4., 5.6),
    "Personalities at turn 8": (1.9, 3.3),
    "Units lost per game": (4.25, 1.22),
}


def references(records, wins_only=True):
    seats = [r["Measures"][0] for r in records]
    # The historical hand and loss counts came from Hard losses. Preserve that
    # condition, and also display the entire sample for selection-bias diagnosis.
    wins = [r["Measures"][0] for r in records if r["Game"]["Winner"] == 0] if wins_only else seats

    def total(field):
        return sum(s[field] for s in seats)

    def reached(sample, field):
        values = [s[field] for s in sample if s[field] is not None]
        return sum(values), len(values)

    counts = [(total("Passes"), total("Ahead")), (total("NoResult"), total("Cards")),
              reached(wins, "Hand"), reached(seats, "Personalities"), reached(wins, "UnitsLost")]
    closer = 0
    for (name, (hard, human)), (n, d) in zip(REFERENCES.items(), counts, strict=True):
        require(d > 0, f"no denominator for {name}")
        value = n / d
        # A tie at the midpoint does not count. Compare in integer thousandths.
        yes = (2000*n - round(1000*(hard+human))*d) * (human-hard) > 0
        closer += yes
        print(f"{name:37s} {n}/{d} = {value:.5f}  Hard {hard} Mendon {human}  closer {yes}")
    return closer


def rate(name, wins, n):
    require(n > 0, "no decided games")
    p, z = wins/n, 1.96
    center = (p + z*z/(2*n)) / (1 + z*z/n)
    half = z*math.sqrt(p*(1-p)/n + z*z/(4*n*n)) / (1 + z*z/n)
    print(f"{name} {wins}/{n} ({100*p:.2f}%), descriptive Wilson {100*(center-half):.2f}–{100*(center+half):.2f}%")


def paired(games, control):
    require(games.keys() == control.keys(), "mismatched seeds or seats")
    flips = Counter()
    for k, g in games.items():
        b = control[k]
        require((g["Deck0"], g["Deck1"]) == (b["Deck0"], b["Deck1"]), "changed deck pair")
        if g["Winner"] is not None and b["Winner"] is not None:
            flips[g["Winner"] == g["ChallengerSeat"], b["Winner"] == b["ChallengerSeat"]] += 1
    w, l = flips[True, False], flips[False, True]
    n = w + l
    p = min(1., 2 * sum(math.comb(n, i) for i in range(min(w, l)+1)) / (1 << n))
    print(f"Paired flips +{w} -{l} across {sum(flips.values())} jointly decided, two-sided exact sign p={p:.7g}")


def audit(games):
    n = changed = winners = timed = 0
    for (seed, seat), g in games.items():
        if seat:
            continue
        n += 1
        b = games[seed, 1]
        a1, a2 = g["Audit"], b["Audit"]
        require(a1["Commands"] and a2["Commands"], "missing command audit")
        winners += g["Winner"] != b["Winner"]
        if a1["Commands"] != a2["Commands"] or a1["FinalDigest"] != a2["FinalDigest"]:
            changed += 1
            first = next((p for p in zip_longest(a1["Commands"], a2["Commands"]) if p[0] != p[1]), None)
            if first and one_sided_limit(first, (a1, a2)):
                timed += 1
            else:
                print("Investigate mirror", seed, first)
    print(f"A/A {n} pairs, {changed} differed, {timed} at one-sided timeout, {winners} changed winner")
    return changed, timed


def outcomes(name, games):
    scored = [g for g in games.values() if g["Winner"] is not None]
    wins = sum(g["Winner"] == g["ChallengerSeat"] for g in scored)
    rate(name, wins, len(scored))
    print("Elapsed seconds, mean and median", round(mean(g["Seconds"] for g in games.values()), 3),
          round(median(g["Seconds"] for g in games.values()), 3))
    print("Refusals", sum(g["Refused"] for g in games.values()), "outcomes", dict(Counter(g["Reason"] for g in games.values())))
    for g in games.values():
        if g["Error"] or g["Winner"] is None:
            print("Flagged", g["Seed"], g["ChallengerSeat"], g["Reason"], g["Error"])
    return wins, len(scored)


def behaviour(directory, block, pilot):
    split = json.loads((ROOT / "docs/bots/highlander/holdout.json").read_text())
    names = sorted(split["diagnosis"])
    require(len(names) == 124 and not set(names).intersection(split["heldOut"]), "changed diagnosis cohort")
    trials, mirror, control = [], {}, {}
    for i, file in enumerate(names):
        seed = 1_000_000 + 10_000 * block + i
        for label, seat, arm in (("a", 0, "hard"), ("b", 1, "hard"), ("test", 0, pilot)):
            record = json.loads((directory / f"{i:03d}-{label}.json").read_text())
            g = record["Game"]
            require(record["File"] == file and record["Pilot"] == arm and g["Seed"] == seed
                    and g["ChallengerSeat"] == seat and len(record["Measures"]) == 2, "wrong sample")
            if label == "test":
                trials.append(record)
            else:
                mirror[seed, seat] = g
                if seat == 0:
                    control[seed, seat] = g
    games = {(r["Game"]["Seed"], 0): r["Game"] for r in trials}
    outcomes("Hard mirror", mirror)
    audit(mirror)
    outcomes(pilot, games)
    paired(games, control)
    require(all(g["Winner"] is not None and not g["Error"] for g in games.values()),
            "incomplete trial, investigate before interpreting behaviour")
    score = references(trials)
    print("1B", score, "of 5. All-game sensitivity including losses follows.")
    references(trials, wins_only=False)
    return score >= 4


def tournament(directory, block, arm, offsets):
    rows = json.loads((directory / (arm + ".json")).read_text())["games"]
    games = {(r["Seed"], r["ChallengerSeat"]): r for r in rows}
    pairs = {(i, (i + offset) % 19) for i in range(19) for offset in offsets}
    expected = {(1_000_000 + 10_000 * block + 18*i + j - int(j > i), seat)
                for i, j in pairs for seat in (0, 1)}
    require(len(games) == len(rows) and games.keys() == expected, f"unexpected {arm} schedule")
    return games


def speed(directory, block):
    times = {}
    ok = True
    for arm in ("contender", "proxy"):
        games = tournament(directory, block, arm, (1, 5))
        ok &= audit(games)[0] == 0
        ok &= all(not g["Error"] and g["Winner"] is not None for g in games.values())
        times[arm] = mean(g["Seconds"] for g in games.values())
        print(arm, len(games), "games, seconds per game", times[arm], "turns", mean(g["Turn"] for g in games.values()))
    ratio = times["proxy"] / times["contender"]
    print("Speed ratio", ratio)
    return ok and ratio <= 1.5


def strength(directory, block, pilot):
    games = {arm: tournament(directory, block, arm, range(1, 19)) for arm in ("hard", "proxy", pilot)}
    outcomes("Hard mirror", games["hard"])
    audit(games["hard"])
    for arm in ("proxy", pilot):
        wins, n = outcomes(arm, games[arm])
        paired(games[arm], games["hard"])
    return len(games[pilot]) >= 660 and 100*wins >= 65*n


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("part", choices=("speed", "behaviour", "strength"))
    parser.add_argument("directory", type=Path)
    parser.add_argument("block", type=int)
    parser.add_argument("--pilot", default="proxysearch")
    args = parser.parse_args()
    passed = (speed(args.directory, args.block) if args.part == "speed" else
              behaviour(args.directory, args.block, args.pilot) if args.part == "behaviour" else
              strength(args.directory, args.block, args.pilot))
    if not passed:
        raise SystemExit(1)
