# Decision audit (issue #1438)

Mendon's requirement (2026-12-02): no decision may leave the player with nothing to answer it with. His game hung after Celestial Sword of the Dragon found Ring of Water. The engine waited for "into play or into your hand", and the client drew no control for it (#1434).

## How it is checked

`tools/check-decision-audit-ui.sh` is native and takes about 45 minutes. It sweeps two sources of positions:

- **The replay corpus** (`replays/games`): every distinct decision, keyed by its type and the kinds of answer the engine offers.
- **Every decision the core tests reach.** With `L5R_DECISION_FIXTURES` set, `tests/L5R.Core.Tests/DecisionFixtures.cs` saves the first position of each. These cover the decision types the corpus has not played.

Each position is loaded from the deciding player's seat, even when that seat was the bot's in the game. The bot never needs a screen, which is why the corpus's four Ring destinations went unnoticed.

At each position the audit tries every on-screen control in turn, on a fresh copy each time. It tries one control, or two in sequence, followed by any Confirm or Proceed that appears, until the engine accepts an answer. Controls include:

- sidebar and tray buttons;
- Either/Or options;
- duel controls;
- pick lists;
- highlighted cards on the table;
- cards in the hand.

A decision whose only answer is the pass is passed automatically in practice (`MatchSession.StepPracticeReaction`, #644), and the audit records it as such.

A fixture is skipped, with that reason, when the engine accepts none of its own answers outside the test run. This happens when it uses content a test registered.

Useful variables:

- `L5R_DECISION_AUDIT_ONLY=<replay>` audits one game.
- `L5R_DECISION_AUDIT_FIXTURE=<file>` audits one fixture.
- `L5R_DECISION_AUDIT_VERBOSE=1` prints every attempt.

## Found and fixed

| Decision | What the player saw | Fix |
|---|---|---|
| Ring search destination (Celestial Sword of the Dragon, Asako Chukage ...) | "REACTION WINDOW" and the prompt, nothing to click | Generic decision with the Ring's face (#1434) |
| Daigotsu Miki: remove a Dark Virtue | Nothing to click | Taken off the client's list of decision types with a screen of their own, so it is answered as a generic decision |
| Offering Reverence: shuffle or discard | Nothing to click | Same |
| The Heavens' Blessings: the card for the top of the deck | Nothing to click | Same |
| A search's recruit payment | Nothing to click | Same |
| Star-Crossed Lovers | Nothing to click | Same |
| Tested Land's province | Nothing to click | Same |
| Kokujin: destroy a Personality to take control of the loser | The duel screen's "Arrange Focus Effects…", which threw because no order was being asked for | The duel screen offers the order only while the engine asks for it, and lists the engine's own answers for any decision of the player's it has no control for |

## Not changed

- The decisions of the corpus and the core tests that were already answerable.
- A Reaction window offering only the pass is passed for the player in practice, by design. Online it is the player's explicit pass.
