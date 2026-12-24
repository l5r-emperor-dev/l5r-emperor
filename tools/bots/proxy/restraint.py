#!/usr/bin/env python3
"""Explain pass predictions on frozen out-of-fold menus. No policy selection or arena input."""
import argparse
import json
import math
from collections import Counter
from pathlib import Path

import fit
from stage0 import PASSES, require


def passes(option):
    return any("move." + kind in option["f"] for kind in PASSES)


def pass_probability(options, weights):
    scores = [sum(weights.get(k, 0.) * v for k, v in o["f"].items()) for o in options]
    high = max(scores)
    mass = [math.exp(s - high) for s in scores]
    return sum(m for m, o in zip(mass, options, strict=True) if passes(o)) / sum(mass)


def report(features, predictions, positions):
    rows = fit.load(features)
    folds = json.loads((predictions / "folds.json").read_text())
    selections = list(map(json.loads, (predictions / "predictions.jsonl").read_text().splitlines()))
    groups = {name: Counter() for name in ("All", "Action", "Battle", "Ahead", "Ahead, acted", "Ahead, used Strategy")}
    previous = None
    for row, choice in zip(rows, selections, strict=True):
        name, i = row["game"], row["i"]
        require((name, i) == (choice["game"], choice["i"]), "prediction order differs from export")
        if name != previous:
            path = positions / Path(name).with_suffix(".jsonl")
            header, *commands, _ = map(json.loads, path.read_text().splitlines())
            require(name == header["game"], "position file mismatch")
            previous = name
        command = commands[i]
        require(command["i"] == i and command["seat"] == 0 and not command["forced"]
                and command["type"] == row["type"], "wrong command")
        options = row["options"]
        selected = options[choice["pick"]]
        human = row["type"] in PASSES
        if len(options) == 1:
            # A single proposal has no feature matrix. It can only be identified
            # here if it is the recorded command (including a synonym for pass).
            require(selected["hist"], "unknown singleton")
            predicted, probability = human, float(human)
        else:
            predicted = passes(selected)
            probability = pass_probability(options, folds[row["fold"]][row["context"]]["weights"])
        counts = dict(n=1, recorded=human, hard_pass=command["hardType"] in PASSES, expected=probability,
                      first_pass=predicted, false_pass=predicted and not human,
                      minority_pass=predicted and probability < .5, refused=not selected["accepted"],
                      hard_matches=row["hard"]["hist"], matches=selected["hist"] and selected["accepted"])
        groups["All"].update(counts)
        if row["context"] == "action":
            groups["Action"].update(counts)
        if (command["phase"] != "Battle" or row["context"] in ("duel", "focus")
                or row["type"] not in PASSES | {"useAbility", "playStrategy", "equip"}):
            continue
        groups["Battle"].update(counts)
        if any("stop.ahead" in opt["f"] or "spend.ahead" in opt["f"] for opt in options):
            groups["Ahead"].update(counts)
            if not human:
                groups["Ahead, acted"].update(counts)
                if command["cardType"] == "Strategy":
                    groups["Ahead, used Strategy"].update(counts)
    require(groups["Ahead"]["n"] == 895 and groups["Ahead"]["recorded"] == 462, "lost reference cohort")
    for name, counts in groups.items():
        print(name, dict(counts))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("features", type=Path)
    parser.add_argument("predictions", type=Path)
    parser.add_argument("positions", type=Path)
    args = parser.parse_args()
    report(args.features, args.predictions, args.positions)
