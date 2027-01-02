# Highlander: why it has few Personalities in play (#1856)

## What was asked

Mendon, 2027-01-01: "turn the follower rules on then look into why the bot isn't recruiting more personalities."

## Games

His 20 games against Hard from 2026-12-26 to 2027-01-01 (held-out games not read). He won 19, so these are Hard's losses against a strong player, and Hard changed during that week. Turns are each player's own. Both sides' Dynasty decks are 49% Personalities.

## It recruits at nearly his rate, and loses them far faster

| | Mendon | Hard |
| --- | --- | --- |
| Turns 2 to 4 with a Personality it could pay for: bought one | 51 of 52 | 44 of 47 |
| Payable Personalities bought, turns 1 to 3 | 63% | 61% |
| Personalities in play at the start of turns 3, 4, 5 and 6 | 1.30, 2.55, 3.36, 4.50 | 0.95, 1.40, 1.56, 2.56 |
| Personalities lost a turn | 0.14 (16 in all) | 0.64 (72 in all) |

Hard lost more a turn than he did in 17 of the 20 games (difference 0.48, 95% interval 0.32 to 0.64).

The gap at the start of turn 4 is 1.15 Personalities: 0.70 from buying fewer and 0.45 from losing more. Hard bought fewer because fewer stood in its Provinces (4.65 over turns 1 to 3 against 5.70), not because it passed them over. Why its Provinces showed fewer is not explained; in 20 games it may be chance. From turn 4 the losses are the main cause, and the Provinces lost with them leave fewer cards to buy (2.69 Provinces at turn 5 against 3.45).

## Where the 72 went

66 of them died in battle while fighting (43 defending, 23 attacking).

| Hard defending, Force when the battles began | Battles | Units sent | Lost | Province fell |
| --- | --- | --- | --- | --- |
| Even or ahead | 3 | 6 | 6 | 2 |
| Behind, by no more than the Province's strength | 14 | 21 | 19 | 8 |
| Behind by more | 12 | 20 | 18 | 11 |

26 of those 43 died when every Province it had left was under attack, where it has to defend. The other 17 did not have to be there. In the same two "behind" cases he sent 42 units and lost 9: he had the actions to turn the battle.

| Hard attacking | Provinces | Units sent | Lost | Province fell |
| --- | --- | --- | --- | --- |
| Undefended | 20 | 28 | 0 | 17 |
| Defended, enough Force to take it | 9 | 14 | 6 | 2 |
| Defended, ahead but not enough | 15 | 23 | 11 | 2 |
| Defended, even or behind | 6 | 9 | 6 | 0 |

Force is counted once the defenders are placed, so some of these attacks looked better when they were declared. They still cost 17 units for 2 Provinces. He lost 3 units attacking in the same games.

So about 34 of the 72 losses (17 defending, 17 attacking) came in battles it could have stayed out of and did not have the Force for. That is an upper limit on what a rule could save: some of those units bought a turn or a Province.

## Recommendation

Do not add another rule that forces Personalities: `bodyfirst` (-41 games) and `firstbody` (-23) lost, and Hard already buys when it can. Work on what it risks instead:

1. The search values a unit at its Gold Cost plus Force and a Province at 12, whatever else is in play. Price the last few Personalities higher, as `hlHand` does for cards in hand.
2. Test that first on these battles, then in an arena on the MacBook.

Not built or measured.

## How to repeat it

`--filter buy-records` (`BuyRecords.cs`) and `--filter body-records` (`BodyRecords.cs`, new), with `L5R_HL_GAMES` naming the games.
