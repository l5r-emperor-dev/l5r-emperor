# The Second-Battle Rule (issue #1796, ruling R-127)

Mendon reported it from a practice game: Moto Taigo attacked, his battle resolved, Conqueror kept him unbowed, and Moto House Guard then moved him into a second battle. The engine did not have the rule.

## The rule in the engine (rules revision 26)

- **Who:** every unit in the attacking army at any point while its battle resolves. Not a defender, and not an attacker who left before the resolution.
- **What:** he does not move to, switch to, or get assigned to another battlefield. The action may still be used; its costs are paid and its other effects happen. "If he is now there" and "straighten him if he moved" see that he did not move.
- **How long:** until that Attack Phase ends. Straightening does not remove it, and it applies whatever the card that moves him says (Back to the Front).

| Card | Reading |
|---|---|
| Ambush, Shinobi Assault, Chikushudo's Trickery | a battle in the Action Phase: nobody is marked, and its attackers may attack in the Attack Phase |
| Aramasu's Legacy | its own Attack Phase: its attackers are marked until that phase ends |
| Retribution, Hofukushu's Vengeance, The Perfect Moment | a new Attack Phase begins with nobody marked |
| Two Fronts, Surprise Attack, The False Route | the same Attack Phase: the rule applies |

## What the players see

- The status is public: the engine sends it to both seats as an ordinary card restriction, kind `secondBattle`, and the client draws Mendon's banner for it with the sentence on hover. The online format did not change.
- The banner is on the card, over the artwork just below the Force and as wide as the Force box (Mendon chose version A of the mockup, issue #1800). It turns with the card. Every other status icon stays beside the card.
- It is a signifier, not a game token (Mendon, 2026-12-31): the engine keeps it apart from the card's tokens, so nothing targets, counts, moves or removes it. Clicking it selects the Personality.
- Before a player confirms an action that would move such a unit, the game says it will not move and asks whether to continue. This uses the same question as a refused change of control.

## The bot

The engine names the units on each option. The bot drops them from its choices, drops an action left with nobody to move, and moves another unit where it has one. It does not count the attacks printed on a marked enemy unit at home as attacks that may still arrive. See `TrainingOpponent.SecondBattle.cs`.

## Not included

A marked unit is not shown as "may not attack" in general. The bots use that mark to estimate the next turn, when he is free again.
