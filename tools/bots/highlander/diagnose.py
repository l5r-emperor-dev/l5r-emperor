#!/usr/bin/env python3
"""Highlander (issue #1556): turning points and loss patterns from the positions that `--filter highlander-extract` writes.

Seat 0 is Mendon, seat 1 the Hard bot. For each game the bot's standing is the ValueModel win chance from its own view
(`pBot`, public facts and its own hand size only), read at the first decision of each turn and set to 1 or 0 at the end.
The turning point of a game the bot lost is the turn whose step down is largest; it is "clear" when that step is at least
0.20 and at least 35% of the fall from the bot's best standing to the end. For a game the bot won, the same is done for
its largest step up. The turn is then classified from what happened in it (Provinces and units lost, Honor, the bot's
attack declaration and defence) and the bot's decisions that turn are listed with what today's Hard chooses there.

    python3 tools/bots/highlander/diagnose.py <positions dir> [--out <dir>]

Writes <out>/games.json (one summary per game), <out>/casebook.md (the turning point of every game) and prints the
pattern counts and the agreement tables.
"""
import json
import re
import sys
from collections import Counter, defaultdict
from pathlib import Path

DROP, SHARE = 0.20, 0.35
ROOT = Path(__file__).resolve().parents[3]
PASSES = {"pass", "passAllBattles"}


def same_decision(r):
    """Agreement, with passing this battle and passing every remaining battle counted as one decision (Mendon passes all as a convenience)."""
    return r["agree"] or (r["type"] in PASSES and r.get("hardType") in PASSES)


def load(path):
    header, records, footer = None, [], None
    for line in path.open():
        x = json.loads(line)
        if x.get("header"):
            header = x
        elif x.get("footer"):
            footer = x
        else:
            records.append(x)
    return header, records, footer


def turn_table(records, winner):
    turns = {}
    for r in records:
        t = turns.setdefault(r["turn"], {"turn": r["turn"], "active": r["active"], "pBot": r["pBot"], "records": [], "events": []})
        t["records"].append(r)
        t["events"].extend(r.get("events") or [])
    table = [turns[k] for k in sorted(turns)]
    end = 1.0 if winner == 1 else 0.0 if winner == 0 else 0.5
    for a, b in zip(table, table[1:] + [None]):
        a["after"] = b["pBot"] if b else end
        a["step"] = round(a["after"] - a["pBot"], 3)
    return table


def ledger(turn):
    """What happened in one turn, counted for each seat."""
    out = {"provLost": [0, 0], "unitsLost": [0, 0], "honor": [0, 0], "attack": None, "battles": []}
    for e in turn["events"]:
        k, who = e["Type"], e.get("PlayerId")
        if k == "provinceDestroyed" and who in (0, 1):
            out["provLost"][who] += 1
        elif k == "unitDestroyed" and who in (0, 1):
            out["unitsLost"][who] += 1
        elif k == "honorChanged" and who in (0, 1):
            m = re.search(r"([+-]\d+) Honor", e["Message"])
            out["honor"][who] += int(m.group(1)) if m else 0
        elif k == "attackDeclared":
            out["attack"] = "declared"
        elif k == "attackDeclined":
            out["attack"] = "declined"
        elif k == "battleResolved":
            m = re.search(r"attacking Force (\d+), defending Force (\d+)", e["Message"])
            if m:
                out["battles"].append((int(m.group(1)), int(m.group(2))))
    return out


def battles(turn):
    """Each battle fought this turn with any Force: attacker, the two Forces, and the Battle actions each seat took in it."""
    out, cur = [], None
    for r in turn["records"]:
        ev = r.get("events") or []
        # Paper odds at the battle's start: the first record of the battle carries the armies before any Battle action (extractor field "armies").
        if cur is not None and "paper" not in cur and r["phase"] == "Battle" and r.get("battle") == cur["province"] and r.get("armies") is not None:
            force = [sum(a[2] for a in r["armies"] if a[0] == seat and a[1] == cur["province"] and not a[3]) for seat in (0, 1)]
            strength = next((q[1] for q in r.get("strength") or [] if q[0] == cur["province"]), 0)
            cur["paper"] = (force[cur["attacker"]], force[1 - cur["attacker"]], strength)
        if cur is not None and r["phase"] == "Battle" and r["type"] == "useAbility":
            cur["actions"][r["seat"]] += 1
        for e in ev:
            if e["Type"] == "battleStarted":
                m = re.search(r"province (\d+)", e["Message"])
                cur = {"attacker": turn["active"], "actions": [0, 0], "province": int(m.group(1)) - 1 if m else None}
            elif e["Type"] == "battleResolved" and cur is not None:
                m = re.search(r"attacking Force (\d+), defending Force (\d+)", e["Message"])
                if m and (int(m.group(1)) or int(m.group(2))):
                    a, d = int(m.group(1)), int(m.group(2))
                    cur.update(a=a, d=d, winner=cur["attacker"] if a > d else 1 - cur["attacker"] if d > a else None)
                    out.append(cur)
                cur = None
    return out


