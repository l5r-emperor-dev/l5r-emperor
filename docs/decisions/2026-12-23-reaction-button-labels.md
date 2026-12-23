# Reaction buttons say what the next click does

**Status:** accepted (Mendon, 2026-12-23). **Lane:** shared (Core decline label, client presentation). **Issue:** [#1670](https://github.com/l5r-emperor-dev/l5r-emperor/issues/1670).

## Decision

In a Reaction window answered one Reaction at a time, the window's primary button names the next step:

- **Nothing chosen:** "Pass Reaction", or "Pass Reactions" when the deciding player is offered two or more usable Reactions. Only the viewer's own options are counted, on the client, so the label says nothing about the opponent's hand (#722). The pass that closes the round, after the other player passed, reads "Pass Reaction · close round" (Core's `PassAndClose`).
- **A Reaction selected** (its sidebar entry or its card on the table): the pass gives way to "Play Reaction", which opens the Reaction's target, performer and payment step. Clicking the selected Reaction again clears the selection.
- **The last click** before the engine applies a Reaction reads "Resolve Reaction". This covers the commit of the Reaction's step, a Region's or Holding's Reaction pane, and a selected Reaction with nothing left to choose, which shows "Resolve Reaction" at once. "Nothing left to choose" means:
  - no target, focus or Gold
  - no alternative cost or movement step
  - no choice of battlefield
  - no other offer of the same ability, unless the engine's label already names the complete outcome, as with Armor of the Heavens.

Mendon kept these as they are:

- **Named passes:** "Continue Proclaim", "Finish Attack phase", "Finish Dynasty phase", and "Decline <card>" for an ordered before-battle effect.
- **The announce/order procedure** of a window both players hold a Reaction for: Announce, Retract, Done announcing, No Reactions, and Resolve <card> next. Each queued Reaction's commit reads "Resolve Reaction".
- **Unchanged buttons:** the duel screen's Reaction buttons, the one-click untargeted bow/before-action Reactions, "Confirm New Target", and an equip Reaction's "Attach <card>".

## Evidence

- **Native checks:**
  - `tools/check-reaction-flow-ui.sh`, all modes. The new mode `plural-seat0` is The Broken Man entering with Asako Kikugoro in play: "Pass Reactions", Kikugoro's look selected reads "Resolve Reaction", clicking it again clears the selection, and the click applies it.
  - `check-attack-targets-ui.sh newtarget`, `check-support-cards.sh`, `check-tutorial.sh`.
  - The table-click, multi-target, movement, either-or, copy, ring-entry, available-actions, direct-play and gameplay-controls checks.
- **Core:** `ReactionPresentationTests`.
