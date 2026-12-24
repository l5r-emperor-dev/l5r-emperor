"""Audit the fixed intervention thresholds using frozen whole-Stronghold predictions."""
import argparse
from collections import Counter
import json
from pathlib import Path
import math

import fit
from stage0 import require, PASSES

def evaluate(features, frozen):
    rows = fit.load(features)
    folds = json.loads((frozen / "folds.json").read_text())
    full = json.loads((frozen / "model.json").read_text())
    original = json.loads((frozen / "scores.json").read_text())
    changes = {key: Counter() for key in ("both", "action", "battle")}
    for row in rows:
        ctx = row["context"]
        if ctx not in ("action", "battle"):
            continue
        options = row["options"]
        passes = [i for i, o in enumerate(options) if any("move." + t in o["f"] for t in PASSES)]
        if not passes or len(passes) == len(options):
            continue
        for label, model in (("cv", folds[row["fold"]]), ("fitted", full)):
            w = model[ctx]["weights"]
            scores = [sum(w.get(k, 0.) * x for k, x in o["f"].items()) for o in options]
            best = max(range(len(scores)), key=scores.__getitem__)
            if best not in passes:
                continue
            mass = [math.exp(s - scores[best]) for s in scores]
            act = 1 - sum(mass[i] for i in passes) / sum(mass)
            second = max((i for i in range(len(options)) if i not in passes), key=scores.__getitem__)
            for cutoff in (80, 90, 95):
                if act <= cutoff / 100:
                    continue
                a, b = options[best], options[second]
                for scope in ("both", ctx):
                    c = changes[scope]
                    for metric in fit.METRICS:
                        diff = int(b["accepted"] and b[metric]) - int(a["accepted"] and a[metric])
                        c[cutoff, label, metric] += diff
                        if metric == "hist":
                            c[cutoff, label, row["family"]] += diff
                            if row["type"] not in PASSES:
                                c[cutoff, label, "nonpass_matches"] += diff
                                c[cutoff, label, "false_passes"] -= 1
    require(original["cv"]["hist"] == 5907 and len(rows) == 10371, "unexpected model")
    for scope, c in changes.items():
        for t in (80, 90, 95):
            def value(k, label="cv"):
                return original[label][k] + c[t, label, k]
            family = all(r["hist"] + c[t, "cv", k] >= r["hard_hist"] for k, r in original["family"].items() if r["n"] >= 200)
            gap = value("hist", "fitted") - value("hist")
            ok = family and gap <= len(rows)*.05 and value("hist") > 5907 and value("nonpass_matches") > 3423
            print(scope, t, *map(value, fit.METRICS), value("nonpass_matches"), value("false_passes"),
                  value("hist", "fitted"), round(100*gap/len(rows), 3), family, ok)

if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("features", type=Path)
    parser.add_argument("frozen", type=Path)
    args = parser.parse_args()
    evaluate(args.features, args.frozen)
