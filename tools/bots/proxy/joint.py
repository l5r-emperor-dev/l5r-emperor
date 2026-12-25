"""Fit one conditional distribution with separate opportunity and target terms."""
import argparse
from collections import Counter
from concurrent.futures import ProcessPoolExecutor
import json
from math import log2
from pathlib import Path

import fit
from stage0 import require


def group(f):
    def kind(prefix):
        return next((k[len(prefix):] for k in f if k.startswith(prefix)), "-")
    source = next((k[7:] for k in f if k.startswith("source.") and k[7].isupper()), "-")
    return kind("move.") + "/" + kind("effect.") + "/" + source


def augment(options):
    if len(options) < 2:
        return
    groups = [group(o["f"]) for o in options]
    counts = Counter(groups)
    for o, label in zip(options, groups, strict=True):
        f = o["f"]
        verb, effect, _ = label.split("/")
        if verb in ("pass", "passAllBattles"):
            f["menu.groups"] = log2(len(counts))
            continue
        def put(key, value):
            if value:
                f[key] = value
        size = log2(counts[label])
        put("pool.size", size)
        put("pool." + verb, size)
        put("group." + label, 1)
        op = effect if effect != "-" else verb
        for key in ("target.force", "target.bowed", "target.load", "target.cost", "target.chi",
                    "target.focus", "target.answers", "target.ready", "friendly", "cost", "free",
                    "source.force", "source.focus", "base.first", "base.rank", "from.hand", "reused"):
            put("within." + op + "." + key, f.get(key))
        for key in ("blocks.buy", "exhausts", "hand.full", "equip.full", "spend.ahead",
                    "spend.ends", "spend.zero", "turns.battle", "neutralise", "owns.turn." + verb):
            put("use." + op + "." + key, f.get(key))


def init(features):
    fit.DATA.clear()
    for r in fit.load(features):
        if r["context"] in ("action", "battle"):
            augment(r["options"])
            fit.DATA[r["context"]].append(r)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for key in ("features", "frozen", "out"):
        parser.add_argument(key, type=Path)
    parser.add_argument("--l2", type=float, choices=(16., 64.), default=16.)
    args = parser.parse_args()
    models = json.loads((args.frozen / "folds.json").read_text())
    models[None] = json.loads((args.frozen / "model.json").read_text())
    with ProcessPoolExecutor(max_workers=5, initializer=init, initargs=(args.features,)) as pool:
        for fold, result in pool.map(fit.train, [(name, args.l2) for name in models]):
            models[fold].update(result)
            print(fold, {k: v["iterations"] for k, v in result.items()}, flush=True)
    rows = fit.load(args.features)
    require(len(rows) == 10371 and {r["fold"] for r in rows} == set(models) - {None}, "changed cohort")
    for r in rows:
        if r["context"] in ("action", "battle"):
            augment(r["options"])
    args.out.mkdir(parents=True, exist_ok=True)
    ok = fit.report(rows, models, args.out, True)
    cv = json.loads((args.out / "scores.json").read_text())["cv"]
    print("eligible", ok and cv["hist"] > 5907 and cv["nonpass_matches"] > 3423)


if __name__ == "__main__":
    main()
