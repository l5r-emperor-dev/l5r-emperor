# Highlander stage 6: attack with a reason, and hold the Cavalry (issue #1695)

From Mendon's thirty decisions (`docs/bots/interviews/2026-12-26-thirty-decisions.md`). He approved building the attack and Cavalry rules and measuring them with and without the longer
look-ahead on 2026-12-26 ("yes").

## The rules

- **`hlWhy`**: an attack is searched only when the army sent has at least 80% (`hlWhyN`) of the Force of every unbowed defender together or, with no defender, beats a Province it goes to. One unit
  of several is never sent alone. Whether to make an attack that qualifies is still searched.
- **`hlCav`**: the Infantry step holds the Cavalry back, and the Cavalry step is searched against the defence as placed.
- `lkFar`, `lkAny` (existing switches): the attack is played out through the opponent's next attack.

## What the thresholds come from

`--filter attack-records` lists his attack declarations in the 124 diagnosis games: 511 with a unit able to attack, 338 of them attacks. Force counts unbowed units.

| His army | Declarations | He attacked | Highlander | with `hlWhy` at 100% |
| --- | --- | --- | --- | --- |
| beats the weakest Province plus every defender | 254 | 93% | 96% | 96% |
| beats every defender only | 93 | 61% | 77% | 74% |
| neither | 164 | 27% | 54% | 1% |

- When defenders outweigh his army he attacks 1 time in 41 below half their Force, 9 in 52 from there to 80%, and 19 in 39 from 80% up. That is where 80% comes from.
- He sent one unit of several in 14 of 338 attacks.
- Agreement on attack or not: Highlander 386 of 511, `hlWhy` at 100% 412, at 80% 418 (worked out from the two arms' answers, not asked again), `hlWhy,lkFar,lkAny` 364 because it attacks too
  seldom (243 times). The threshold was chosen on these same games, so this is a fit, not a test. The held-out games were not read.
- On the 16 thirty-decision positions about attacking, `hlWhy,hlCav` (at 100%) makes his move at 13, against 4 before. Q17, an outnumbered attack he called a fair gamble, is lost: 11 Force
  against 15 is under the threshold.

## Arena, planned before the run

Block 12110, one seed, 684 games an arm, against `hard`, Release build, four arms together with 2 workers each and a 25-minute cutoff a game:

| Arm | Rules added to Highlander |
| --- | --- |
| `e-base` | none |
| `e-why` | `hlWhy` |
| `e-cav` | `hlWhy,hlCav` |
| `e-far` | `hlWhy,hlCav,lkFar,lkAny` |

Each arm is paired with `e-base` on the same games. An arm is stronger at p below 0.05 two-sided; undecided games are reported, because `lkFar` stalled games in November. No extension of the
block. Agreement with Mendon is not strength: a rule that does not lose may still be adopted, by his decision.

## Arena result, 2026-12-27

Block 12110 against `hard`, 684 games an arm, 123,750 s for the four together. No error other than the 25-minute cutoff; games with a refused command: 12, 11, 10 and 10 in the order below.

| Arm | Won | Lost | Undecided | Win rate, decided | Against `e-base` on the games both decided | p two-sided | Mean game |
| --- | --- | --- | --- | --- | --- | --- | --- |
| `e-base` | 396 | 275 | 13 | 59.0% | | | 243 s, 13.8 turns |
| `e-why` | 394 | 271 | 19 | 59.2% | +39 / -38 | 1.00 | 266 s, 14.2 turns |
| `e-cav` | 393 | 271 | 20 | 59.2% | +50 / -49 | 1.00 | 264 s, 14.2 turns |
| `e-far` | 366 | 271 | 47 | 57.5% | +71 / -69 | 0.93 | 362 s, 17.2 turns |

No arm is shown to be stronger. `lkFar,lkAny` leaves 47 games undecided against 13 and takes half as long again, so it stays off. `hlWhy` and `hlCav` neither gain nor lose measurably; whether they go on because they play more like Mendon is his decision, after the targeting run on block 12111 (#1698), which tests them again with `hlAim`. All stay off here.