def classify(turn, led, loser):
    """What the turn did to the loser of the game: the mechanism, named from the loser's side."""
    winner = 1 - loser
    fights = battles(turn)
    if turn["active"] == winner and led["provLost"][loser]:
        defences = [r for r in turn["records"] if r["seat"] == loser and r["type"] == "assignDefense"]
        if any("assign=" in r["played"] for r in defences):
            lost = [b for b in fights if b["winner"] == winner]
            if any("paper" in b and b["paper"][1] >= b["paper"][0] for b in lost):
                return "defence ahead on paper, lost to Battle actions"
            return "defence outnumbered on paper"
        return "Province taken undefended: units at home held back" if any(not r["forced"] for r in defences) else "Province taken undefended: nothing able to defend"
    if turn["active"] == winner and led["unitsLost"][loser]:
        return "units destroyed while defending"
    if turn["active"] == loser and led["attack"] == "declared" and any(b["winner"] == winner for b in fights):
        lost = [b for b in fights if b["winner"] == winner]
        if any("paper" in b and b["paper"][0] > b["paper"][1] for b in lost):
            return "own attack ahead on paper, lost to Battle actions"
        return "own attack behind on paper"
    if led["honor"][winner] - led["honor"][loser] >= 5:
        return "Honor: the winner pulled ahead"
    if turn["active"] == loser and led["attack"] == "declined":
        return "development: declined to attack"
    return "development: no battle decided it"


def turning_point(table, bot_won):
    steps = [t["step"] for t in table]
    if bot_won:
        idx = max(range(len(table)), key=lambda i: steps[i])
        best = steps[idx]
        low = min(t["pBot"] for t in table)
        span = 1.0 - low
    else:
        idx = min(range(len(table)), key=lambda i: steps[i])
        best = -steps[idx]
        span = max(t["pBot"] for t in table) - 0.0
    clear = best >= DROP and span > 0 and best / span >= SHARE
    return table[idx], round(best, 3), clear


def bot_profile(records, table):
    led = [ledger(t) for t in table]
    bot_turns = [l for t, l in zip(table, led) if t["active"] == 1]
    human_turns = [l for t, l in zip(table, led) if t["active"] == 0]
    first_lost = next((t["turn"] for t, l in zip(table, led) if l["provLost"][1]), None)
    first_attack = next((t["turn"] for t, l in zip(table, led) if t["active"] == 1 and l["attack"] == "declared"), None)
    gold = [r["f"]["gold"] for r in records if r["seat"] == 1]
    return {
        "botAttacks": sum(l["attack"] == "declared" for l in bot_turns),
        "botTurns": len(bot_turns),
        "humanAttacks": sum(l["attack"] == "declared" for l in human_turns),
        "botProvLost": sum(l["provLost"][1] for l in led),
        "humanProvLost": sum(l["provLost"][0] for l in led),
        "botUnitsLost": sum(l["unitsLost"][1] for l in led),
        "humanUnitsLost": sum(l["unitsLost"][0] for l in led),
        "firstBotProvinceLost": first_lost,
        "firstBotAttack": first_attack,
        "botGoldMax": max(gold) if gold else None,
    }


