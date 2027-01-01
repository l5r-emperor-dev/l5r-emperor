# How often did the recent bot rules fall back? (#1811, 2026-12-31)

The order is `docs/bots/orders/2026-12-31-rule-fallback-mac.md`. Mendon asked: "how often are we measuring differences between a bot and a bot that falls back because the new logic is cutoff?"

## Answer

**Seldom, at the load of this check.** Of the moves the rules would change, the time limit hid 1% to 9%, depending on the rules, and no 95% range goes above 15%. None of the four rule sets was compared with itself to an extent that matters.

- **Arena results this supports:** block 12113 (`keep`), block 12112 (`danger`), and the Action-phase and purchase searches of blocks 12104 to 12107 (`act`, `buy`). Their "no clear difference" results are not explained by the time limit. Each of these rule sets changes about 8 to 15 moves a game.
- **The most affected** is the Action-phase search: 30 of 346 changes hidden (9%, range 3% to 15%). That makes its measured gain slightly too small, if anything.
- **What the clock does alone** (`none`): Highlander against itself differed in 2 of 2,691 decisions. About 89% of games (74% to 100%) would be played move for move the same. In the rest, a move differs by chance; that adds noise to an arena and favours neither side.
- **Where the limit bites:** no decision was cut off in turns 1 to 8 in any of the five checks `none` to `buy`. All the cut-offs are in later turns, nearly all in the Action phase.

Limits of this answer: it was measured on today's Highlander in both seats and on one Mac with 8 games side by side. The old arenas ran older code against other opponents, some with 10 games side by side. Blocks 12108 to 12111 and everything before 12104 were not checked. On the Windows PC the limit bites far more often: about a third of the Action searches, against 6% to 10% here (`2026-12-31-follower-value.md`).

## Results

Commit `5673952d`, Mendon's MacBook (Apple M5, 10 cores, 32 GB), mains power, CI runner off, 8 side by side, 30 minutes each, seed 0. No sample failed.

| Check | Result | Shown | Hidden | False | Hidden share (95% range) | False share (95% range) | Games unchanged (95% range) | Cut off a game, with / without | Minutes of thinking a game, with / without |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| `none` | TOO RARE | 0 | 0 | 2 | none | 100% (100% to 100%) | 89% (74% to 100%) | 3.1 / 3.2 | 5.9 / 5.9 |
| `keep` | READY | 128 | 2 | 2 | 2% (0% to 5%) | 2% (0% to 4%) | 0% (0% to 1%) | 3.4 / 3.6 | 6.5 / 6.8 |
| `danger` | READY | 124 | 8 | 4 | 6% (1% to 14%) | 3% (1% to 6%) | 0% (0% to 1%) | 4.2 / 4.5 | 6.3 / 6.5 |
| `act` | READY | 316 | 30 | 0 | 9% (3% to 15%) | 0% (0% to 0%) | 0% (0% to 0%) | 4.7 / 0.9 | 6.9 / 2.4 |
| `buy` | READY | 199 | 2 | 3 | 1% (0% to 3%) | 1% (0% to 3%) | 0% (0% to 0%) | 2.7 / 2.3 | 5.9 / 4.0 |
| `any` | NOT CLEAN | 8 | 0 | 17 | 0% (0% to 0%) | 68% (31% to 100%) | 64% (47% to 88%) | 3.5 / 3.7 | 6.2 / 6.3 |
| `longer` | NOT CLEAN | 0 | 0 | 12 | none | 100% (100% to 100%) | 61% (42% to 83%) | 1.0 / 3.3 | 6.5 / 6.2 |

`none` is TOO RARE by design. `any` and `longer` are about the limit itself, so their changes always count as false; they are read below. No check of a rule set was FIX FIRST or NOT CLEAN and no range crossed 20%, so the order's follow-up checks were not needed.

Load averages (1, 5 and 15 minutes; times in UTC):

| Check | Start | Load | End | Load |
| --- | --- | --- | --- | --- |
| `none` | 23:46 | 2.05 1.45 1.27 | 00:19 | 2.56 4.08 4.54 |
| `keep` | 00:19 | 2.56 4.08 4.54 | 00:53 | 2.52 4.53 5.11 |
| `danger` | 00:53 | 2.52 4.53 5.11 | 01:26 | 3.18 4.83 5.37 |
| `act` | 01:26 | 3.18 4.83 5.37 | 01:58 | 3.24 4.73 5.22 |
| `buy` | 01:58 | 3.24 4.73 5.22 | 02:33 | 2.04 4.10 4.90 |
| `any` | 02:33 | 2.04 4.10 4.90 | 03:07 | 2.47 4.11 4.90 |
| `longer` | 03:07 | 2.47 4.11 4.90 | 03:40 | 3.34 4.74 5.33 |

