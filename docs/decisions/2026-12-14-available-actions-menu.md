# Show available actions: an Action menu in place of the sidebar

**Status:** accepted (Mendon, 2026-12-14, after native screenshot review). Issue #1549.

**Lane:** UI (Mendon's standing authority). No rules change: the menu reads Core's enabled `ActionOption`s and submits the same commands the sidebar does.

## Decision

- A **"Show available actions (N)"** toggle sits at the top of the sidebar in every phase and window (hidden in tutorials). N counts the card actions available now.
- Opening it **replaces the sidebar** with the Action menu; the toggle then reads **"Return to sidebar"**. A floating drawer beside the sidebar was tried first and rejected: it took too much of the table.
- The menu lists every action the player may take now, one block per card, grouped by where the card is: at the battlefield, in your hand, in play at home, in your provinces, your dead pile, your discard piles, removed from the game. Each line is one action with its Gold cost; identical copies are one block marked "×2". Below them, under "Or", are the sidebar's own pass / end-phase / declare-attack / proclaim / decline buttons.
- **Every action is playable from the menu**: clicking a line begins that exact action (the same draft as the card's own button), the menu gives way to the sidebar, and the draft's targets, payment and Play/Confirm continue there.
- The battle list was approved as shown, with no revisions.

## Evidence

- Native screenshots in each phase (battle with Daigotsu Yutaka's return from the dead pile, the Engage window, Action, Dynasty, the opponent deciding, closed, and a card selected in each phase), reviewed by Mendon.
- `bash tools/check-available-actions-ui.sh menu replay`: the menu in each phase, and a replay of Mendon's longest Kyuden Kitsune game (270 commands, 16 turns) with all 135 of his commands begun from the menu by click and mouse-wheel scrolling; the replay reaches its recorded final digest. Cost: the menu open adds ~2 ms to a sidebar render (median 9.5 vs 7.6 ms; renders happen on state changes, not per frame); closed, the count costs 0.02 ms; the menu is at most ~76 nodes; memory at the end of the game matched a menu-less run within noise, no orphan nodes. Longest menu: 13 actions, ~2 screens, at most 3 wheel notches to reach a line.

## Files

`src/L5R.Client/Main.AvailableActions.cs`, `Main.AvailableActionsCapture.cs`, `Main.AvailableActionsReplay.cs`, `Main.cs` (sidebar column), `tools/check-available-actions-ui.sh`.
