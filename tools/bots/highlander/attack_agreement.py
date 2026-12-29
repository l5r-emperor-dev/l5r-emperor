#!/usr/bin/env python3
"""How often a bot attacks the Provinces Mendon attacked (issue #1740).

Reads the records of `--filter attack-targets` (L5R_ATTACK_TARGETS=<file>, L5R_ATTACK_ARMS='label:+rules;...').
A match is the same set of cards at the same Strengths: face-down Provinces are alike, and so are copies of one card.
`random` is the matches expected from a random choice of as many Provinces as the arm attacked.
Rules tuned on some games are only tested by others: --since YYYYMMDD counts games exported from that day on.
"""
import argparse
import collections
import itertools
import json
import re


def kind(province):
    return province["cards"][0]["kind"] if province["cards"] else "FaceDown"


def signature(provinces, chosen):
    def key(p):
        return (p["cards"][0]["name"] if kind(p) in ("Personality", "Holding") else "face-down", p["strength"])
    return sorted(key(provinces[i]) for i in chosen)


def tally(steps, arm):
    c = collections.Counter()
    for s in steps:
        if "arm " + arm not in s:
            continue
        provinces = {p["index"]: p for p in s["provinces"]}
        his = set(s["sent"].values()) & set(provinces)
        its = set(s["arm " + arm].values()) & set(provinces)
        c["steps"] += 1
        if not its:
            c["nobody"] += 1
            continue
        target = signature(provinces, his)
        c["match"] += signature(provinces, its) == target
        ways = list(itertools.combinations(provinces, len(its)))
        c["random"] += sum(signature(provinces, w) == target for w in ways) / len(ways)
        c["fewer"] += len(its) < len(his)
        c["more"] += len(its) > len(his)
        kinds = {i: kind(p) for i, p in provinces.items()}
        if "Personality" in kinds.values() and "FaceDown" in kinds.values():
            c["choice"] += 1
            c["bot P"] += any(kinds[i] == "Personality" for i in its)
            c["his P"] += any(kinds[i] == "Personality" for i in his)
    return c


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("records")
    parser.add_argument("--since", default="", metavar="YYYYMMDD")
    args = parser.parse_args()
    with open(args.records, encoding="utf-8") as f:
        steps = [json.loads(line) for line in f if line.strip()]
    if args.since:
        steps = [s for s in steps if (m := re.search(r"\d{8}", s["game"])) and m.group() >= args.since]
    arms = sorted({k[4:] for s in steps for k in s if k.startswith("arm ")})
    print(f"{len(steps)} attack steps, {len({s['game'] for s in steps})} games")
    print("| Step | Arm | Matches | Random | Fewer | More | Sends nobody | Hits a Personality, face-down beside it | Mendon |")
    print("| --- | --- | --- | --- | --- | --- | --- | --- | --- |")
    for step in ("InfantryDeclaration", "CavalryDeclaration"):
        for arm in arms:
            c = tally([s for s in steps if s["step"] == step], arm)
            print(f"| {step[:-11]} | {arm} | {c['match']} of {c['steps']} | {c['random']:.1f} | {c['fewer']} | {c['more']} | {c['nobody']} "
                  f"| {c['bot P']} of {c['choice']} | {c['his P']} of {c['choice']} |")


if __name__ == "__main__":
    main()
