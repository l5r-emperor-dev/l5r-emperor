#!/usr/bin/env python3
"""Issue #1530, check C9: error lines in the native client logs, attributed to the case running when they were printed. Appends a finding per case to findings-client.jsonl."""
import json, re, sys
from pathlib import Path
out = Path(sys.argv[1])
findings = out / "findings-client.jsonl"
seq = sum(1 for _ in findings.open()) if findings.exists() else 0
seen = set()
if findings.exists():
    for line in findings.open():
        f = json.loads(line)
        if f.get("code") == "C9": seen.add(f.get("case"))
with findings.open("a") as sink:
    for log in sorted((out / "client-logs").glob("native-*.log")):
        case = None
        for line in log.open(errors="replace"):
            if line.startswith("CASE_BEGIN "): case = line.split(" ", 1)[1].strip()
            elif line.startswith("CASE_END "): case = None
            elif case and re.search(r"^(ERROR:|SCRIPT ERROR:)|Unhandled exception", line) and case not in seen:
                seen.add(case); seq += 1
                card, ability, position, seat = case.split("|")
                sink.write(json.dumps({"id": f"FC9-{seq:06d}", "code": "C9", "severity": "S1", "case": case, "card_id": card, "ability": ability, "position": position, "seat": int(seat),
                    "layer": "client", "title": "An error was logged while the card was played", "expected": "No error lines in the native log (brief C9).", "actual": line.strip()[:400],
                    "repro": [f"Position {position}, seat {seat}", f"Log {log.name}"], "evidence": {"native_log": str(log.relative_to(out))}, "class_key": "client:error-logged",
                    "also_affects": [], "confidence": "medium"}) + "\n")
print(f"C9 scan: {len(seen)} case(s) with error lines")