def main():
    src = Path(sys.argv[1])
    out = Path(sys.argv[sys.argv.index("--out") + 1]) if "--out" in sys.argv else src.parent / "diagnosis"
    out.mkdir(parents=True, exist_ok=True)
    games, cases = [], []
    agree = defaultdict(lambda: [0, 0])  # (seat, type) -> [agree, choices]
    fights = Counter()  # (the bot's role, paper odds at the start, result) over every battle with any Force
    damage = defaultdict(lambda: Counter())  # Mendon's card -> what its abilities did to the bot's units, and in how many games
    index = {g["file"]: g for g in json.loads((ROOT / "replays" / "index.json").read_text())["games"]}
    for path in sorted(src.glob("*.jsonl")):
        header, records, footer = load(path)
        if not header or not footer:
            continue
        winner = footer["winner"]
        bot_won = winner == 1
        for r in records:
            if not r["forced"]:
                a = agree[(r["seat"], r["type"])]
                a[0] += same_decision(r)
                a[1] += 1
        table = turn_table(records, winner)
        for t in table:
            for b in battles(t):
                role = "bot attacks" if b["attacker"] == 1 else "bot defends"
                if "paper" not in b:
                    odds = "no paper record"
                else:
                    att, dfn, strength = b["paper"]
                    odds = "undefended" if dfn == 0 else "attacker ahead on paper" if att > dfn else "defender ahead or level on paper"
                result = "bot won" if b["winner"] == 1 else "bot lost" if b["winner"] == 0 else "tie"
                fights[(role, odds, result)] += 1
        seen = set()
        for r in records:
            if r["seat"] != 0 or r["type"] != "useAbility" or "card=" not in r["played"]:
                continue
            card = re.search(r"card=(.+?)(?: target=| by=| choice=| prov=| cards=| assign=| gold=| player=|$)", r["played"]).group(1)
            ev = r.get("events") or []
            hit = Counter()
            for e in ev:
                if e["Type"] == "unitDestroyed" and e.get("PlayerId") == 1:
                    hit["destroyed"] += 1
                elif e["Type"] == "unitMovedHome" and r["phase"] == "Battle":
                    hit["sent home"] += 1
                elif e["Type"] in ("bowed", "cardBowed", "unitBowed") and r["phase"] == "Battle":
                    hit["bowed"] += 1
            if hit:
                damage[card].update(hit)
                damage[card]["uses that hit"] += 1
                if card not in seen:
                    damage[card]["games"] += 1
                    seen.add(card)
        turn, size, clear = turning_point(table, bot_won)
        led = ledger(turn)
        loser = 0 if bot_won else 1
        if clear:
            kind = classify(turn, led, loser)
        else:
            # A gradual game: name the turn after which the loser's standing never again reached 0.35 (0.65 for a bot win), and what happened in it.
            line = (lambda p: p > 0.65) if bot_won else (lambda p: p < 0.35)
            later = [k for k in range(len(table)) if all(line(t["pBot"]) for t in table[k:])]
            if later and later[0] > 0:
                turn = table[later[0] - 1]
                led = ledger(turn)
                kind = "no clear turning point; slipped: " + classify(turn, led, loser)
            else:
                kind = "no clear turning point"
        decisions = [
            {"i": r["i"], "seat": r["seat"], "phase": r["phase"], "played": r["played"], "hard": r["hard"], "agree": same_decision(r), "searched": r["searched"]}
            for r in turn["records"] if not r["forced"] and (r["seat"] == loser or r["type"] in ("declareAttack", "assignAttackers", "assignDefense", "purchase"))
        ]
        g = {
            "game": header["game"], "human": header["humanStronghold"], "bot": header["botStronghold"], "humanDeck": header.get("humanDeck"), "botDeck": header.get("botDeck"),
            "winner": winner, "reason": footer.get("reason"), "turns": footer.get("turn"), "digestOk": footer.get("digest") in (footer.get("finalDigest"), ((index.get(header["game"]) or {}).get("reverified") or {}).get("replayed")) if footer.get("finalDigest") else None,
            "turning": {"turn": turn["turn"], "active": turn["active"], "size": size, "clear": clear, "kind": kind, "ledger": led, "battles": battles(turn), "decisions": decisions},
            "curve": [(t["turn"], t["pBot"]) for t in table], **bot_profile(records, table),
        }
        games.append(g)
    (out / "games.json").write_text(json.dumps(games, indent=1))

    lost = [g for g in games if g["winner"] == 0]
    won = [g for g in games if g["winner"] == 1]
    print(f"{len(games)} games: bot lost {len(lost)}, won {len(won)}; digest mismatches {sum(g['digestOk'] is False for g in games)}")
    print("\nTurning points in the games the bot lost:")
    for kind, n in Counter(g["turning"]["kind"] for g in lost).most_common():
        print(f"  {n:3}  {kind}")
    print("\nIn the games the bot won (its decisive turn, seen from Mendon's side):")
    for kind, n in Counter(g["turning"]["kind"] for g in won).most_common():
        print(f"  {n:3}  {kind}")
    print("\nEvery battle with any Force, by the bot's role, the paper odds at the battle's start and the result:")
    for key, count in sorted(fights.items()):
        print(f"  {count:4}  {' / '.join(key)}")
    n = len(lost) or 1
    print("\nBot behaviour over the games it lost:")
    print(f"  attacks declared per bot turn {sum(g['botAttacks'] for g in lost) / max(1, sum(g['botTurns'] for g in lost)):.2f}; games with no attack at all {sum(g['botAttacks'] == 0 for g in lost)}")
    print(f"  Provinces taken from Mendon per game {sum(g['humanProvLost'] for g in lost) / n:.2f}; units lost per game, bot {sum(g['botUnitsLost'] for g in lost) / n:.2f} vs Mendon {sum(g['humanUnitsLost'] for g in lost) / n:.2f}")
    print("\nAgreement on decisions with a real choice (seat 0: today's Hard picks Mendon's move; seat 1: today's Hard repeats the recorded bot's move):")
    for seat in (0, 1):
        tot = [sum(v[0] for (s, _), v in agree.items() if s == seat), sum(v[1] for (s, _), v in agree.items() if s == seat)]
        print(f"  seat {seat}: {tot[0]}/{tot[1]} = {100 * tot[0] / max(1, tot[1]):.1f}%")
        for (s, t), (a, c) in sorted(agree.items(), key=lambda kv: -kv[1][1]):
            if s == seat and c >= 30:
                print(f"     {t:28} {a:5}/{c:5} = {100 * a / c:5.1f}%")

    print("\nMendon's cards whose abilities most often destroyed or sent home the bot's units (candidates for card-specific rules):")
    ranked = sorted(damage.items(), key=lambda kv: (-kv[1]["destroyed"], -kv[1]["uses that hit"]))
    for card, c in ranked[:25]:
        print(f"  {card:34} destroyed {c['destroyed']:3}, sent home {c['sent home']:3}; in {c['games']} games")
    (out / "damage.json").write_text(json.dumps({k: dict(v) for k, v in ranked}, indent=1))

    with (out / "casebook.md").open("w") as f:
        f.write("# Turning points\n\nGenerated by tools/bots/highlander/diagnose.py. pBot is the bot's ValueModel win chance at the start of each turn.\n")
        for g in sorted(games, key=lambda g: (g["turning"]["kind"], g["game"])):
            t = g["turning"]
            f.write(f"\n## {g['game']} — {g['human']} (Mendon) v {g['bot']} (bot); winner seat {g['winner']} by {g['reason']} on turn {g['turns']}\n")
            f.write(f"- turning point: turn {t['turn']} (active seat {t['active']}), step {t['size']}, {t['kind']}\n")
            f.write(f"- ledger: Provinces lost {t['ledger']['provLost']}, units lost {t['ledger']['unitsLost']}, Honor {t['ledger']['honor']}, attack {t['ledger']['attack']}, battles {[(b['attacker'], b.get('paper'), b['a'], b['d'], b['winner'], b['actions']) for b in t['battles']]} (attacker, paper Forces attacker/defender/Strength at the start, Forces at resolution, winner, Battle actions by seat)\n")
            f.write(f"- bot attacks {g['botAttacks']}/{g['botTurns']} turns; first bot Province lost turn {g['firstBotProvinceLost']}; curve " + " ".join(f"T{a}:{b:.2f}" for a, b in g["curve"]) + "\n")
            for d in t["decisions"]:
                f.write(f"  - [{d['i']}] s{d['seat']} {d['phase']}: played `{d['played']}`" + ("" if d["agree"] else f" — today's Hard: `{d['hard']}`") + (" (searched)" if d["searched"] else "") + "\n")
    print(f"\nwrote {out / 'games.json'} and {out / 'casebook.md'}")


if __name__ == "__main__":
    main()
