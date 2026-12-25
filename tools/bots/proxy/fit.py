#!/usr/bin/env python3
"""Stage 1A. Leave each human Stronghold out of every part of estimation.

Run from the root with a proxy-export directory. Python 3.12+, standard library.
The separate full-data fit is for deployment and the overfitting diagnostic only.
"""
import argparse
import json
import math
from collections import Counter, defaultdict
from concurrent.futures import ProcessPoolExecutor
from math import exp, log, sumprod
from pathlib import Path

from stage0 import ROOT, require

FLOOR = log(1e-12)
METRICS = ("raw", "hist", "eq")
TEMPERATURES = (1, 5, 10, 20, 50, 100, 200, 500, 1000, 1_000_000)


def load(directory):
    split = json.loads((ROOT / "docs/bots/highlander/holdout.json").read_text())
    games = set(split["diagnosis"])
    require(not games.intersection(split["heldOut"]), "overlap with reserved games")
    require({p.stem + ".json" for p in directory.glob("*.jsonl")} == games, "wrong game set")
    rows = []
    for game in sorted(games):
        path = directory / (Path(game).stem + ".jsonl")
        batch = [json.loads(line) for line in path.read_text().splitlines()]
        require(batch and all(r["game"] == game for r in batch), game)
        require(len({r["fold"] for r in batch}) == 1 and batch[0]["fold"], "missing or mixed Stronghold")
        require(len({r["i"] for r in batch}) == len(batch), "duplicate position")
        for row in batch:
            for opt in row["options"]:
                require(math.isfinite(opt["score"]) and all(math.isfinite(v) for v in opt["f"].values()), "invalid features")
                require(not opt["raw"] or opt["hist"], game)
                require(not opt["hist"] or opt["eq"], game)
                require(not opt["raw"] or opt["accepted"], "unplayable proposed copy of recorded move")
        rows.extend(batch)
    return rows


def label(options):
    # Preserve the specific pass type where possible. If only its synonym is
    # available, use it for the pooled pass. Unreachable labels remain misses.
    for key in ("raw", "hist"):
        for i, option in enumerate(options):
            if option[key]:
                return i
    return None


def log_score(scores, options, key="hist"):
    true = [s for s, option in zip(scores, options, strict=True) if option[key]]
    if not true:
        return FLOOR
    high = max(scores)
    mass = sum(exp(s - high) for s in true) / sum(exp(s - high) for s in scores)
    return log(max(1e-12, mass))


def loss_grad(weights, rows, l2):
    loss = .5 * l2 * sumprod(weights, weights)
    grad = [l2 * w for w in weights]
    for moves, target in rows:
        scores = []
        for features in moves:
            value = 0.
            for j, x in features:
                value += weights[j] * x
            scores.append(value)
        high = max(scores)
        mass = [exp(v - high) for v in scores]
        total = sum(mass)
        loss += log(total) + high - scores[target]
        for k, features in enumerate(moves):
            residual = mass[k] / total - (k == target)
            for j, x in features:
                grad[j] += residual * x
    return loss, grad


def inverse_diagonal(rows, size, l2):
    """Inverse of the initial Hessian diagonal. Only within-choice variation matters."""
    diagonal = [l2] * size
    for moves, _ in rows:
        first, second = defaultdict(float), defaultdict(float)
        for option in moves:
            for j, value in option:
                first[j] += value
                second[j] += value * value
        n = len(moves)
        for j in first:
            diagonal[j] += max(0., second[j] / n - (first[j] / n) ** 2)
    return [1. / x for x in diagonal]


def fit(rows, size, l2):
    """Limited-memory BFGS with Armijo backtracking, on summed conditional log loss."""
    inverse = inverse_diagonal(rows, size, l2)
    weights = [0.] * size
    value, grad = loss_grad(weights, rows, l2)
    history = []
    for iteration in range(1000):
        if max(map(abs, grad), default=0.) < 1e-4:
            break
        direction = [-g for g in grad]
        alphas = []
        for step, delta, curvature in reversed(history):
            a = sumprod(direction, step) / curvature
            alphas.append(a)
            direction = [d - a * y for d, y in zip(direction, delta)]
        if history:
            _, delta, curvature = history[-1]
            scale = curvature / sum(y * y * h for y, h in zip(delta, inverse))
        else:
            scale = 1.
        direction = [scale * h * d for h, d in zip(inverse, direction)]
        for step, delta, curvature in history:
            coef = alphas.pop() - sumprod(direction, delta) / curvature
            direction = [d + coef * s for d, s in zip(direction, step)]
        slope = sumprod(grad, direction)
        require(slope < 0, "no descent direction")
        rate = 1.
        while True:
            trial = [w + rate * d for w, d in zip(weights, direction)]
            updated, new_grad = loss_grad(trial, rows, l2)
            if updated <= value + .0001 * rate * slope:
                break
            rate *= .5
            require(rate > 1e-12, "line search failed")
        step = [n - w for n, w in zip(trial, weights)]
        delta = [n - g for n, g in zip(new_grad, grad)]
        curvature = sumprod(step, delta)
        if curvature > 1e-12:
            history = history[-39:] + [(step, delta, curvature)]
        value, grad, weights = updated, new_grad, trial
    else:
        raise ArithmeticError(f"did not converge (gradient {max(map(abs, grad))})")
    return weights, iteration


