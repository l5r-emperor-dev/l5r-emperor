# Cancel action audit (issue #1422)

Mendon's requirement (2026-12-02): every action a player begins can be backed out of before it is final. Its sidebar sequence offers both a Confirm and a Cancel, and Cancel leaves the match as it was.

## How it is checked

`tools/check-cancel-audit-ui.sh` (native, about 9 minutes) replays every game in `replays/games`. At each position where a player may act, it opens every action Core offers that the audit has not opened before (one per action type and ability) the way the sidebar does. At every step of the draft it requires a Cancel button. It answers each step with the first legal choice until the final Confirm is on screen, then presses Cancel and requires the draft to close with the match version unchanged. `L5R_CANCEL_AUDIT_ONLY=<replay file>` audits one game and saves a screenshot at each finding.

On 2026-12-02 it opened 387 distinct actions from the 54 games, with 0 findings after the fixes below. It covers what the corpus has played, not every catalogue ability. Every draft panel was reached, and the panels are shared by ability shape (see `choosing-flow-audit.md`), so an ability not in the corpus uses a panel the audit has exercised.

## Found and fixed

| Finding | Actions affected | Fix |
|---|---|---|
| The cost question ("HOW DO YOU PAY?") offered Confirm choice and Back, but no Cancel | Kakita Nara, Doji Shunya, Doji Rengetsu, Daidoji Sosuke, Accidental Confession, Celestial Sword of the Crane, Governor's Court, Akodo Kamina, The Host's Advantage: every action with a second way to pay, such as "Discard a Favor token instead" | `RenderDecisionChooser` adds Cancel action after Back (`Main.Decisions.cs`) |
| A hand card's battle action with nothing left to choose opened "Play this card?", but the battle panel was drawn over it when no card was selected, so neither Confirm play nor Cancel showed | Tireless Efforts, Pure Intent, Preserving Beauty, Two Hands, Hundred-Fold Cut, Moving the Unmoving Approach, Rocky Terrain and other performer-only battle Strategies | `RenderBattleFlow` gives way to an open play prompt (`Main.BattleFlow.cs`) |
| Order Seppuku acted from the Personality's action list at once | Order Seppuku | It asks "Order Seppuku?" (Order Seppuku / Cancel) first (`Main.Actions.cs`) |

## Not drafted, by design

These act on one click because they are phase controls or answers to a decision the rules require, not actions a player begins. The audit lists them and does not open them:

- **Phase controls:** Pass, Pass all battles, End Dynasty (it asks first when nothing was bought), Declare Attack, Select battle, Decline (a Reaction, an additional action, a straighten), Pass search.
- **Decisions the rules impose:** each is a list with a Confirm choice, and there is nothing to back out to. They are the hand-limit discard and the `choose*` decisions (Either/Or, effect, conqueror, decider, Shinden, search destination, sequenced target, Rentatsu's loss, Rin's shame, copy keyword), plus event choice, arranging the top cards, before-battle optional, reaction announce and order, and the duel's focus and strike.
- **Asks first in a dialog:** Discard a province card, Concede.
