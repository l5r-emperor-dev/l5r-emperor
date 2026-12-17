# Highlander stage 0: the test bed (issue #1568)

Stage 0 of `docs/bots/HIGHLANDER_ARCHITECTURE.md`. It builds what the later stages are measured with and changes no bot that anyone plays. The baseline arena run is **not** in this note; it
is a long run and Mendon is told before it starts.

## What was built

- **`BotContext.Highlander()`** and the tournament arm `highlander`. It is Hard exactly (`HighlanderRules` is empty), plus the rules named in `L5R_HL_RULES` for an arm under test.
- **The sparring rule `hold`** (`TrainingOpponent.Triage.cs`) and the arm `holder` (`BotContext.Holder()`, the Contender's tuned rules plus `hold`, no search). Ahead on paper at any margin,
  nothing that costs Gold or a card from hand is played; `holdall` holds abilities in play too. A Reaction is never held. Regression: `triage/Hold`.
- **Decision tests** (`--filter highlander-decisions`, `docs/bots/highlander/decisions.json`): 19 positions from the three interview rounds, each with the move wanted or the fault to avoid.
  Left out: Q5 and Q10 (no single move was named), Q21 and Q23 (his own loose play, at his word), Q24 (Hard's move there wins the game by search).
- **Agreement with Mendon's Battle actions** (`--filter highlander-agree`): an arm's rules alone against his recorded Battle actions in the 124 diagnosis games.

## Results

**Decision tests, arm `highlander` (equal to Hard), with its search: 1 of 19.** Only Q17 passes, the guard that the outnumbered attack is still declared. At all 19 positions the arm's move
is the move the extraction of 2026-12-15 recorded for Hard, so rebuilding a game with the arm deciding one seat reproduces Hard's play.

**Agreement on his 1,879 Battle actions with a real choice (rules only, no search):**

| Rules | Same move | Same pass-or-act | Passes (Mendon 43.5%) | Passes when ahead on paper, 895 decisions (Mendon 51.6%) |
| --- | --- | --- | --- | --- |
| Contender | 32.4% | 72.4% | 21.6% | 22.0% |
| Contender + `hold` | 40.0% | 75.8% | 31.6% | 43.1% |
| Contender + `hold`, `holdall` | 43.4% | 71.6% | 48.7% | 79.2% |

"Same move" counts a pass by both as the same move. Read with care:

- Mendon passes twice as often as the Contender, and half the time when he is ahead on paper. This is the measured form of what he said in rounds 2 and 3.
- `hold` moves the Contender toward him on every column. It is the first sparring opponent.
- `holdall` passes far more than he does when ahead (79% against 52%) and loses ground on pass-or-act. Its higher "same move" is passes agreeing with passes. It is not used.
- The gap that remains under `hold` (43% against 52% when ahead, and 40% same move) is what tuning the playout opponent has to close.

## What this does not show

- The results above come before any arena game; the baseline below is the first.
- Agreement is with one player, on games he won; it measures likeness, not strength.
- The decision tests are few and each is one position. They catch a rule that is missing, not a rule that is right in general.

## Baseline (block 12100)

Run on 2026-12-16 in a worktree of main at 893839c6, Release build. One seed (12100), development decks, independent pairing: 342 ordered deck pairs in both seats, 684 games an arm. The four arms ran
together under equal load (2 workers each on the Mac's 10 cores, 10-minute cutoff per game), because Hard's search limit is wall-clock. Wall clock 4 h 42 min. A pilot of 36 games an arm (challenger
piloting Crane Dominance only) took 28 minutes and set the length; four seeds would have taken about 19 hours, so one seed was run and more can be added on 12101 and up.

| Challenger v opponent | Decided | Challenger won | Win rate (95% CI) | Pairs both won / both lost / split |
| --- | --- | --- | --- | --- |
| `highlander` v Champion | 681 | 528 | **77.5%** (74.2-80.5) | 198 / 11 / 130 |
| `highlander` v Contender | 682 | 474 | **69.5%** (65.9-72.8) | 155 / 21 / 164 |
| `highlander` v `hard` (A/A) | 681 | 311 | **45.7%** (42.0-49.4) | 50 / 80 / 209 |
| `holder` v `hard` | 681 | 224 | **32.9%** (29.5-36.5) | 26 / 141 / 172 |

- `highlander` plays as Hard does, as it should with no rules of its own: Hard measured 80.2% against the Champion on block 12000 and about 71% against the Contender in the Conan step 4 runs.
- The A/A reads 45.7%, below 50% (two-sided p = 0.026). The two arms are built from the same rules, each seat gets its own sampler and deadline, and there is no seat effect (challenger 149 of 340
  as seat 0, 162 of 341 as seat 1). It is most likely chance (about 1 in 40), but it is not explained. Stage 1 arms are compared with `highlander` by paired games on the same block rather than
  with 50%, and the next block repeats the A/A to see whether the gap recurs.
- `holder` (the Contender plus `hold`, no search) loses badly to Hard. Holding every card that costs something whenever ahead raises agreement with Mendon's moves but does not win games on its own;
  stage 1 makes passing a candidate the search weighs instead. **Mendon decided on 2026-12-16: "we should drop holder from the tests going forward."** `holder` is not run in the arena from now on;
  the `hold` rule stays for the agreement tool (`--filter highlander-agree`).
- Thinking time (the challenger's searched decisions): median 0.83 s and 95th percentile 3.9 s against the Champion and the Contender, median 0.59 s and 95th percentile 2.8 s against Hard; the
  longest decision was 10.2 s, within the 10-second aim.
- Soundness: no bot stalls or exceptions. Eleven games ended without a winner (counting the same game once per arm it appeared in): ten because the bot repeatedly offered an assignment the engine
  barred (Shieldman's attack restriction, seeds 122000309, 122000316, 122500070, 122500250, 122500309; Moto Rani, Akodo Kisho and Kakita Nara assigned to a battlefield on a turn they could not
  be, seeds 122000049, 122000050, 122000211), and one engine stall (Allan Unicorn v Crab Control, seed 122000254). These are reported for Mendon to decide whether to file.

## Next

Stage 1 (cards in battle; architecture brief section 6): the battle ledger, pass as a candidate when ahead, and card worth rising as the hand shrinks, each as its own switch on `highlander`,
measured alone and then together against `hard`, the Contender and the Champion on a fresh block (12101 for one seed), with a `highlander` v `hard` A/A beside them. `holder` is not run.
