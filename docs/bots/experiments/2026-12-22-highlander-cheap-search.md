# Highlander: a cheaper Action search, and the bundle without the purchase rules

Issue #1623. Follows the interaction study ([2026-12-20-highlander-interactions.md](2026-12-20-highlander-interactions.md)), where the Action search carried the bundle's gain and
the purchase rules cost a minute of thinking a game for 4 games (not significant). Mendon, 2026-12-20, on dropping the purchase rules and making the Action search cheaper in one
run on block 12106: "start it." On adopting both if the final numbers held, and the next run: "Yes and continue with the next step."

## What was built

| Knob | What it does |
| --- | --- |
| `hlActN` | An Action-phase search in which no move spends anything (no equip, no ability with a Gold cost, no ability of a Holding) plays `hlActN` samples a move, not `lkN` (4). |

## Arena (block 12106, against `hard`)

The full bundle and three arms, all four together (2 workers each, 25-minute cutoff), Release build of this branch; 26 h 11 min. Each arm is paired with the full bundle on
the same games. Win rates are of decided games.

| Arm v `hard` | Win rate | Won where the bundle lost / lost where it won | Paired difference | p | Games cut off | Searches | Thinking a game |
| --- | --- | --- | --- | --- | --- | --- | --- |
| full bundle | 54.9% (363 of 661) | | | | 17 | 46,576 | 243 s |
| less the purchase rules (`hlPress`, `hlProd`, `lkBuy`, `lkMix`) | 53.7% | 83 / 91 | -8 | 0.60 | 8 | 35,266 | 196 s |
| `hlActN=2` | 54.3% | 38 / 41 | -3 | 0.82 | 15 | 46,445 | 227 s |
| both | 53.1% | 77 / 89 | -12 | 0.39 | 9 | 35,310 | 170 s |

The three arms finished first; the full bundle played its last games alone on the machine, so its thinking time is if anything understated. The count of searches does not
depend on load: without the purchase rules the bot searches a quarter less.

## Reading

- **No arm is measurably weaker.** The purchase rules have now cost 4 games (block 12105) and 8 (block 12106) to take out; pooled, 167 gained against 179 lost, p = 0.56.
- **Both together think 30% less** (170 s against 243 s a game) and reach the 25-minute cutoff about half as often (9 games against 17).
- **`hlActN=2` changes few games** (79 of 684) and saves about 16 s a game.

## Conclusion

Both are adopted: `HighlanderRules` loses `hlPress`, `hlProd`, `lkBuy`, `lkMix` (they stay as switches) and gains `hlActN=2`. The adoption is for speed at a strength not shown
to differ (-12 games, p = 0.39); the next run on block 12107 carries the previous bundle as an arm to check it on fresh games.

## Next

Block 12107, against `hard`, paired with the new bundle: the previous bundle (the check above), `hlActN=1`, and shorter search limits (`lkT=12`, `lkTD=16`).
