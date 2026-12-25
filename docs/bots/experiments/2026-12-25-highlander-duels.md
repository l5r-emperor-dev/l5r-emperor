# Highlander stage 5: duels, discards and card rules (`hlDuel`, `hlKeep`, `hlRedraw`, `hlLoad`)

Issue #1677; `HIGHLANDER_ARCHITECTURE.md` stage 5, interview positions Q9, Q10, Q13, Q14, Q15 and Q20. `hlDuel` is off unless named; the other three are in the bundle since issue #1687.

- **`hlDuel`**: focus or strike by Mendon's thresholds: strike when the duel is lost, more than 5 ahead, or 75% likely to be won (50% for a deck without many Duelists).
- **`hlKeep`**: a Holding is not discarded while the hand and one more Personality cost more than the bot's Gold.
- **`hlRedraw`**: an ability costing the whole hand waits until nothing can be attached and at most one card is of use.
- **`hlLoad`**: against a free send-home, a unit that already beats every Province gets no further attachment in the Action phase.

## Decision tests

Highlander passes 3 of the 19 interview positions without the rules of stages 4 and 5, 5 with stage 4's and 10 with both. Q9, Q13, Q14, Q15 and Q20 are among those gained; two others
(Q2, Q12) may be search noise. The regression `duel-card-rules` holds Q13, Q15 and Q20.

## Arena (block 12109, against `hard`)

The bundle and three arms, all four together (2 workers each, 25-minute cutoff), Release build, 684 games each, 2026-12-24 to 25. Each arm is paired with the bundle on the same games.
Win rates are of decided games. The machine also ran about 20 minutes of client captures, all four arms alike.

| Arm v `hard` | Win rate | Won where the bundle lost / lost where it won | Paired difference | p | Undecided | Games that went differently | Thinking a game |
| --- | --- | --- | --- | --- | --- | --- | --- |
| bundle | 54.5% (365 of 670) | | | | 14 | | 223 s |
| `hlDuel` | 53.4% (358 of 671) | 14 / 22 | -8 | 0.24 | 13 | 175 | 216 s |
| `hlKeep`, `hlRedraw`, `hlLoad` | 54.4% (363 of 667) | 28 / 28 | 0 | 1.00 | 17 | 275 | 231 s |
| all four | 54.3% (365 of 672) | 35 / 35 | 0 | 1.00 | 12 | 337 | 218 s |

## Reading

- **No arm is stronger.** The three discard and card rules change more games than any other arm of this stage or the last, and as many for the worse as for the better.
- **`hlDuel` leans the wrong way**, most of it with Crane Dominance (4 gained, 8 lost), a deck that duels; the same 4 and 8 appear with all four rules on. 36 changed games do not
  settle it.
- **The three card rules were measured together,** so a good one and a bad one could hide each other.

## Conclusion

None is adopted on strength. `hlFinal` (stage 4) joins the bundle here by Mendon's ruling of 2026-12-24, "final-turn: yes": +3 games on block 12108,
p = 0.51. The three card rules joined it on 2026-12-25 (issue #1687): asked whether they go on for the same reason, playing as he described
at no measured cost, Mendon answered "yes". `hlDuel` stays off.

## Next

The bot ladder (`docs/decisions/2026-12-22-bot-ladder-gideon.md`): Highlander to Hard. Next fresh block 12110.
