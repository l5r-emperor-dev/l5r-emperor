# Rulings on the Holding scan audit's open questions

Issue #1591. The Holding scan audit (#1589, PR #1590) set aside questions that needed a ruling. Mendon answered them on 2026-12-19.

## Rulings

1. **Pre-Game Holdings.** Bamboo Harvesters - exp (oracle-l5r-680) and Border Keep - exp (oracle-l5r-1107): "these should start in play."
2. **Slanderer and Temple to the Elements.** "Keep as is." Each still follows its reprint rather than the scan's "choose your performing ...".
3. **Kharmic.** "The kharmic limited ability on traveling market, fudoist advisor, and productive is technically an unlimited ability of players and kharmic cards may be discarded using the limited ability so long as the player is able to pay for them and the card is discardable. Effectively, each card may only be discarded once per instance of the card in a province. Once it is discarded, it may not be discarded from the discard pile, so it should be effectively a 'once per turn per kharmic card' ability."
4. **Incense Mill.** "The (this turn) refers to effects that only last the turn. Incense Mill will not allow a card that is printed with 'may not perform actions' to perform actions, like Akodo Hotaka's printed 'may not perform dark virtue actions' or Yutaka's 'may not perform bushido virtue actions' these are not alleviated by incense mill."
5. **Temple Fortress.** "Only a bow originating from the controlling player should bow it. So, if there is a card where bowing a holding is a cost that the controlling player pays, then its controller gains 1 honor. Check to see if there are any cards that ask a player to bow a holding without producing gold. If there is, modify the rule."
6. **Colonial Dojo.** The Samurai's price is raised: "No. Colonial Dojo makes their cost 0."
7. **Smaller readings.** Hachi's Revenge's "You blockade it" is flavour. Colonial Temple and Exotic Market adding Gold rather than discounting is fine. Oracle of the Void ignoring destruction entirely is right.

## What changed

- **Pre-Game Holdings.** Both cards were already setup cards in Custom Practice: chosen in the Border Keep and Bamboo Harvesters slots, they start in play and are never in the Dynasty deck. The audit's "sold from provinces for 3 Gold" was the data's Gold Cost, not the setup. Both scans print Gold Cost 0, and the data said 3 (the Oracle record's figure), which a card reading a Holding's Gold Cost (Basic Lesson, Yasuki Tsujiken, Disciples of Master Coin) would have seen. It is now 0 (`holding-wave-11`).
- **Kharmic.** No change: `kharmic-discard` is already an unlimited player ability whose target must be a Kharmic card face-up in one of the player's provinces, so a discarded card is never offered again, and a Kharmic card refilling the province may be discarded the same turn.
- **Incense Mill.** No change: its cleanse removes action locks (`ActionLock`), and every one lasts the turn at most. A Personality's printed restriction (Chiisai, Burning Dreams) is not an action lock and was never lifted. The comment now says so.
- **Temple Fortress.** Four cards make a player bow his own Temple or Castle as a cost without producing Gold: Tamori Shosei, Asahina Keigo, Carpenter Castle and Re-fortification. So its Honor now also comes when its controller bows it to pay a cost of his own action (`TfAfterCostsPaid`), still once a turn and shared with a bow for Gold. A negated action still pays its costs, so this applies to it as well. A bow caused by another player's card, or by an effect rather than a cost, does not count.
- **Colonial Dojo.** Its Gold is the whole price being paid (`PaymentSubject.Price`, filled in by `PaymentOptions` and `Pay`), not the printed cost, so a raised price is covered too.
