"""A Personality's Clan alignment is printed as its "X Clan" keyword (issue #1440).

Oracle of the Void leaves that keyword out of the keyword list for some Personalities (Isawa Nairuko, Togashi Kasuru ...) and spells it
"Phoenix" for Shiba Heirai, although every scan prints "Phoenix Clan • ...". The engine's "X Clan Personality" tests read the keyword, so
a missing one makes the card fail them. normalize_oracle applies this rule to every imported card, so a new import is corrected as it is
written. test_clan_keywords checks every committed data file, and

    python tools/content/clan_keywords.py --fix

repairs any file that still lacks a keyword (a hand edit, or data written before this rule).

Two alignments are not printed as "X Clan": Unaligned is the absence of a Clan, and the Ninja alignment is printed as the Ninja keyword.
"""
from __future__ import annotations

import argparse
import json
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
NOT_PRINTED_AS_CLAN = frozenset({"Unaligned", "Ninja"})


def with_clan_keywords(types: list[str] | str | None, clans: list[str] | None, keywords: list[str] | None) -> list[str]:
    """The keyword list with each Clan alignment's "X Clan" keyword, first, as it is printed; a bare "Phoenix" becomes "Phoenix Clan"."""
    keywords = list(keywords or [])
    is_personality = "Personality" in ([types] if isinstance(types, str) else (types or []))
    if not is_personality:
        return keywords
    missing = []
    for clan in clans or []:
        if not clan or clan in NOT_PRINTED_AS_CLAN or f"{clan} Clan" in keywords:
            continue
        if clan in keywords:
            keywords[keywords.index(clan)] = f"{clan} Clan"
        else:
            missing.append(f"{clan} Clan")
    return missing + keywords


# Every committed file that holds a Personality's keywords, and the shape of its card records: (card list key, types key, clan key, clans key,
# keywords key). A printing's own keywords_override is Oracle's record of that printing (older printings may not print the Clan keyword) and
# nothing in the game reads it, so it is left as imported.
SNAKE = ("cards", "types", None, "clans", "keywords")
SOURCES: list[tuple[str, tuple]] = [
    ("content/oracle/emperor-catalogue.json", SNAKE),
    ("content/oracle/emperor-supplemental-catalogue.json", SNAKE),
    ("content/oracle/catalogue-index.json", SNAKE),
    ("content/deck-pool.json", SNAKE),
    ("src/L5R.Client/Content/library.json", SNAKE),
    ("content/published/lion-crane-v1.json", ("Cards", "Type", "Clan", "Clans", "Keywords")),
    ("content/published/*-wave-*.json", ("Cards", "Type", "Clan", "Clans", "Keywords")),
]


def _files(root: Path):
    for pattern, shape in SOURCES:
        for path in sorted(root.glob(pattern)):
            if not path.name.endswith("-sources.json"):
                yield path, shape


def _repair(card: dict, shape: tuple) -> list[str]:
    """Correct one card record in place; returns the keywords added (empty when it was already right)."""
    _, types_key, clan_key, clans_key, keywords_key = shape
    clans = card.get(clans_key) or ([card[clan_key]] if clan_key and card.get(clan_key) else [])
    before = card.get(keywords_key) or []
    after = with_clan_keywords(card.get(types_key), clans, before)
    if after == before:
        return []
    card[keywords_key] = after
    return [k for k in after if k not in before]


def scan(root: Path = ROOT, fix: bool = False) -> list[tuple[str, str, str, list[str]]]:
    """Every card record lacking its Clan keyword: (file, card id, name, keywords it lacks). With fix, the files are rewritten corrected."""
    findings = []
    for path, shape in _files(root):
        text = path.read_text(encoding="utf-8")
        data = json.loads(text)
        changed = False
        for card in data.get(shape[0]) or []:
            if not isinstance(card, dict):
                continue
            added = _repair(card, shape)
            if added:
                changed = True
                findings.append((path.relative_to(root).as_posix(), card.get("id") or card.get("Id"), card.get("name") or card.get("Name"), added))
        if fix and changed:
            path.write_text(_dump_like(data, text), encoding="utf-8", newline="\n")
    return findings


_LAYOUTS = [dict(indent=indent, ensure_ascii=ascii_, sort_keys=sort) for indent in (2, 4) for ascii_ in (False, True) for sort in (False, True)] + [
    dict(separators=separators, ensure_ascii=ascii_, sort_keys=sort) for separators in ((",", ":"), (", ", ": ")) for ascii_ in (False, True) for sort in (False, True)]


def _layout(original: str) -> dict:
    """The json.dumps options that reproduce the file exactly, so a rewrite changes the keyword and nothing else."""
    data, body = json.loads(original), original.removesuffix("\n")
    for layout in _LAYOUTS:
        if json.dumps(data, **layout) == body:
            return layout
    raise ValueError("unrecognised JSON layout; correct this file by hand")


def _dump_like(data, original: str) -> str:
    return json.dumps(data, **_layout(original)) + ("\n" if original.endswith("\n") else "")


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--fix", action="store_true", help="rewrite the files with the missing Clan keywords added")
    args = parser.parse_args()
    findings = scan(fix=args.fix)
    for file, card_id, name, added in findings:
        print(f"{'fixed' if args.fix else 'missing'}: {file}: {name} ({card_id}) {', '.join(added)}")
    print(f"{len(findings)} card record(s) {'corrected' if args.fix else 'lack their Clan keyword'}")
    return 0 if args.fix or not findings else 1


if __name__ == "__main__":
    sys.exit(main())
