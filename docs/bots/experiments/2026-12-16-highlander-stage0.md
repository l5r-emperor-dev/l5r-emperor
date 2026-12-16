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

- No arena game has been played. Nothing here says `hold` wins or loses games.
- Agreement is with one player, on games he won; it measures likeness, not strength.
- The decision tests are few and each is one position. They catch a rule that is missing, not a rule that is right in general.

## Next

The baseline on a fresh block (12100): `highlander` against `hard`, the Contender and the Champion, and `holder` against `hard`, run together under equal load because Hard's search limit is
wall-clock. Then stage 1.
