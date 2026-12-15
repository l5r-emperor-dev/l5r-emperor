#!/usr/bin/env python3
"""Highlander (issue #1556): how many replays before play heuristics fitted on Mendon's games stop being deck-specific.

Two modes.

    python3 tools/bots/highlander/benchmark.py --measure <positions dir>

measures it. For three of Mendon's common decisions (declare an attack or not; buy a Personality or a Holding; assign
defenders or none), a simple heuristic (a logistic model over the 23 card-agnostic ValueModel features of his own view) is
fitted on his diagnosis-set games and scored two ways:
  - across decks: fitted on the games of his other Strongholds, scored on each Stronghold left out in turn;
  - within decks: fitted on every other game, the left-out Stronghold's other games included, scored on one game at a time.
The gap between the two is how deck-specific the heuristic is. The learning curve refits the across-deck score with
fewer training games, to show whether more games still help. Results go to docs/bots/highlander/benchmark.json.

    python3 tools/bots/highlander/benchmark.py

reports the corpus against that measurement (for the upload-replays skill): Hard games, Mendon's decks and Strongholds,
the Strongholds with fewer than 10 games, and the target.
"""
import json
import math
import random
import sys
from collections import Counter, defaultdict
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
RESULT = ROOT / "docs" / "bots" / "highlander" / "benchmark.json"
PER_DECK = 10
FEATURES = ["turn", "active", "favor", "prov", "last", "units", "unbowed", "pers", "honor", "honorHigh", "dishonor", "hand", "gold",
            "oProv", "oLast", "oUnits", "oUnbowed", "oPers", "oHonor", "oHonorHigh", "oDishonor", "oHand", "oGold"]


def decisions(src):
    """Mendon's (seat 0) decisions of three kinds, as (game, stronghold, kind, features, label)."""
    out = []
    for path in sorted(Path(src).glob("*.jsonl")):
        lines = [json.loads(l) for l in path.open()]
        header = lines[0]
        for r in lines[1:]:
            if r.get("seat") != 0 or r.get("forced", True):
                continue
            x = [r["f"][k] for k in FEATURES]
            if r["phase"] == "AttackDeclaration":
                out.append((header["game"], header["humanStronghold"], "attack", x, int(r["type"] == "declareAttack")))
            elif r["type"] == "purchase" and r.get("cardType") in ("Personality", "Holding"):
                out.append((header["game"], header["humanStronghold"], "buy", x, int(r["cardType"] == "Personality")))
            elif r["type"] == "assignDefense":
                out.append((header["game"], header["humanStronghold"], "defend", x, int("assign=" in r["played"])))
    return out


def fit(rows, epochs=300, rate=0.1, l2=0.01):
    """Logistic regression by gradient descent on standardised features."""
    n = len(rows[0][0])
    mean = [sum(r[0][j] for r in rows) / len(rows) for j in range(n)]
    sd = [math.sqrt(sum((r[0][j] - mean[j]) ** 2 for r in rows) / len(rows)) or 1.0 for j in range(n)]
    data = [([(r[0][j] - mean[j]) / sd[j] for j in range(n)], r[1]) for r in rows]
    w, b = [0.0] * n, 0.0
    for _ in range(epochs):
        gw, gb = [0.0] * n, 0.0
        for x, y in data:
            z = b + sum(wi * xi for wi, xi in zip(w, x))
            p = 1 / (1 + math.exp(-max(-30, min(30, z))))
            for j in range(n):
                gw[j] += (p - y) * x[j]
            gb += p - y
        w = [wi - rate * (g / len(data) + l2 * wi) for wi, g in zip(w, gw)]
        b -= rate * gb / len(data)
    return lambda x: int(b + sum(wi * (xi - m) / s for wi, xi, m, s in zip(w, x, mean, sd)) > 0)


def accuracy(model, rows):
    return sum(model(x) == y for x, y in rows) / len(rows) if rows else float("nan")


