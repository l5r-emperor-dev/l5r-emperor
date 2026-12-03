"""Every Personality carries its printed Clan keyword (issue #1440). Repair: python tools/content/clan_keywords.py --fix"""
import json
import tempfile
import unittest
from pathlib import Path

from clan_keywords import ROOT, _dump_like, scan, with_clan_keywords
from normalize_oracle import normalize_card

NAIRUKO = {  # Oracle's record for Isawa Nairuko, which prints "Phoenix Clan • Earth • Shugenja" but lists no Clan keyword
    "cardid": 10242, "title": ["Isawa Nairuko"], "type": ["Personality"], "clan": ["Phoenix"], "deck": ["Dynasty"],
    "keywords": ["Earth", "Shugenja", "Soul of Isawa Mariko"], "text": ["Nairuko has +2F while she has a Spell."], "legality": ["Age of Conquest (Emperor)"],
}


class ClanKeywords(unittest.TestCase):
    def test_every_committed_personality_has_its_clan_keyword(self):
        findings = scan()
        self.assertEqual(findings, [], "Personalities without their printed Clan keyword (run python tools/content/clan_keywords.py --fix):\n"
                         + "\n".join(f"  {file}: {name} ({card_id}) lacks {', '.join(added)}" for file, card_id, name, added in findings))

    def test_the_oracle_import_adds_the_missing_clan_keyword(self):
        self.assertEqual(normalize_card(NAIRUKO)["keywords"], ["Phoenix Clan", "Earth", "Shugenja", "Soul of Isawa Mariko"])
        heirai = dict(NAIRUKO, cardid=10865, clan=["Phoenix"], keywords=["Phoenix", "Samurai", "Yojimbo"])  # Oracle spells Shiba Heirai's "Phoenix"
        self.assertEqual(normalize_card(heirai)["keywords"], ["Phoenix Clan", "Samurai", "Yojimbo"])

    def test_alignments_not_printed_as_a_clan_keyword_and_other_card_types_are_left_alone(self):
        self.assertEqual(with_clan_keywords(["Personality"], ["Ninja", "Scorpion"], ["Ninja", "Scorpion Clan"]), ["Ninja", "Scorpion Clan"])
        self.assertEqual(with_clan_keywords(["Personality"], ["Unaligned"], ["Samurai"]), ["Samurai"])
        self.assertEqual(with_clan_keywords(["Follower"], ["Phoenix"], ["Cavalry"]), ["Cavalry"])
        self.assertEqual(with_clan_keywords("Personality", ["Crab", "Crane"], ["Crane Clan"]), ["Crab Clan", "Crane Clan"])

    def test_the_repair_corrects_a_file_and_changes_nothing_else(self):
        with tempfile.TemporaryDirectory() as temp:
            wave = Path(temp) / "content/published/personality-wave-121.json"
            wave.parent.mkdir(parents=True)
            original = (ROOT / "content/published/personality-wave-121.json").read_text(encoding="utf-8")
            data = json.loads(original)
            next(card for card in data["Cards"] if card["Id"] == "oracle-l5r-10242")["Keywords"].remove("Phoenix Clan")
            wave.write_text(_dump_like(data, original), encoding="utf-8", newline="\n")

            self.assertEqual([(file, card_id, added) for file, card_id, _, added in scan(Path(temp))],
                             [("content/published/personality-wave-121.json", "oracle-l5r-10242", ["Phoenix Clan"])])
            scan(Path(temp), fix=True)
            self.assertEqual(wave.read_text(encoding="utf-8"), original)


if __name__ == "__main__":
    unittest.main()
