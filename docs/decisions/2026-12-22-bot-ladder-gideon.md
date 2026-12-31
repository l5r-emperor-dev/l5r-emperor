# Practice bot ladder after Highlander; Gideon

**Status:** accepted by Mendon, 2026-12-22. Applied 2026-12-25 (issue #1685), after Highlander's stage 5 (#1677). Gideon stopped at its strength gate on 2026-12-24
(`docs/bots/experiments/2026-12-23-gideon-retry.md`).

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
64-67% on two more; Conan 77.7-79.3% (`experiments/2026-11-10-conan-tuning.md`); Hard 80.2% (block 12000). The check before the change (block 12199, 684 games,
2026-12-23): today's Contender won 434 to 250, 63.5%, p < 0.0001.

## Affected

`src/L5R.AI/BotLevel.cs` (the level map, `NeedsSampler` for Moderate), its tests, the practice menu labels; lane shared. Applied by a later PR with a player-visible build.

## What "Hard" means in a replay

`practice.botLevel` records the level's name, not the bot. A game labelled Hard is Conan when it was played on a build before this change and Highlander after it; Moderate is the
Contender before and Conan after. The analysis tools that select `botLevel == "Hard"` (`tools/bots/highlander/holdout.py`, `benchmark.py`) were written for Conan's games: give them a date
limit before adding newer ones. The Rings lesson is still played out against Hard (issue #1084), so now against Highlander.

**Changed 2026-12-30 (issue #1740).** Mendon: "turn the new rules on". Hard now also plays the attack, targeting and danger rules (`hlWhy`, `hlCav`, `hlAim`, `hlDangerAim`, `hlUnseen`, `hlDanger`), and is frozen at the commit that applied this. They were ahead in the arena, 417 wins to 396 of 665, short of the clear result fixed beforehand (`docs/bots/experiments/2026-12-29-highlander-danger.md`). Games labelled Hard before and after this build are against different versions, and figures for Highlander measured earlier are for the version before.

**Changed 2026-12-31 (issues #1770, #1773, #1774).** Asked whether to turn on all four new rules for the Hard bot, Mendon: "Yes." Hard now also plays the counter-attack, won-battle, spare-card and Border Keep rules (`hlCounter`, `hlWon`, `hlSpare`, `hlBorder`), and is frozen at the commit that applied this. The arena showed no clear difference: 271 wins to 258 of 439, p = 0.26 (`docs/bots/experiments/2026-12-30-highlander-spare-border.md`). They are on because they play as Mendon described, not for measured strength. Games labelled Hard before and after this build are against different versions.

Highlander is frozen for this level at the rules of `BotContext.HighlanderRules` in the commit that applied this. It thinks about 4 minutes a game in the arena, against about 30 seconds for
Conan, with a limit of 16 seconds a decision and 22 for a defence.