def estimate(context, rows, l2):
    # No held-out rows here, even for feature enumeration or the univariate baseline.
    examples = []
    names = {}
    likelihood = Counter()
    for r in rows:
        options = r["options"]
        target = label(options)
        if len(options) < 2 or target is None:
            continue
        examples.append(([
            [(names.setdefault(k, len(names)), x) for k, x in m["f"].items()]
            for m in options], target))
        for t in TEMPERATURES:
            likelihood[t] += log_score([m["score"] / t for m in options], options)
    temperature = max(TEMPERATURES, key=lambda t: likelihood[t])
    weights, iterations = {}, 0
    if len(examples) >= 60:
        try:
            values, iterations = fit(examples, len(names), l2)
        except ArithmeticError as error:
            raise ArithmeticError(f"{context} fit failed") from error
        weights = {k: values[j] for k, j in names.items() if values[j]}
    return dict(n=len(examples), weights=weights, temperature=temperature, iterations=iterations)


# Each process reads the input once. Parallel jobs vary only by omitted Stronghold.
DATA = defaultdict(list)


def init_worker(directory):
    DATA.clear()
    for r in load(directory):
        DATA[r["context"]].append(r)


def train(job):
    omit, l2 = job
    return omit, {k: estimate(k, (r for r in rows if r["fold"] != omit), l2)
                  for k, rows in DATA.items()}


def intervention_features(options):
    """One vote per opportunity. Multiple targets cannot multiply the evidence for acting."""
    passing = [i for i, o in enumerate(options)
               if "move.pass" in o["f"] or "move.passAllBattles" in o["f"]]
    if not passing or len(passing) == len(options):
        return None
    features = {"intercept": 1.}
    for k, v in options[passing[0]]["f"].items():
        if k.startswith(("pass.", "stop.", "base.")):
            features[k] = v
    for i, opt in enumerate(options):
        if i in passing:
            continue
        f = opt["f"]
        for k, v in f.items():
            if k.startswith(("base.", "move.", "effect.", "source.", "target.", "timing.")) or k in (
                    "free", "draw", "neutralise", "turns.battle", "blocks.buy", "from.hand", "reused",
                    "exhausts", "gain", "gain.close", "bow.risk", "cost.bow", "cost.card", "friendly"):
                key = "any." + k
                features[key] = max(features.get(key, 0.), v)
        if "free" in f and "from.hand" not in f:
            features["free.board"] = 1.
        if "neutralise" in f and "target.bowed" not in f and "friendly" not in f:
            features["live.removal"] = 1.
        if "from.hand" in f and "blocks.buy" not in f:
            features["spare.hand"] = 1.
    return passing, features


def intervene(options, scores, model):
    menu = intervention_features(options)
    if menu is None:
        return None
    passing, features = menu
    acting = [i for i in range(len(options)) if i not in passing]
    z = sum(model["intervention"].get(k, 0.) * x for k, x in features.items())
    # Log odds of acting. Normalise conditional distributions separately.
    for group, offset in ((acting, z), (passing, 0.)):
        high = max(scores[i] for i in group)
        norm = high + log(sum(exp(scores[i] - high) for i in group))
        for i in group:
            scores[i] += offset - norm
    top = max(range(len(scores)), key=scores.__getitem__)
    if model["conservative"] and top in passing and z <= log(.65/.35):
        return top
    return max(acting if z > 0 else passing, key=scores.__getitem__)


def evaluate(row, model, group_assignments=False):
    options = row["options"]
    weights = model["weights"]
    scores = [sum(weights.get(k, 0.) * x for k, x in m["f"].items()) for m in options]
    prior = [m["score"] for m in options]
    # Original prepared commands are in rule order. Keep the first on ties.
    pick = max(range(len(scores)), key=scores.__getitem__, default=None)
    if group_assignments and weights and row["context"] in ("attack", "defend") and options:
        # A single pass competes with the entire choice to commit units.
        send = [i for i, o in enumerate(options) if "sent" in o["f"]]
        stay = [i for i, o in enumerate(options) if "move.pass" in o["f"]]
        if send and stay and len(send) + len(stay) == len(options):
            best = max(scores)
            def mass(group):
                return sum(exp(scores[i] - best) for i in group)
            if mass(send) != mass(stay):
                pick = max((send, stay), key=mass)
                pick = max(pick, key=scores.__getitem__)
    if model.get("intervention"):
        choice = intervene(options, scores, model)
        if choice is not None:
            pick = choice
    selected = options[pick] if pick is not None else {}
    result = Counter(n=1, options=len(options), empty=int(not options),
                     rejected=sum(not m["accepted"] for m in options),
                     invalid=int(bool(selected) and not selected["accepted"]),
                     coverage=int(label(options) is not None), fallback=int(not weights),
                     likelihood=log_score(scores, options), hard_ll=log_score(prior, options),
                     calibrated_ll=log_score([v / model["temperature"] for v in prior], options),
                     raw_ll=log_score(scores, options, "raw"), raw_hard_ll=log_score(prior, options, "raw"))
    for metric in METRICS:
        result["hard_" + metric] = int(row["hard"][metric])
        result[metric] = int(selected.get("accepted", False) and selected[metric])
    if row.get("type") not in ("pass", "passAllBattles"):
        result["nonpass_matches"] = result["hist"]
        result["false_passes"] = int(any(k in selected.get("f", {}) for k in ("move.pass", "move.passAllBattles")))
    return pick, result


