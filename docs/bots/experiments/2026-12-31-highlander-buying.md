# Highlander: when Mendon buys a Personality over a Holding (#1774)

## What was asked

Mendon, 2026-12-30: "The bot wasn't urgent enough about getting personalities in play against the dragon deck." On 2026-12-31, "Yes" to working out from his games when he buys a Personality over a Holding, and drafting a rule.

## His pattern

133 diagnosis games (the held-out games were not read). A turn is *costly* when a Personality takes Gold production out of the best set of fairly priced Holdings on offer, counted by total Gold.

| Own turn | No cost: he bought one | Costly: he bought one |
| --- | --- | --- |
| 1 | 9 of 13 | 8 of 87 |
| 2 to 4 | 164 of 167 | 33 of 44 |

Turn 1 is economy; from turn 2 he nearly always buys a Personality and a Holding, whatever the opponent has in play. Of several Personalities he takes one that costs the least production (190 of 197 times on turns 2 to 4).

## Today's bot already does nearly the same

The recorded bots bought a Personality in 7 of 64 costly turns 2 to 4, but most of those games are against older bots. Whole buying phases played out by today's Highlander, search on (`--filter buy-records`):

| Costly turns 2 to 4 | Bought a Personality | Production bought a turn |
| --- | --- | --- |
| Mendon's positions, Mendon | 33 of 44 | 4.3 |
| Mendon's positions, Highlander | 30 of 44 | 4.2 |
| Mendon's positions, Highlander's rules without search | 5 of 44 | 6.9 |
| The recorded bots' positions, the recorded bots | 7 of 64 | 6.2 |
| The recorded bots' positions, Highlander | 44 of 64 | 3.7 |

The purchase search (`lkBuy`, `lkMix`) makes the difference. The totals agree better than the turns: they made the same choice in 31 of 44.

## The game he complained about

`practice-20261230-150359-398`: no Personality was in the bot's row in the Dynasty phase of turns 1 and 2, and it bought one on each of turns 3 and 4. Border Keep had thrown two back on turn 1. That is what `hlBorder` changes, in the arena on block 12113.

## A rule drafted and dropped

`hlPair` bought one Personality each turn from turn 2, at the price and from the sources that keep the most Holdings. It bought one in all 44 costly turns and got 2.8 production (Mendon 33 and 4.3), so it overshoots him. Earlier rules that force Personalities lost games (`bodyfirst` -41, `firstbody` -23). It was not measured for strength and is not in the code.
