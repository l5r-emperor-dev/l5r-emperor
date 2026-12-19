#!/usr/bin/env python3
"""Build Holding wave 1587 (issue #1587): Traveling Market, its Promotional-Emperor printing.

Oracle of the Void's record for that printing carries no rules text and no production, so vanilla-wave-1 published the card as a text-free Holding producing 0 Gold. Its scan
(read by eye, src/L5R.Client/Content/Published/oracle-l5r-10571.jpg) prints:

    Market - Kharmic
    (Limited, 2 Gold: Discard a Kharmic card from your Province and refill it face-up.)
    Bow: Produce 3 Gold.

The same wording is the record's text for the A Matter of Honor printing. The Kharmic action is the keyword's own (the engine's "kharmic-discard"), so the card needs no
ability of its own: the scan's Text and its 3 Gold production are the whole of it. The packager fails if the source record gains text, so a corrected source is never
silently overridden.
"""
from __future__ import annotations

import json
from pathlib import Path

from package_vanilla_wave import build_definition_fields

ROOT = Path(__file__).resolve().parents[2]
PROFILE = "holding-wave-1587"
NL = chr(10)
TRAVELING_MARKET = "oracle-l5r-10571"
SCAN = {
    TRAVELING_MARKET: dict(
        Text="(Limited, :g2:: Discard a Kharmic card from your Province and refill it face-up.)" + NL + "Bow this card: Produce 3 Gold.",
        GoldProduction=3, Abilities=[], Effect="none"),
}


def package(card_ids: list[str], root: Path = ROOT) -> dict:
    definitions = []
    sources = []
    for card_id in card_ids:
        # allow_text=False: the record for this printing has no text (the reason for this wave); it raises if the source is ever corrected.
        fields, source = build_definition_fields(root, card_id, allow_text=False, prefer_slug="promotional-emperor")
        del fields["_oracle_id"]
        if source["printing_set"] != ["Promotional&ndash;Emperor"]:
            raise ValueError(f"{card_id}: expected the Promotional-Emperor printing, got {source['printing_set']}")
        fields.update(SCAN[card_id])
        definitions.append(fields)
        sources.append(source)
    assert len(definitions) == len(card_ids) == len({c["Id"] for c in definitions}), "Duplicate or missing card"
    output = dict(Profile=PROFILE, Rules="Emperor Edition core rules; text and production read from the printing's scan where the source record has none.",
                  Cards=definitions, Decks=[])
    published_dir = root / "content/published"
    published_dir.mkdir(parents=True, exist_ok=True)
    (published_dir / f"{PROFILE}.json").write_text(json.dumps(output, ensure_ascii=False, indent=2) + NL, encoding="utf-8")
    (published_dir / f"{PROFILE}-sources.json").write_text(json.dumps(sources, ensure_ascii=False, indent=2) + NL, encoding="utf-8")
    return dict(cards=len(definitions))


if __name__ == "__main__":
    print(json.dumps(package(list(SCAN))))
