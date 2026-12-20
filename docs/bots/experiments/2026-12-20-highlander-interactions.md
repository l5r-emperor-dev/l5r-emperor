# Highlander: interaction effects in the stage 2 bundle

Issue #1594. On block 12104 the stage 2 bundle ([2026-12-19-highlander-stage2.md](2026-12-19-highlander-stage2.md)) gained 50 games paired against plain Highlander, and
the Action search alone 20: the other rules seemed to help only together. Mendon, 2026-12-18: "After that, we probably need to start looking at interaction effects in order to
tease out better win conditions."

## What was built

A `highlander` arm's rule list may now take a rule or a knob out of the bundle: `-name` (for example `L5R_HL_RULES=-hlAct,-hlActFar`). Checked in `bot-level`.

## Arena (block 12105, against `hard`)

The full bundle (`highlander`) and four arms, each the bundle less one group, all five together (2 workers each, 25-minute cutoff), Release build of this branch; 29 h 9 min.
Each arm is paired with the full bundle on the same games.

| Arm v `hard` | Win rate | Won where the bundle lost / lost where it won | Paired difference | p | Games cut off | Thinking a game |
| --- | --- | --- | --- | --- | --- | --- |
| full bundle | 58.8% (388 of 660) | | | | 16 | 269 s |
| less the Action search (`hlAct`, `hlActFar`) | 50.4% | 66 / 121 | **-55 games** | **0.0001** | 0 | 79 s |
| less the defence rules (`hlDefPass`, `hlDefOne`) | 58.1% | 21 / 26 | -5 | 0.56 | 14 | 266 s |
| less the purchase rules (`hlPress`, `hlProd`, `lkBuy`, `lkMix`) | 57.9% | 84 / 88 | -4 | 0.82 | 6 | 208 s |
| less `favorhold` | 57.8% | 12 / 18 | -6 | 0.36 | 16 | 269 s |

## Reading

- **The Action search carries the gain.** Without it the bundle plays at plain Highlander's level (50.4% here, 51.8% on block 12104): the other rules add nothing without it.
- **No other group is needed alone.** Taking out the defence rules, the purchase rules or the Favor costs 4 to 6 games each, none near significance. If each is worth that much,
  together they would account for about 15 of block 12104's 33 games between the bundle and the Action search alone; the rest is most likely chance on that block.
- **The purchase rules cost a minute of thinking a game** (269 s against 208 s) and most of the cut-off games that are not the Action search's (16 against 6).

The bundle stays as adopted: no group measured worse than it.

## Next

- The bundle against the Action search alone on one fresh block, to settle whether the three groups together add anything.
- A cheaper Action search (fewer samples where the move costs nothing), so fewer games reach the cutoff.
