"""Gideon #1633. Fit only the decision to act, retaining each corresponding frozen fold."""
import argparse
from concurrent.futures import ProcessPoolExecutor
import json
from pathlib import Path

import fit
from stage0 import PASSES, require


def train(job):
    omit, context, l2, menus = job
    names, examples = {}, []
    for fold, features, action in menus:
        if fold == omit:
            continue
        xs = [(names.setdefault(k, len(names)), x) for k, x in features.items()]
        examples.append(([[], xs], int(action)))
    require(len(examples) >= 60, "too few opportunities")
    w, steps = fit.fit(examples, len(names), l2)
    return omit, context, {k: w[i] for k, i in names.items()}, steps


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    for key in ("features", "frozen", "out"):
        parser.add_argument(key, type=Path)
    parser.add_argument("--l2", type=float, choices=(8., 32.), default=8.)
    args = parser.parse_args()
    rows = fit.load(args.features)
    models = json.loads((args.frozen / "folds.json").read_text())
    require(len(rows) == 10371 and len(models) == 16 and {r["fold"] for r in rows} == set(models),
            "expected original Strongholds and cohort")
    models[None] = json.loads((args.frozen / "model.json").read_text())
    jobs = []
    for context in ("action", "battle"):
        menus = [(r["fold"], menu[1], r["type"] not in PASSES) for r in rows
                 if r["context"] == context and (menu := fit.intervention_features(r["options"]))]
        print(context, len(menus), flush=True)
        jobs.extend((fold, context, args.l2, menus) for fold in models)
    with ProcessPoolExecutor(max_workers=5) as pool:
        for fold, context, weights, steps in pool.map(train, jobs):
            models[fold][context]["intervention"] = weights
            print(fold, context, steps, flush=True)
    for mode in ("majority", "conservative"):
        for model in models.values():
            for context in ("action", "battle"):
                model[context]["conservative"] = mode == "conservative"
        path = args.out / mode
        path.mkdir(parents=True, exist_ok=True)
        ok = fit.report(rows, models, path, True)
        cv = json.loads((path / "scores.json").read_text())["cv"]
        print(mode, "eligible", ok and cv["hist"] > 5907 and cv["nonpass_matches"] > 3423, flush=True)


if __name__ == "__main__":
    main()
