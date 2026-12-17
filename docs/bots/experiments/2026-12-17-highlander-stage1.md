# Highlander stage 1: cards in battle

Issue #1576. Stage 1 of [the architecture brief](../HIGHLANDER_ARCHITECTURE.md) section 6: the battle ledger, passing when ahead, and the worth of a card, each as its own switch on
the `highlander` arm, measured alone and together against Hard.

## What was built

All three live in the battle search (`TrainingOpponent.Lookahead.cs`) and are off unless named; `Hard()` and the Contender are unchanged.

| Rule | What it does |
| --- | --- |
| `hlPass` | In a battle the bot is ahead in on paper (`BattlePolicy.Odds.Satisfied`), passing is always one of the moves searched. Before, the search compared the Contender's top three moves, which rarely included passing. |
| `hlPassAll` | Passing is always searched in a battle, ahead or not; nothing is barred. Added after the first batch (below). |
| `hlLedger` | Passing is always searched in a battle, and a move whose playouts end the attack exactly as passing does (the same winner, the same standing Provinces, the same Personalities, Followers, Items and Spells in play on both sides) on every sample is not played: Mendon's rule that a card is played only if it changes the result. |
| `hlHand` | In the search's score, the k-th card in hand is worth `lkC` times (1 + `hlHx` / k), `hlHx` 1: the last card counts double. |

Tools: `--filter highlander-agree` now scores searching arms (`label:+rule,...` is Highlander plus those rules, with a sampler of the replayed game), and
`--filter highlander-decisions` prints the search's lines under each position with `L5R_HL_LOG=1`. Regression: `--filter battle-ledger` (interview position Q18, where Hard spends a
bow and the ledger passes).

## Decision tests (19 interview positions)

Plain `highlander` passes 1 (Q17). `hlPass` 1; `hlLedger` 2 (Q17, Q18); `hlHand` 2 (Q12, Q17); all three 3 (Q12, Q17, Q18); `hlPassAll` 1; `hlPass` with `hlHand` 2 (Q12, Q17).
Q11 (Breath of the Heavens) and Q19 (Overcome Adversity) still play the card: at Q19 the playouts score passing about a Province worse, which points at the playout opponent
(stage 2), not at the candidates.

## Agreement with Mendon's Battle actions (124 diagnosis games, 1,879 decisions with a real choice)

| Arm | Same move | Same pass-or-act | Passes (Mendon 43.5%) | Passes when ahead on paper, 895 (Mendon 51.6%) |
| --- | --- | --- | --- | --- |
| `hard` | 36.3% | 76.2% | 26.1% | 26.5% |
| + `hlPass` | 41.3% | 77.4% | 36.1% | 47.8% |
| + `hlLedger` | 47.6% | 72.0% | 58.2% | 65.6% |
| + `hlHand` | 36.3% | 76.3% | 26.3% | 26.7% |
| all three | 47.5% | 72.1% | 58.2% | 65.4% |

## Arena, first batch (block 12101)

One seed, 684 games an arm, all five together under equal load (2 workers each, 10-minute cutoff), Release build of d5222bcb; 7 h. Each arm is compared with the plain `highlander`
run on the same games: the two differ only where the rule changed a decision, so the games one won and the other lost are the evidence (exact two-sided sign test).

| Arm v `hard` | Win rate | Won where plain lost / lost where plain won | Paired difference | p |
| --- | --- | --- | --- | --- |
| `highlander` (A/A) | 48.9% (333 of 681) | | | |
| + `hlPass` | 51.0% | 26 / 12 | **+2.0 points** | 0.034 |
| + `hlLedger` | 45.0% | 44 / 71 | **-3.9 points** | 0.015 |
| + `hlHand` | 49.6% | 15 / 10 | +0.7 points | 0.42 |
| all three | 44.0% | 42 / 76 | **-5.0 points** | 0.002 |

The A/A is 48.9% this time, so block 12100's 45.7% was most likely chance.

**Why the ledger loses.** In the ledger's lost games it barred a move 4,899 times. Against passing's score in the same search, the barred move scored the same 2,587 times, higher 535
times and lower 1,777 times. The lower ones the search would have passed on anyway once passing was searched (that is `hlPass`'s gain). The equal ones are mostly free abilities in play,
which cost nothing and guard against what the samples cannot see; the higher ones gain something the battle's result does not record (Honor, cards, Gold). Barring those is the loss.
The ledger plays most like Mendon (47.6% same move) but the likeness comes from barring moves that win games. It is shelved in this form; its useful half is `hlPassAll`.

## Arena, second batch (block 12102)

Plain `highlander`, `hlPass` again, `hlPassAll`, and `hlPass` with `hlHand`, all against `hard`, under equal load, Release build of 449f4226; 6 h 32 min.

| Arm v `hard` | Win rate | Won where plain lost / lost where plain won | Paired difference | p |
| --- | --- | --- | --- | --- |
| `highlander` (A/A) | 47.4% | | | |
| + `hlPass` | 48.2% | 24 / 18 | +0.9 points | 0.44 |
| + `hlPassAll` | 47.7% | 40 / 38 | +0.3 points | 0.91 |
| + `hlPass` and `hlHand` | 48.7% | 31 / 22 | +1.3 points | 0.27 |

`hlPass` gains again, by less: over both blocks it won 50 games plain lost and lost 30 plain won, +1.5 points, p = 0.033. Passing searched in every battle (`hlPassAll`)
gains nothing: the gain is in passing when ahead. `hlHand` stays null: alone 15 to 10 on block 12101; with `hlPass` 31 to 22 on block 12102, against `hlPass` alone 24 to 18, a difference within chance.

## Conclusion

`hlPass` joins `BotContext.HighlanderRules`, so the `highlander` arm is now Hard with `hlPass`. `hlLedger` is shelved (it costs 3.9 points: it bars free abilities and gains
outside the battle), `hlPassAll` and `hlHand` stay off. The rules stay in the registry for later stages: the weight fit of issue #1577 finds no support for `hlHand`'s shape either.

Stage 1 moved Highlander about 1.5 points against Hard. The rest of the cards-in-battle gap is in what a card is worth to the score, which the weight fit (#1577) measures
from Mendon's decisions, and in the playout opponent (stage 2; Q19).

## Decisions

- Mendon, 2026-12-16: "we should drop holder from the tests going forward."
- Mendon, 2026-12-17: "Let's not do Contender and champion checks. I think they're going to be a lot of wasted cycles." The architecture brief's guards line is amended.
