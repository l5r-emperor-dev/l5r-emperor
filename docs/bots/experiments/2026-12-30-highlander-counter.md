# Highlander: weighing the counter-attack before attacking (#1770)

## What was asked

Mendon's answer to T3 of the thirty decisions (`docs/bots/interviews/2026-12-26-thirty-decisions.md`):

> There is a math that a bot needs to perform regarding estimating how many provinces an opponent can destroy in a counter attack.

The attack search stops at the end of the bot's own attack, so units it sends cost nothing by being bowed on the opponent's turn. Playing on through that turn (`lkFar`, block 12110) showed no clear gain and left 47 games undecided against 13. This is an estimate instead. On 2026-12-30 Mendon answered "Yes" to building it, switched off by default.

## What was built, off unless named

`hlCounter` (`TrainingOpponent.Counter.cs`): at the end of an attack's playout, count the Provinces the opponent can destroy next turn, on Force alone.

- They attack with every unit that may attack, straightened, on the number of Provinces that costs the bot most, with even margins over Strength.
- The bot defends with its unbowed Personalities at home (those that attacked are bowed) and the face-up ones in its Provinces that it can still pay for. The defenders see the attack first.
- Each Province lost costs `hlCounterW` (60) percent of a Province; losing every one left costs `hlCounterL` (50) more. Not attacking is charged the same way, so only the difference counts.

It reads the bot's own view only. It does not count cards in either hand.

## Is the estimate right?

`--filter counter-records`, on the diagnosis games: 1,557 turns in 133 games, both seats, the estimate at the end of a turn's attack against what the opponent's next turn did.

| Predicted lost | Mendon strikes: turns | Average lost | Bot strikes: turns | Average lost |
| --- | --- | --- | --- | --- |
| 0 | 576 | 0.23 | 677 | 0.07 |
| 1 | 183 | 0.93 | 67 | 0.39 |
| 2 | 41 | 1.56 | 5 | 1.00 |
| 3 or 4 | 8 | 1.13 | 0 | |

About 0.7 of a Province for each one predicted against Mendon and 0.4 against a bot: the default weight of 60 lies between. Where it predicted that every Province left would fall, all did in 67 of 79 turns against Mendon and 4 of 9 against a bot. The weight was chosen on these games, so this table is not an independent test of it.

## What it changes

| Check | Without | With |
| --- | --- | --- |
| Interview decisions | 24 of 49 | 24 of 49, the same moves |
| Attack or not, Mendon's seat (`attack-records`) | 449 of 556 as he did | 454 of 556 |
| Which Province (`attack-targets`), Infantry | 58 of 96 | 58 of 96 |
| Which Province, Cavalry | 35 of 53 | 35 of 53 |
| Attacks from the bot's seat (`L5R_ATTACK_SEAT=1`), 377 decisions | 160 | 144 |

- In Mendon's seat it changed five decisions, all from attacking to staying home, and he stayed home at all five. Five of five is p = 0.06 two-sided.
- In the bot's seat, where the counter-attack threatens more, it changed 18 of 377: 16 attacks became none and 2 took another shape. The unchanged bot asked twice gave the same answer every time. At a weight of 100 it changed 21, so the result depends little on the weight.

Whole games with the rule on, against Conan on block 12112's deals (soundness, not strength): 38 games, 23 to 14, one stopped at the 25-minute limit; no stall, illegal move or exception.

## Verdict

**Off, strength not measured.** Eighteen changes in 133 games is too few for the usual 684-game run (about 14 hours) to show a gain: that run reliably finds only about 7 points. It should be measured together with other rules, in one arena run on block 12113, which is still unused.

**Later.** Measured with three other rules on block 12113: no clear difference (`2026-12-30-highlander-spare-border.md`). On since 2026-12-31 by Mendon's decision.
