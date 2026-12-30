# Highlander: cards kept back, and Border Keep (#1773, #1774)

## What was asked

- Mendon, 2026-12-30: "Yes" to building the two smaller rules from his thirty decisions (`docs/bots/interviews/2026-12-26-thirty-decisions.md`): spend nothing more on a battle already won (T12, Q11), and save cards in duels (T6, T7, T17, T18, Q20).
- The same day, on issue #1774 after a game against the updated bot: "It burned through its border keep second ability on the first turn, not leaving it in reserve for a later turn when it might have been more useful." The analysis there, from 161 games, proposed the rule built here. Mendon asked for it to join the next arena run.

## What was built, off unless named

- `hlWon` (`TrainingOpponent.Spare.cs`): in a battle the bot wins unopposed, or with `hlWonM` (5) Force to spare, no card from hand, no card used up in play and no Gold is spent, unless it gains Honor or changes another battle.
- `hlSpare`: a card that bows, destroys, sends home, locks or duels a Personality, a Ring, or an attachment that brings cards or straightens is never a focus. Another hand card is focused only when its Focus Value is more than 1 above the deck's average. A duel with less than `hlSpareL` (20) percent to win is struck, after one first focus that delays its effects if the bot holds one.
- `hlBorder` (`TrainingOpponent.Border.cs`): Border Keep's first ability is used with two or more Personalities showing, and throws them, the face-down cards and the Holdings it cannot pay for. The second is used on turn 1 only with one Holding at most showing, and later only when no Personality in the row can be bought and there is the Gold for one.

## The search overruled the duel rules

A duel inside a battle was handed to the look-ahead, which replaced the rule's answer: at T18 the rule struck and the search focused. `hlDuel`'s result on block 12109 (`2026-12-25-highlander-duels.md`, 14 won and 22 lost) was measured with this, so it is not a fair test of Mendon's thresholds. Under `hlSpare` duels are not searched; `hlDuel` alone is unchanged. `hlDuel` also took 3 for an unseen focus of the opponent's against about 2 for its own; the 22 preloaded decks average 2.8 (1.8 to 3.6), and `hlSpare` starts both sides there.

## Checks before the arena

Interview decisions, all four rules (`hlCounter,hlWon,hlSpare,hlBorder`): **30 of 49**, 24 without. Gained: Q12, Q20, T6, T7, T12, T17; none lost. The rules were written from these answers, so this shows they do what was asked, not that they are right elsewhere; T6's pattern was also corrected (the card is "The Strength of the Spider"). Still missed on these subjects: Q9, Q11 (no card is spent, but Incense Mill is used) and T26.

Border Keep on the diagnosis games' own turns (`--filter border-records`, the rules without search):

| Mendon's turn | Chances | He used it | Old rules would | `hlBorder` would | Same answer, old | Same answer, `hlBorder` |
| --- | --- | --- | --- | --- | --- | --- |
| First ability, turn 1 | 130 | 75 | 118 | 84 | 62% | 70% |
| Second, turn 1 | 130 | 10 | 115 | 18 | 19% | 89% |
| Second, turn 2 | 120 | 6 | 17 | 6 | 80% | 93% |
| Second, turn 3 | 114 | 3 | 15 | 4 | 87% | 93% |
| Second, turn 4 | 111 | 2 | 36 | 5 | 69% | 95% |
| Second, turn 5 on | 230 | 10 | 154 | 14 | 35% | 93% |

He uses the second ability so rarely that never using it would score as well after turn 1: of his 21 uses there the rule shares 8.

Whole games with the four rules, against Conan on block 12112's deals (soundness, not strength): 38 games, 24 to 13, one stopped at the 25-minute limit; no stall, illegal move or exception. `check.sh --skip-client` passed.

## Arena, planned before the run

Block 12113, one seed, 684 games an arm against `hard`, Release build, two arms together with 4 workers each and a 25-minute cutoff, games in a fixed mixed order (`L5R_TOURN_SHUFFLE=1`). The design is that of block 12112:

| Arm | Rules added to Highlander |
| --- | --- |
| `h-base` | none |
| `h-keep` | `hlCounter,hlWon,hlSpare,hlBorder` |

Looks after one third, two thirds and all of the games (`tools/bots/interim.py`): a **clear result** is p below 0.0221 two-sided on the games whose winner changed; from the second look the run also stops when the chance of a clear result at the end is below 10%. It finds a gain of about 7 points in 98% of runs and one of about 3 points in 44%. It cannot say which of the four rules did it. Adoption is Mendon's decision.
