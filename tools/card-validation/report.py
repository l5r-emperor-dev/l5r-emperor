#!/usr/bin/env python3
"""Issue #1530: merge the card sweep's engine and client layers into the brief's deliverables (docs/audits/card-validation-brief.md, section 8).

    python3 tools/card-validation/report.py artifacts/card-validation/<run-id> [--selftest artifacts/card-validation/selftest] [--repro dir dir]

Reads results-engine.jsonl, findings-engine.jsonl, results-client.jsonl, findings-client.jsonl. Writes results.jsonl, findings.jsonl (also_affects filled per class_key; confidence
"high" when a finding reproduced in every --repro run), coverage.csv (one row per card in scope) and summary.md. Re-runnable: it only rewrites the merged files.
"""
import argparse, collections, csv, json, subprocess, sys
from pathlib import Path

ap = argparse.ArgumentParser()
ap.add_argument("run")
ap.add_argument("--selftest", default=None)
ap.add_argument("--repro", nargs="*", default=[])
ap.add_argument("--scope", default=None, help="file with the ids of every card in scope (one per line); default: all card ids seen")
args = ap.parse_args()
run = Path(args.run)

def load(name):
    p = run / name
    return [json.loads(l) for l in p.open()] if p.exists() else []

results = load("results-engine.jsonl") + load("results-client.jsonl")
findings = load("findings-engine.jsonl") + load("findings-client.jsonl")

# Reproduction: a finding is high confidence when the same card and class_key were reported by every repro run (brief: reproduced twice).
repro_sets = []
for d in args.repro:
    keys = set()
    for name in ("findings-engine.jsonl", "findings.jsonl", "findings-client.jsonl"):
        p = Path(d) / name
        if p.exists():
            for l in p.open():
                f = json.loads(l); keys.add((f["card_id"], f["class_key"]))
    repro_sets.append(keys)
# A finding from the native log scan (C9) carries only the card id: name it from the results.
_names = {r["card_id"]: r["card"] for r in results}
for f in findings: f.setdefault("card", _names.get(f.get("card_id"), f.get("card_id", "?")))
by_class = collections.defaultdict(set)
for f in findings: by_class[f["class_key"]].add(f["card_id"])
for f in findings:
    f["also_affects"] = sorted(by_class[f["class_key"]] - {f["card_id"]})
    reproduced = bool(repro_sets) and all((f["card_id"], f["class_key"]) in s for s in repro_sets)
    if reproduced: f["reproduced"] = len(repro_sets)
    # Reproduced twice makes a finding high confidence, unless the harness itself marked its cause uncertain (medium: possibly a walker limit).
    if reproduced and f.get("confidence") != "medium": f["confidence"] = "high"
    elif repro_sets and f.get("confidence") == "high" and f.get("layer") == "engine": f["confidence"] = "medium"

with (run / "results.jsonl").open("w") as o:
    for r in results: o.write(json.dumps(r) + "\n")
with (run / "findings.jsonl").open("w") as o:
    for f in findings: o.write(json.dumps(f) + "\n")

# Coverage: one row per card in scope.
names, types, cards = {}, {}, collections.defaultdict(list)
for r in results:
    names[r["card_id"]] = r["card"]; types[r["card_id"]] = r["type"]; cards[r["card_id"]].append(r)
scope = [l.strip() for l in Path(args.scope).open()] if args.scope else sorted(cards)
def overall(rs):
    st = {r["status"] for r in rs}
    for s in ("FAIL", "RULING_NEEDED", "BLOCKED", "NOT_RUN"):
        if s in st: return s
    return "PASS" if rs else "NOT_RUN"
with (run / "coverage.csv").open("w", newline="") as o:
    w = csv.writer(o)
    w.writerow(["card_id", "card", "type", "abilities", "engine_positions", "client_positions", "seats", "engine_status", "client_status", "overall", "findings"])
    for cid in scope:
        rs = cards.get(cid, [])
        eng = [r for r in rs if r["layer"] == "engine"]; cli = [r for r in rs if r["layer"] == "client"]
        abil = sorted({r["ability"] for r in rs if not r["ability"].startswith("(") and r["ability"] != "*"})
        w.writerow([cid, names.get(cid, ""), types.get(cid, ""), ";".join(abil), len({r["position"] for r in eng}), len({r["position"] for r in cli}),
                    ";".join(sorted({str(r["seat"]) for r in rs})), overall(eng) if eng else "NOT_RUN", overall(cli) if cli else "NOT_RUN", overall(rs),
                    len({f for r in rs for f in r.get("findings", [])})])

# Summary.
def commit():
    try: return subprocess.check_output(["git", "rev-parse", "--short", "HEAD"], text=True).strip()
    except Exception: return "?"
