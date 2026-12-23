# Highlander: the check on block 12107, and the purchase rules restored

Issue #1623. Follows [2026-12-22-highlander-cheap-search.md](2026-12-22-highlander-cheap-search.md), where the bundle lost the purchase rules (`hlPress`, `hlProd`, `lkBuy`,
`lkMix`) and gained `hlActN=2` for speed, at a strength not shown to differ (-12 games, p = 0.39), with the previous bundle to be carried as an arm on fresh games. Mendon,
2026-12-20: "Yes and continue with the next step."

## Arena (block 12107, against `hard`)

The new bundle and three arms, all four together (2 workers each, 25-minute cutoff), Release build of main at the adoption. Each arm is paired with the new bundle on the same
games. Win rates are of decided games.

| Arm v `hard` | Win rate | Won where the bundle lost / lost where it won | Paired difference | p | Games cut off | Searches | Thinking a game |
| --- | --- | --- | --- | --- | --- | --- | --- |
| new bundle (no purchase rules, `hlActN=2`) | 55.1% (372 of 675) | | | | 9 | 36,589 | 174 s |
| previous bundle (purchase rules, no `hlActN`) | 58.6% | 100 / 79 | +21 | 0.13 | 14 | 46,932 | 227 s |
| `hlActN=1` | 56.0% | 38 / 32 | +6 | 0.55 | 8 | 37,091 | 156 s |
| `lkT=12`, `lkTD=16` | 55.4% | 11 / 10 | +1 | 1.00 | 10 | 37,284 | 173 s |

The previous bundle played its last 43 games alone on the machine, so its thinking time is if anything understated.

## Reading

- **The check did not hold.** On block 12106 the previous bundle was 12 games ahead (89 to 77); here 21 (100 to 79). Pooled, 189 to 156 over 1,368 games, p = 0.08 (two-sided
  sign test). Of the two changes, `hlActN=2` alone cost 3 games on block 12106 (p = 0.82), so the difference is the purchase rules'.
- **`hlActN=1` and shorter search limits change little** (+6 and +1 games); neither is adopted. Shorter limits change only 21 games of 684 because few searches reach 12 s.

## Conclusion

The purchase rules go back into `HighlanderRules`; `hlActN=2` stays. This is the bundle measured as "`hlActN=2`" on block 12106 (54.3% against `hard`, 227 s of thinking a
game there). Thinking is about 50 s a game more than the bundle without them; arena time, not a player's wait, is the constraint, and strength comes first.

## Next

Stage 4, the clocks (issue #1649): decision tests, screens, then the arena on block 12108 paired with this bundle.