def measure(src):
    rows = decisions(src)
    result = {"positions": src, "kinds": {}}
    rng = random.Random(1556)
    for kind in ("attack", "buy", "defend"):
        data = [r for r in rows if r[2] == kind]
        if len(data) < 40:
            continue
        decks = sorted({r[1] for r in data})
        games = sorted({r[0] for r in data})
        majority = max(Counter(r[4] for r in data).values()) / len(data)
        across, within = [], []
        for deck in decks:
            test = [(r[3], r[4]) for r in data if r[1] == deck]
            train = [(r[3], r[4]) for r in data if r[1] != deck]
            if len(set(y for _, y in train)) > 1:
                across.append((accuracy(fit(train), test), len(test)))
        for game in games:
            test = [(r[3], r[4]) for r in data if r[0] == game]
            train = [(r[3], r[4]) for r in data if r[0] != game]
            if len(set(y for _, y in train)) > 1:
                within.append((accuracy(fit(train), test), len(test)))
        weighted = lambda pairs: sum(a * n for a, n in pairs) / sum(n for _, n in pairs) if pairs else float("nan")
        if not across or not within:
            print(f"{kind}: {len(data)} decisions, too little variety to fit")
            continue
        curve = []
        for size in (10, 20, 40, 60, 80, 100, 10_000):
            scores = []
            for deck in decks:
                pool = sorted({r[0] for r in data if r[1] != deck})
                if size < len(pool):
                    pool = rng.sample(pool, size)
                train = [(r[3], r[4]) for r in data if r[0] in pool]
                test = [(r[3], r[4]) for r in data if r[1] == deck]
                if len(set(y for _, y in train)) > 1:
                    scores.append((accuracy(fit(train), test), len(test)))
            used = min(size, len(games))
            if scores:
                curve.append({"trainingGames": used, "acrossDecks": round(weighted(scores), 3)})
            if size >= len(games):
                break
        result["kinds"][kind] = {
            "decisions": len(data), "games": len(games), "strongholds": len(decks), "majority": round(majority, 3),
            "acrossDecks": round(weighted(across), 3), "withinDecks": round(weighted(within), 3),
            "gap": round(weighted(within) - weighted(across), 3), "curve": curve,
        }
        k = result["kinds"][kind]
        print(f"{kind}: {k['decisions']} decisions in {k['games']} games, {k['strongholds']} Strongholds; majority {k['majority']}, across decks {k['acrossDecks']}, within decks {k['withinDecks']}, gap {k['gap']}")
        print("   curve: " + ", ".join(f"{c['trainingGames']}g {c['acrossDecks']}" for c in curve))
    if RESULT.exists() and "target" in (old := json.loads(RESULT.read_text())):
        result["target"] = old["target"]  # the target is a judgement written from the measurement; a new measurement does not erase it
    RESULT.parent.mkdir(parents=True, exist_ok=True)
    RESULT.write_text(json.dumps(result, indent=1) + "\n")
    print(f"wrote {RESULT.relative_to(ROOT)}")


def report():
    data = json.loads((ROOT / "replays" / "index.json").read_text())
    games = [g for g in data["games"] if (g.get("practice") or {}).get("botLevel") == "Hard"]
    strongholds = Counter(g["decks"][0]["stronghold"] for g in games)
    decks = Counter((g.get("practice") or {}).get("yourDeck") for g in games)
    target = json.loads(RESULT.read_text()).get("target", {}) if RESULT.exists() else {}
    games_needed, decks_needed = target.get("games", 300), target.get("strongholds", 30)
    thin = sorted((n, s) for s, n in strongholds.items() if n < PER_DECK)
    print(f"Highlander replay benchmark: {len(games)} Hard games (target {games_needed}), {len(strongholds)} of Mendon's Strongholds (target {decks_needed}), {len(decks)} named decks")
    print(f"  Strongholds with fewer than {PER_DECK} Hard games: " + (", ".join(f"{s} {n}" for n, s in thin) if thin else "none"))
    if target.get("why"):
        print(f"  basis: {target['why']}")
    short = max(0, games_needed - len(games)), max(0, decks_needed - len(strongholds))
    print(f"  still needed: {short[0]} games, {short[1]} more Strongholds" if any(short) else "  the corpus meets the benchmark")


if __name__ == "__main__":
    if "--measure" in sys.argv:
        measure(sys.argv[sys.argv.index("--measure") + 1])
    else:
        report()