sev_order = {"S1": 0, "S2": 1, "S3": 2, "S4": 3}
lines = []
lines.append(f"# Card validation sweep: {run.name}\n")
lines.append(f"Run `{run.name}` (harness commit {commit()}). Brief: `docs/audits/card-validation-brief.md`.\n")
eng_cards = {r["card_id"] for r in results if r["layer"] == "engine"}; cli_cards = {r["card_id"] for r in results if r["layer"] == "client"}
lines.append(f"- Cards in scope: {len(scope)}. Engine layer reached {len(eng_cards)}; client layer reached {len(cli_cards)}.")
lines.append(f"- Cases: {len(results)} ({sum(r['layer']=='engine' for r in results)} engine, {sum(r['layer']=='client' for r in results)} client).")
lines.append("- By status: " + ", ".join(f"{k} {v}" for k, v in collections.Counter(r["status"] for r in results).most_common()) + ".")
clean = [c for c in scope if cards.get(c) and overall(cards[c]) == "PASS"]
lines.append(f"- Cards with every case PASS: {len(clean)} of {len(scope)}.\n")

lines.append("## Checks\n\n| Check | PASS | FAIL | N/A | NOT_RUN |\n|---|---|---|---|---|")
per = collections.defaultdict(collections.Counter)
for r in results:
    for k, v in r["checks"].items(): per[k][v] += 1
for k in sorted(per, key=lambda k: (k[0], int(''.join(ch for ch in k[1:].split('.')[0] if ch.isdigit()) or 0), k)):
    c = per[k]; lines.append(f"| {k} | {c['PASS']} | {c['FAIL']} | {c['N/A']} | {c['NOT_RUN']} |")
lines.append("")

lines.append("## Findings by severity\n")
for s, n in sorted(collections.Counter(f["severity"] for f in findings).items(), key=lambda x: sev_order.get(x[0], 9)):
    lines.append(f"- {s}: {n}")
lines.append("\n## Defect classes (most cards first)\n\n| Class | Severity | Cards | Findings | Confidence | Example |\n|---|---|---|---|---|---|")
classes = collections.defaultdict(list)
for f in findings: classes[f["class_key"]].append(f)
for k, fs in sorted(classes.items(), key=lambda kv: (-len({f['card_id'] for f in kv[1]}), min(sev_order.get(f['severity'], 9) for f in kv[1]))):
    ex = fs[0]; sev = min((f["severity"] for f in fs), key=lambda s: sev_order.get(s, 9))
    conf = "high" if all(f.get("confidence") == "high" for f in fs) else "mixed" if any(f.get("confidence") == "high" for f in fs) else fs[0].get("confidence", "")
    cardlist = ", ".join(sorted({f["card"] for f in fs})[:8]) + (" …" if len({f['card'] for f in fs}) > 8 else "")
    lines.append(f"| `{k}` | {sev} | {len({f['card_id'] for f in fs})} ({cardlist}) | {len(fs)} | {conf} | {ex['title']}: {ex['actual'][:160].replace('|', '/')} |")
lines.append("")

def listing(status, header):
    rows = [r for r in results if r["status"] == status]
    if not rows: return
    lines.append(f"## {header} ({len(rows)} cases, {len({r['card_id'] for r in rows})} cards)\n")
    by = collections.defaultdict(list)
    for r in rows: by[(r["card"], r["card_id"])].append(r)
    for (name, cid), rs in sorted(by.items()):
        reasons = sorted({(r.get("note") or "")[:140] for r in rs})
        lines.append(f"- {name} ({cid}): " + "; ".join(f"{r['ability']} [{r['layer']}]" for r in rs[:4]) + (" …" if len(rs) > 4 else "") + (f" -- {reasons[0]}" if reasons and reasons[0] else ""))
    lines.append("")
listing("RULING_NEEDED", "Rulings needed")
listing("BLOCKED", "Blocked (no legal generic position)")
listing("NOT_RUN", "Not run")

if args.selftest:
    lines.append("## Harness self-test (brief section 9)\n")
    st = Path(args.selftest)
    for name, expect, fname in [("1512", "engine:window-not-given-back", "findings-engine.jsonl"), ("1516", "engine:stacked-copies-share-one-use", "findings-engine.jsonl"),
                                ("1523", "client:chosen-for-player", "findings-client.jsonl"), ("1529", "client:performer-not-offered", "findings-client.jsonl")]:
        p = st / name / fname
        if not p.exists(): p = st / name / "findings.jsonl"
        hit = p.exists() and any(json.loads(l)["class_key"].startswith(expect) for l in p.open())
        lines.append(f"- #{name}: {'DETECTED' if hit else 'MISSED'} (`{expect}`) on the commit just before the fix.")
    lines.append("")

never = [c for c in scope if not cards.get(c)]
lines.append("## Not covered\n")
lines.append(f"- Cards with no case at all: {len(never)}" + (": " + ", ".join(never[:30]) + (" …" if len(never) > 30 else "") if never else "."))
lines.append("- E3 (effect matches the text), E7 (negation and interruption) and E8 (durations) were not checked generically: recorded NOT_RUN on every engine case.")
lines.append("- C9 (no error lines) is scanned from the native logs after the run and reported as `client:error-logged` findings, not as a per-case check (its column reads NOT_RUN).")
lines.append("- C4 (table and list agree) was not checked; C7 (both seats) only where a seat-1 client run exists; C6 only at the resolution the client run used.")
lines.append("- Windows, online play, bot behaviour, art and the feel of animations are outside this sweep.")
(run / "summary.md").write_text("\n".join(lines) + "\n")
print(f"report: {len(results)} results, {len(findings)} findings, {len(classes)} classes, coverage rows {len(scope)} -> {run}")
