# Practice bot ladder after Highlander; Gideon

**Status:** accepted by Mendon, 2026-12-22. Not yet applied: the levels change when Highlander's stage 5 closes (issue #1649 and after).

## Decision

| Level | Today | After Highlander's promotion |
| --- | --- | --- |
| Easy | Champion | Contender |
| Moderate | Contender | Conan (today's `BotContext.Hard()`) |
| Hard | Conan | Highlander, frozen at a recorded commit |

The Champion is retired from the practice menu. The next Hard bot is **Gideon**, built by the Proxy campaign (`docs/bots/HIGHLANDER_PROXY_BRIEF.md`, issue #1633) on Alfredo's Mac.

Mendon: "Once we've gotten Highlander to its improved state, I think we maybe demote Conan to medium, Highlander to Hard in the game, and then begin working on our true hard bot";
"I think the Champion is the weakest of the bots, retire the weakest bot. If you have to run an arena test to do this, do so. confidence of p=0.05 is sufficient"; "name the new bot Gideon";
"If Alfredo can front run this, let's have him do that."

## Evidence

The Champion is the weakest: the tuned Contender won 65.8% of 360 games against it on a held-out block (one-sided p < 0.0001, `experiments/2026-11-08-contender-tuned.md`) and
64-67% on two more; Conan 77.7-79.3% (`experiments/2026-11-10-conan-tuning.md`); Hard 80.2% (block 12000). A check of today's Contender against the Champion is run before the
levels change.

## Affected

`src/L5R.AI/BotLevel.cs` (the level map, `NeedsSampler` for Moderate), its tests, the practice menu labels; lane shared. Applied by a later PR with a player-visible build.
