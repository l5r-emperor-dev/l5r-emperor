# The practice bot thinks while the other player decides

**Status:** accepted (Mendon, 2027-01-01; issue #1847). **Lane:** shared.

**Decision.** A bot that thinks begins thinking about its next action as soon as it has completed one. When the other player completes an action, the bot looks at the board: if it has changed, it starts
thinking again. A pass does not interrupt its thinking. If the thinking is over when the other player passes, the bot plays its move at once.

**How.**

- While the other player has priority, the bot thinks about the position that follows if that player passes (`MatchEngine.PassUntilOther`, on a copy of the match). When passing leads nowhere, because the
  player has a decision that is not a pass, it waits.
- Each time the match moves on, the position is worked out again and compared whole (`MatchEngine.PositionKey`). The same position keeps the thinking or its finished answer; another one stops it.
  "Pass all battles" counts as a pass.
- An answer is played only in the very position it was made for, so nothing the bot saw in a position that was never reached can count, and the hidden cards are redealt in its search as before.
- Each decision works on its own copy of the bot's memory (`BotContext.Fork`), kept only when its move is played or refused.
- The search's time limits are unchanged, and so is what the bot chooses in a given position. Thinking ahead uses one processor core during the player's turn.

**Files:** `src/L5R.Client/MatchSession.ThinkAhead.cs`, `src/L5R.Core/ThinkAhead.cs`, `src/L5R.AI/BotContext.Fork.cs`. The arena and the server do not use it.
