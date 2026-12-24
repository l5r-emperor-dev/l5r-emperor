# Highlander stage 4: the clocks (`hlFinal`, `hlRace`)

Issue #1649; `HIGHLANDER_ARCHITECTURE.md` stage 4, interview positions Q4 and Q6. Both rules are off unless named.

- **`hlFinal`**: when the opponent wins at the start of their next turn, every remaining Province is attacked, the units split so the margins over Province Strength are as even as
  possible, when the army can take them all; in the Action phase no move bows one of the bot's own Personalities.
- **`hlRace`**: when the opponent reaches 40 Honor sooner than the bot at both sides' recent rates, and within three rounds, "no attack" is not among the attacks searched.

## Decision tests

Without the rules Highlander passes 3 of the 19 interview positions; with both, 5: Q4 and Q6 are the two gained and nothing else changes.

## Arena (block 12108, against `hard`)

The bundle and three arms, all four together (2 workers each, 25-minute cutoff), Release build, 684 games each, 2026-12-23 to 24. Each arm is paired with the bundle on the same
games. Win rates are of decided games. The run was stopped once and resumed, and shared the machine with CI jobs and test runs, all four arms alike.

| Arm v `hard` | Win rate | Won where the bundle lost / lost where it won | Paired difference | p | Games cut off | Games that went differently | Thinking a game |
| --- | --- | --- | --- | --- | --- | --- | --- |
| bundle | 55.5% (371 of 669) | | | | 15 | | 217 s |
| `hlFinal` | 56.1% (374 of 667) | 6 / 3 | +3 | 0.51 | 17 | 75 | 213 s |
| `hlRace` | 55.4% (371 of 670) | 8 / 9 | -1 | 1.00 | 15 | 116 | 213 s |
| both | 55.3% (370 of 669) | 7 / 9 | -2 | 0.80 | 14 | 124 | 213 s |

"Went differently" compares the turn count, Honor, Provinces, Personalities and action counts at the end. Part of it is the search's wall-clock limit, not the rules; the share was not
measured (no arm repeats the bundle).

## Reading

- **Neither rule changes the result measurably.** Between 9 and 17 paired games changed winner in each arm, with no direction.
- **The bundle lost 54 of 684 games to an Honor victory** (241 to a military one), so there was little for either rule to win back. `hlRace` did not reduce it (59 with the rule, 61
  with both; `hlFinal` 54).
- **`hlFinal` acts when the game is nearly lost.** Only lost and cut-off games keep a log. In the arm with it, 27 of those logs have a final turn on which the rule acted, with 12
  all-in attacks between them; how often it acted in games the bot won is not known.

## Conclusion

Neither rule is adopted: the bundle is unchanged and both stay in the registry, off. They do what Mendon described at Q4 and Q6; whether to turn `hlFinal` on for that reason alone, at no
measured cost, is his to decide.

## Next

Stage 5 (issue #1677): duels, discards and card rules, on block 12109.
