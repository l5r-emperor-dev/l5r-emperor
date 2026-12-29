#!/usr/bin/env python3
"""Interim looks at two arena arms played in the fixed mixed order (issue #1740; run both with L5R_TOURN_SHUFFLE=1).

    python3 tools/bots/interim.py --baseline artifacts/bots/x-base --arm artifacts/bots/x-new [--looks 3]

A look counts the first third (two thirds, all) of the order, once both arms have finished every game in it, so a slow game is never left out. The rule is fixed before the run:
- clear result at any look: two-sided sign test on the games whose winner changed below 0.0221 (Pocock's constant for three looks, 5% overall);
- no difference to be shown, from the second look on: if the trend so far continued, the chance of a clear result at the end is below 10%.
Python standard library only.
"""
import argparse
import json
import math
from statistics import NormalDist

from merge_tournament import sign_test

POCOCK = 0.0221


def load(prefix):
    games = {}
    with open(prefix + ".games.jsonl", encoding="utf-8") as f:
        for line in f:
            try:
                g = json.loads(line)
            except json.JSONDecodeError:
                continue  # a line still being written
            games[f"{g['Deck0']}|{g['Deck1']}|{g['Seed']}|{g['ChallengerSeat']}"] = g
    return games


def chance(z, t):
    """The chance of a clear result at the end, given z at the fraction t of the games and the trend continuing."""
    n = NormalDist(); bound = n.inv_cdf(1 - POCOCK / 2); mean = z / math.sqrt(t); sd = math.sqrt(1 - t)
    return 1 - n.cdf((bound - mean) / sd) + n.cdf((-bound - mean) / sd)


def verdict(gained, lost, look, looks):
    p = sign_test(gained, gained + lost)[1] if gained + lost else 1.0
    if p < POCOCK:
        return p, "STOP: the arm is " + ("stronger" if gained > lost else "weaker")
    if look == looks:
        return p, "END: no clear difference"
    c = chance((gained - lost) / math.sqrt(max(1, gained + lost)), look / looks)
    return p, f"STOP: no difference to be shown (chance of a clear result {100 * c:.0f}%)" if look >= 2 and c < 0.10 else f"continue (chance of a clear result {100 * c:.0f}%)"


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--baseline", required=True); ap.add_argument("--arm", required=True); ap.add_argument("--looks", type=int, default=3)
    a = ap.parse_args()
    order = open(a.baseline + ".order.txt", encoding="utf-8").read().splitlines()
    if order != open(a.arm + ".order.txt", encoding="utf-8").read().splitlines():
        raise SystemExit("error: the arms were not played in the same order")
    base, arm = load(a.baseline), load(a.arm)
    won = lambda g: g["Winner"] == g["ChallengerSeat"]
    print(f"finished: {len(base)} and {len(arm)} of {len(order)}")
    for look in range(1, a.looks + 1):
        part = order[:round(len(order) * look / a.looks)]
        missing = sum(k not in base or k not in arm for k in part)
        if missing:
            print(f"look {look}: {missing} of {len(part)} games not finished in both"); break
        both = [k for k in part if base[k]["Winner"] is not None and arm[k]["Winner"] is not None]
        gained = sum(won(arm[k]) and not won(base[k]) for k in both); lost = sum(won(base[k]) and not won(arm[k]) for k in both)
        p, says = verdict(gained, lost, look, a.looks)
        print(f"look {look}: {len(both)} of {len(part)} games decided in both; won {sum(won(base[k]) for k in both)} and {sum(won(arm[k]) for k in both)}; +{gained} / -{lost}, p = {p:.3f}: {says}")
        if says.startswith("STOP"):
            break


if __name__ == "__main__":
    main()