def display(groups):
    print("Partition                 n | Hard raw/hist/eq | Proxy raw/hist/eq | coverage | rejected #1 | LL Hard/cal/Proxy")
    for group, c in sorted(groups.items(), key=lambda p: -p[1]["n"]):
        def pct(k):
            return 100 * c[k] / c["n"]
        print(f"{group:22} {c['n']:5d} |", " ".join(
            f"{pct(prefix + k):5.1f}" for prefix in ("hard_", "") for k in METRICS),
            f"| {pct('coverage'):5.1f} | {c['invalid']:3} |",
            " ".join(f"{c[k] / c['n']:7.3f}" for k in ("hard_ll", "calibrated_ll", "likelihood")))


def report(rows, models, directory, group_assignments=False):
    groups = {k: defaultdict(Counter) for k in ("family", "context", "fold", "type")}
    valid, fitted = Counter(), Counter()
    with (directory / "predictions.jsonl").open("w") as out:
        for r in rows:
            choice, metrics = evaluate(r, models[r["fold"]][r["context"]], group_assignments)
            _, diagnostic = evaluate(r, models[None][r["context"]], group_assignments)
            fitted.update(diagnostic)
            valid.update(metrics)
            for key, counts in groups.items():
                counts[r[key]].update(metrics)
            print(json.dumps(dict(game=r["game"], i=r["i"], pick=choice)), file=out)
    print("Trainable decisions by context", {k: v["n"] for k, v in models[None].items()})
    display({"out of fold": valid, "fitted only": fitted})
    for key in ("family", "context", "fold"):
        display(groups[key])
    n = valid["n"]
    print("Out-of-fold totals", dict(valid))
    print("Fitted totals", dict(fitted))
    failing = [k for k, c in groups["family"].items() if c["n"] >= 200 and c["hist"] < c["hard_hist"]]
    checks = dict(lift=10 * (valid["hist"] - valid["hard_hist"]) >= n,
                  family=not failing, likelihood=valid["likelihood"] > valid["hard_ll"],
                  generalisation=fitted["hist"] - valid["hist"] <= .05 * n)
    print("1A checks", checks, "families below Hard", failing)
    (directory / "scores.json").write_text(json.dumps(
        dict(cv=valid, fitted=fitted, checks=checks, **groups), indent=2) + "\n")
    (directory / "model.json").write_text(json.dumps(models[None], indent=2) + "\n")
    (directory / "folds.json").write_text(json.dumps({k: v for k, v in models.items() if k is not None}) + "\n")
    return all(checks.values())


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("features", type=Path)
    parser.add_argument("out", type=Path)
    parser.add_argument("--jobs", type=int, default=5)
    parser.add_argument("--l2", type=float, default=2.)
    parser.add_argument("--rescore-from", type=Path, help="Reuse a frozen fit on its original options")
    parser.add_argument("--group-assignments", action="store_true")
    args = parser.parse_args()
    require(args.l2 > 0, "use a positive regularisation penalty")
    rows = load(args.features)
    folds = sorted({r["fold"] for r in rows})
    require(len(rows) == 10371 and len(folds) == 16 and
            [sum(r["hard"][k] for r in rows) for k in METRICS] == [4114, 4446, 4489],
            "population changed since registration")
    args.out.mkdir(exist_ok=True, parents=True)
    if args.rescore_from:
        require(args.out.resolve() != args.rescore_from.resolve(), "use a new results directory")
        models = json.loads((args.rescore_from / "folds.json").read_text())
        require(set(folds) == models.keys(), "wrong Strongholds")
        models[None] = json.loads((args.rescore_from / "model.json").read_text())
        if not report(rows, models, args.out, args.group_assignments):
            raise SystemExit(1)
        return
    jobs = [(name, args.l2) for name in [*folds, None]]
    with ProcessPoolExecutor(args.jobs, initializer=init_worker, initargs=(args.features,)) as pool:
        models = {}
        for omitted, model in pool.map(train, jobs):
            models[omitted] = model
            print(f"{len(models)}/{len(jobs)} completed, maximum iterations",
                  max(m["iterations"] for m in model.values()), flush=True)
    if not report(rows, models, args.out, args.group_assignments):
        raise SystemExit(1)


if __name__ == "__main__":
    main()
