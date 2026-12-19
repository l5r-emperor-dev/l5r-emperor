# Highlander stage 2: defence, Action-phase moves, the Favor, and a bundle

Issue #1586. Stage 2 of [the architecture brief](../HIGHLANDER_ARCHITECTURE.md) (defence, the playout through the next turn), with the other departures from Mendon's moves that
#1577's fork test priced ([2026-12-17-highlander-fit.md](2026-12-17-highlander-fit.md)): Action-phase abilities Hard uses where he passes, the Imperial Favor spent in battle.
Mendon, 2026-12-18: "let's continue. we'll build all of these rules. Anything with a clear improvement gets included. After that, we probably need to start looking at interaction
effects in order to tease out better win conditions." And: "we may need to add multiple rules together or even do a run where we try all of them together."

## What was built (all in the search, `TrainingOpponent.Lookahead.cs`, off unless named)

| Rule | What it does |
| --- | --- |
| `hlAct` | Action-phase moves are searched (as `lkAct`), with passing always among them. |
| `hlActFar` | Those playouts run through the bot's own next attack, so what an ability gains for later turns counts. |
| `hlActCost` | Under `hlAct`, only a move that spends something is searched: an equip, an ability with a Gold cost, an ability of a Holding. |
| `hlDefPass` | Not defending is always one of the defences searched (Mendon: decline what cannot hold). |
| `hlDefFar` | Defence playouts run through the bot's next attack. |
| `hlDefOne` | With `lkVar`, one more defence shape: one defender to each threatened Province, the strongest to the most threatened. |
| `lkTD` | A defence search's time limit in seconds (default `lkT`). |

## Thinking time (no time limit, 37 games with every rule on, 72 without; Crab Control and Lion preset piloting)

At the arena's speed (about 8 ms a playout decision under load):

| | `highlander` | every rule on |
| --- | --- | --- |
| A search, 60% / 95% / 99% finish within | 1.3 s / 3 s / 4 s | 5 s / 12 s / 16 s (defence 22 s) |
| Thinking a game, mean | 36 s | 6.3 min |

Mendon asked for the time at the 60%, 95% and 99% points; the 99% limits (`lkT=16`, `lkTD=22`) add about 20 s a game over today's 10 s limit. Almost all of the extra thinking is
`hlAct`'s search (about 35 a game).

## Screens (fork test from Mendon's positions, 124 diagnosis games, 8 samples a position, against `highlander`)

| Phase | Arm | Positions that differ | Win rate there, arm / base | Samples won only by arm / only by base | p (samples) |
| --- | --- | --- | --- | --- | --- |
| Defence | `hlDefPass` | 31 | 65.7% / 62.1% | 34 / 25 | 0.30 |
| | `hlDefFar` | 67 | 55.4% / 60.1% | 35 / 60 | **0.013 (worse)** |
| | `hlDefOne` | 9 | 59.7% / 51.4% | 11 / 5 | 0.21 |
| | all three | 80 | 55.2% / 57.3% | 60 / 74 | 0.26 |
| | `hlDefPass`, `hlDefOne` | 40 | 64.4% / 59.7% | 45 / 30 | 0.11 |
| Battle | `favorhold` | 65 | 73.5% / 72.9% | 22 / 19 | 0.76 |
| | `readI` | 146 | 75.3% / 75.6% | 44 / 48 | 0.76 |
| Action | `hlAct` | 1,097 | 69.2% / 67.9% | 540 / 430 | <0.001 |
| | `hlAct`, `hlActFar` | 724 | 58.5% / 55.6% | 597 / 431 | <0.001 |
| | `lkAct` | 754 | 68.4% / 67.3% | 370 / 304 | 0.012 |
| | `hlAct`, `hlActFar` (again) | 768 | 59.1% / 56.2% | 622 / 444 | <0.001 |
| | `hlAct`, `hlActFar`, `hlActCost` | 294 | 52.0% / 50.1% | 256 / 212 | 0.047 |

The Action search through the next attack is the largest gain any screen has found, and it plays Mendon's move a third of the time there (`highlander` a fifth). Restricting it to
moves that spend something keeps a quarter of the gain, so it is not used. `hlDefFar` loses and is dropped.

## Arena (block 12104, against `hard`)

Three arms together, all at `lkT=16, lkTD=22`, 25-minute cutoff, Release build of this branch; 15 h 37 min. "Every rule that did not lose" is `hlAct, hlActFar` with
`hlDefPass, hlDefOne, favorhold, hlPress, hlProd, lkBuy, lkMix` (#1584's purchase rules that leaned positive included).

| Arm v `hard` | Win rate | Won where plain lost / lost where plain won | Paired difference | p | Games cut off |
| --- | --- | --- | --- | --- | --- |
| `highlander` (A/A) | 51.8% (353 of 681) | | | | 0 |
| + `hlAct`, `hlActFar` | 54.4% (362 of 665) | 118 / 98 | +20 games | 0.20 | 11 |
| + every rule that did not lose | 59.5% (390 of 655) | 121 / 71 | **+50 games** | **0.0004** | 18 |

Against the Action search alone, the full bundle gains 106 games and loses 73 (+33, p = 0.017). It gains with 15 of the 19 decks it pilots.
Mean thinking a game: 31 s, 239 s, 289 s.

## Conclusion

The bundle is adopted into `HighlanderRules`, with its search limits. No rule in it but the Action search showed a clear gain alone (the purchase search was null alone in the
arena, #1584), yet together they gain more than the Action search does: the rules help each other. Which of them carry the gain is the next question (interaction effects).