## Two ways to lose less to the limit

Decisions where either bot was cut off, and which bot played what the full search plays:

| Option | Only the option | Only today's bot | Both | Neither |
| --- | --- | --- | --- | --- |
| `lkAny`: keep the finished part of the search | 15 | 5 | 34 | 6 |
| `lkTA=32`: 32 seconds in the Action phase, not 16 | 12 | 0 | 34 | 9 |

- `lkTA=32` was never worse and cut the cut-off decisions from 55 to 17, for about 0.3 minutes more thinking a game. Net share better: 22% (range 9% to 43%).
- `lkAny` was better more often than worse, but the range includes no gain: 17% (-4% to 32%).
- Both rest on few positions: the 12 and 20 differences come from a handful of long, late turns. Playing what the full search plays is not proof of winning more; neither option has been in an arena.

## Recommendations

1. **The four rule sets:** nothing to fix.
2. **Arenas:** give both arms the same longer Action limit, `lkTA=32` or more. Here 95% of Action searches finish within 17 to 20 seconds. The follower arena already plans `lkTA=40` for both.
3. **The game:** `lkTA=32` for the Hard level is worth considering, more so on slower computers. The cost is that a late Action decision can take up to 32 seconds instead of 16. That changes how the bot plays, so it waits for Mendon's yes.
4. **`lkAny`:** leave it off; the longer limit does the same job without the wrong turns.

## By kind of search, for the checks that are not READY

`none`:

| Search | with: searches | cut off | without: searches | cut off | shown | hidden | false | limit that finishes 95% |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Action | 669 | 46 (7 %) | 669 | 47 (7 %) | 0 | 0 | 1 | 18.1 s |
| AttackDeclaration | 81 | 0 (0 %) | 81 | 0 (0 %) | 0 | 0 | 0 | 3.1 s |
| Battle | 297 | 0 (0 %) | 297 | 0 (0 %) | 0 | 0 | 0 | 3.7 s |
| CavalryDeclaration | 13 | 0 (0 %) | 13 | 0 (0 %) | 0 | 0 | 0 | too few |
| CavalryDefense | 4 | 0 (0 %) | 4 | 0 (0 %) | 0 | 0 | 0 | too few |
| DefenseAssignment | 49 | 0 (0 %) | 49 | 0 (0 %) | 0 | 0 | 0 | 9.1 s |
| Dynasty | 505 | 7 (1 %) | 505 | 7 (1 %) | 0 | 0 | 1 | 10.3 s |

`any`:

| Search | with: searches | cut off | without: searches | cut off | shown | hidden | false | limit that finishes 95% |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Action | 648 | 49 (8 %) | 648 | 51 (8 %) | 8 | 0 | 14 | 19.0 s |
| AttackDeclaration | 77 | 0 (0 %) | 77 | 0 (0 %) | 0 | 0 | 0 | 3.3 s |
| Battle | 291 | 0 (0 %) | 291 | 0 (0 %) | 0 | 0 | 0 | 3.8 s |
| CavalryDeclaration | 13 | 0 (0 %) | 13 | 0 (0 %) | 0 | 0 | 0 | too few |
| CavalryDefense | 4 | 0 (0 %) | 4 | 0 (0 %) | 0 | 0 | 0 | too few |
| DefenseAssignment | 47 | 0 (0 %) | 47 | 0 (0 %) | 0 | 0 | 0 | 9.1 s |
| Dynasty | 490 | 7 (1 %) | 490 | 8 (2 %) | 0 | 0 | 3 | 10.2 s |

`longer`:

| Search | with: searches | cut off | without: searches | cut off | shown | hidden | false | limit that finishes 95% |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Action | 653 | 10 (2 %) | 653 | 48 (7 %) | 0 | 0 | 12 | 18.8 s |
| AttackDeclaration | 79 | 0 (0 %) | 79 | 0 (0 %) | 0 | 0 | 0 | 3.4 s |
| Battle | 292 | 0 (0 %) | 292 | 0 (0 %) | 0 | 0 | 0 | 3.9 s |
| CavalryDeclaration | 13 | 0 (0 %) | 13 | 0 (0 %) | 0 | 0 | 0 | too few |
| CavalryDefense | 4 | 0 (0 %) | 4 | 0 (0 %) | 0 | 0 | 0 | too few |
| DefenseAssignment | 48 | 0 (0 %) | 48 | 0 (0 %) | 0 | 0 | 0 | 9.3 s |
| Dynasty | 501 | 7 (1 %) | 501 | 7 (1 %) | 0 | 0 | 0 | 10.3 s |
