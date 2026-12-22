# Attack tabs for Strategy Attacks

**Status:** accepted (Mendon, 2026-12-22). **Lane:** shared (engine cue, client presentation). **Issue:** [#1666](https://github.com/l5r-emperor-dev/l5r-emperor/issues/1666).

## Decision

Every Ranged or Melee Attack a Strategy makes shows the Attack tab (#1507's bow or sword, widened with the province-destruction katana when the engine says the Attack would destroy the chosen target). Mendon chose how the Attacks the screens could not show are shown:

- **Unseen Assailant compared against Chi** (no "no target" choice): aimed on the ordinary Attack target screen with its tab; the symbol compares Chi, as resolution does. The same holds for every "may compare" Attack (ruling R5: Tsuruchi House Guard, Asako Nobunori, AttackSpec.CompareOptional).
- **Engulfing Flames** (its Attack's target is chosen after the first effect): "Attack target screen" -- the second target is selected (sidebar face or the card on the table), the tab on the Monk shows the symbol for it, and nothing happens until "Confirm attack".
- **Deliberations** (strength = the Gold paid minus two): "the katana follows the Gold" -- the engine sends the prediction for every amount the player may pay (`AttackCueView.DestroysByGold`), and the tab shows the one for the Gold of the Holdings bowed now. The Celestial Sword of the Mantis and Hiromi use the same path.
- **Power of Strength**: "Tab + katana" -- the tab shows on the performer while the two Personalities are chosen; once they are, the bow choice shows the symbol for the first's Force against the other.
- **A Strategy Attack with no performer** (Deliberations, Precision, Siege Volley, Sticks and Stones, The Arrow's Eye, The Legion's Might, Unholy Strike): "on the target" -- the tab sits against the chosen target's left edge, its point toward him; before a target is chosen there is no tab. Once announced, the played Strategy (public, out of the hand) is the cue's source on both seats.

## Evidence

`AttackCueAuditTests` resolves every Attack each playable Strategy offers on a battle table and checks the symbol against the result; `tools/check-attack-targets-ui.sh` mode `strategies` drives the four cases natively.

## Known limit

At Power of Strength's bow choice the card-choice tray covers the lower battlefield row, so the performer's tab can sit under the tray until the camera is moved.
