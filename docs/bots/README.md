# Bot improvement loop (issue #963)

The practice bot (`src/L5R.AI`, `TrainingOpponent`) on `main` is the **champion**. A change reaches the champion only as a *challenger*: a variation behind a new `BotContext` flag that is
**off by default**, pre-registered, and then beaten against the champion in a seeded, paired, bot-against-bot tournament. No agent plays; no tokens are spent per game. Core, the wire
protocol and the UI are never touched, and the bot reads only its own `PlayerView` and printed card data.

Past lesson (docs/parked/2026-10-09-what-makes-a-good-l5r-bot.md on `claude/788-bot-battle-policy`): six rules went 137-117 (p = 0.23, inconclusive) and trade attacks 116-144 (p = 0.09).
More rules were not clearly better, so measurement comes before ideas.

## The instrument

`tests/L5R.AI.Tests/BotTournament.cs`, run through the opt-in `bot-tournament` case:

    L5R_TOURN_CHAL=<arm> L5R_TOURN_PAIRING=same|independent L5R_TOURN_MODE=dev|holdout L5R_TOURN_SEEDS=<n> L5R_TOURN_OUT=artifacts/bots/<name> \
      bash -c 'source tools/env.sh && dotnet run --no-build --project tests/L5R.AI.Tests -- --filter bot-tournament'

- **Pool:** the 10 preloaded decks the protocol was registered on (`src/L5R.Client/Content/preloaded-decks.json`) plus the Lion and Crane presets = 12 decks. Lion Legacy was added to that file later (#1021): the tournament now reads 13 decks, and the held-out three are unchanged (the hash order does not put it among them), but the dev pool and pair counts are larger than the earlier reports'. Allan Unicorn, Crane Favors, Dragon Enlightenment and Asahina Crane joined the file in #1335 and never enter the held-out set (`BotTournament.JoinedAfterHoldout`; Allan Unicorn would otherwise displace Allan Lion MCA), so the held-out three stay as before and dev mode plays the newcomers. Mantis Spirits (Kyuden Kitsune) joined in #1558 on the same terms. **Held out:** the three decks with the lowest SHA-256 of
  `"l5r-bot-holdout:<name>"` (a fixed rule, not a choice). They are never in `dev` mode, which plays the other 9 decks (72 ordered pairs) on seeds `1,000,000+`. `holdout` mode plays ordered
  pairs with at least one held-out deck on a separate seed range (`9,000,000+`) and is for final confirmation only.
- **Games:** for every ordered deck pair and seed, two games: the challenger in seat 0, then in seat 1. `same` pairing uses one seed for both, so deck, seat order and shuffle are identical and
  only the bot differs (most sensitive; an A/A is then two identical games, which is also a determinism check). `independent` gives the second game a fresh shuffle, so the result behaves like
  independent coin flips: this is the pairing the power note and the A/A noise floor refer to.
- **Output:** `<out>.json` (summary plus every game: seed, seats, winner, reason, turn, final Honor/provinces/Personalities, action counts) and `<out>.md`.
- **Arms:** `BotTournament.Arms`. A candidate branch registers `["<name>"] = () => new() { UseThing = true }`; `champion` is `new()`.
- **Rule names, the T2 yardstick and fire counts (issue #1206, strategy brief step 0 and step 1 item 1):** every rule and knob name is declared once in `src/L5R.AI/RuleRegistry.cs`; a rule list naming anything else (`L5R_C2`, `L5R_POS_ARMS`, a test) fails when the bot is built, naming the offenders, instead of silently playing the baseline. `BotContext.T2Rules` is the Contender's 22 rules frozen on 2026-11-13 (`RuleRegistryTests` fails if the list moves); arm `t2` plays it, and a rule list may write `t2` for the set (`L5R_C2="t2,read,readA"`). `L5R_TOURN_FIRES=1` makes the challenger decide every decision again once per rule it consulted, with that rule masked: the report's "Rule fires" table gives, per rule, the decisions it was on in and the decisions it changed, per game, and names the rules that never fired. The games are unchanged (the re-decisions' memory is put back; `RuleRegistryTests` replays a counted game move for move); the run is slower by about the rules a decision consults, so count on a 364-game block, not on a confirmation.
- **Battle records (issue #1206):** `L5R_TOURN_BATTLES=<dir>` writes one JSON line per declared attack (board, assignments, each estimator's number at the time, the real result); `tools/bots/battles.py` prints the paper-margin table and estimator calibration from them. No bot reads them.
- **Threat records (issue #1206):** `L5R_TOURN_THREATS=<dir>` writes one JSON line per player turn (the Read's `threat(home)` at declaration, after Dynasty and at the opponent's first decision; two paper baselines; what the opponent's turn then did); `tools/bots/threats.py` prints the calibration of each against the Provinces actually lost. No bot reads them.
- **The Read in shadow (issue #1206):** rule `read` builds `Read.Of(view)` (ledger, belief, exchange), `threat(home)` and the three answers with the posture (`Questions.Of`) and logs them to `BotContext.ReadLog`; it drives nothing by itself. Step 3's rules read it, each opt-in: `readD` (family D, the defence assignment; `docs/bots/experiments/2026-11-14-conan-family-d.md`), `readA`/`raShape` (family A), `readE`/`reOpen` (family E), `readC` (family C, the Guard: the prepared attack read for the counter-attack it leaves home open to, thinned or held when that turns the threat; `src/L5R.AI/Read/Guard.cs`, `docs/bots/experiments/2026-11-14-conan-family-c.md`), `readB`/`rbCav` (family B, the Cavalry fork: at the Infantry declaration the infantry option whose worst case over their replies and the Cavalry follow-ups is best, at the Cavalry declaration the follow-up against the defence as placed; `src/L5R.AI/Read/Fork.cs`, `docs/bots/experiments/2026-11-14-conan-family-b.md`), `readF` (family F, the Dynasty purchase: a body that makes home hold, a paying Holding while they have nobody, a body that turns next turn's attack from fails to falls, bodies when pressing, a paying Holding when building, else the bodies with the most Force for the Gold; `src/L5R.AI/Read/Purchase.cs`, `docs/bots/experiments/2026-11-15-conan-family-f.md`), `readG` (family G, the route gate at the attack declaration: a lock, a drain or a wait passes unless the Read's best attack risks nothing, a race or a punish declares, the rest is the Contender's; `src/L5R.AI/Read/Route.cs`, `docs/bots/experiments/2026-11-15-conan-family-g.md`), `readI` (family I, the Favor and the hand: the Favor kept while the exchange holds the Province without it and never cycled, an Event that replaces the hand declined with three or more answers in hand, the hand-limit discard by live uses against their units; `src/L5R.AI/Read/Hand.cs`, `docs/bots/experiments/2026-11-15-conan-family-i.md`).
- **Family E's measures (issue #1206):** `tools/bots/fight.py <battle-record dirs>` prints, per side, battles fought and won, enemy Personalities destroyed per battle won, narrow losses (0-3 Force) with cards in hand, and cards in hand at a military loss, from `L5R_TOURN_BATTLES` records. Rule `readE` (the Fight, `src/L5R.AI/Read/Fight.cs`) and `reOpen` are opt-in and shelved (`docs/bots/experiments/2026-11-14-conan-family-e.md`); `L5R_POS_READ=1` prints the Fight's reasoning at Battle positions of the decision set.
- **Decision test set (issue #1206):** `--filter conan-positions` re-decides Mendon's positions from `replays/games/` with any rule set (`L5R_POS_ARMS`, `tests/L5R.AI.Tests/ConanPositions.cs`) and prints agreement by family: a metric for where to look, never a proof.

- **Fallback, a standing check before every long arena run (issue #1811):** a search past its time limit plays the older rules' choice, so a rule that is often cut off is compared with itself. `--filter rule-fallback-run` with `L5R_RF_RULES=<rules>` counts how many of the rule's changes the arena would see, how many the cut-off hides, and how many differences the cut-off makes up. The skill `rule-fallback-check` says how to run and read it and when a rule needs a fix or a longer limit.

- **Attack agreement, a standing check for every Highlander version (issue #1740):** did the bot attack the Provinces Mendon attacked, with face-down Provinces alike and copies of a card alike? Run it on the version before and the version after, before their arena run, and put both tables in the experiment note:

      L5R_ATTACK_TARGETS=<file> L5R_ATTACK_ARMS='before:+<rules>;after:+<rules>' dotnet run --no-build -c Release --project tests/L5R.AI.Tests -- --filter attack-targets
      python3 tools/bots/highlander/attack_agreement.py <file> [--since YYYYMMDD]

  The reference on 2026-12-29 (106 games): 58 of 96 infantry steps and 35 of 53 Cavalry steps with the danger rules, 18 and 26 with none. Those rules are Highlander's own since 2026-12-30, so `+` alone is the bot as shipped and `+-hlWhy,-hlCav,-hlAim,-hlDangerAim,-hlUnseen,-hlDanger` takes them out. Since 2026-12-31 it also has `hlCounter`, `hlWon`, `hlSpare` and `hlBorder`, which leave both figures as they were. Those rules were tuned on these games, so also report `--since 20261230` once newer games are in the diagnosis set. A fall is a reason to read the misses, not a verdict: strength is the arena's to judge. It is run by hand (about 2 minutes an arm), not in CI.

- **Attack or not, from either seat (issue #1770):** `--filter attack-records` with `L5R_ATTACK_RECORDS` and `L5R_ATTACK_ARMS` counts how often each arm attacks where Mendon did; `L5R_ATTACK_SEAT=1` asks the seat of the bot he played, which shows whether a rule changes enough decisions to be worth an arena run. `--filter counter-records` checks the counter-attack estimate against what happened.

## What "good" means

A challenger is judged on all of these, from the report, never win rate alone:

1. Win rate against the champion over the pool (Wilson interval and exact sign test), and the **paired** McNemar result.
2. Margin: provinces left, Honor, Personalities in play (challenger minus champion).
3. Game length and turn-limit games.
4. **Soundness: zero** stalls, illegal commands, exceptions, decision-cap and setup failures (BotSoak categories). Refused-then-retried actions are informational.
5. No deck where it collapses: per-deck table, and the Adversary's decks (below).

## Pre-registration and stopping rule

Before any run, write `docs/bots/experiments/<date>-<name>.md` from `docs/bots/experiments/TEMPLATE.md` and commit it. It fixes the hypothesis, expected effect size, decks/situations,
the metric, the **sample (a number of seeds, from the power note)**, the significance threshold, and the decision rule. Then run **once** at that sample.

- **Fixed sample, no peeking.** Never extend a run that has not passed. If the registered sample is inconclusive the result is recorded as inconclusive. A larger follow-up is a *new*
  pre-registration that cites the first and uses a fresh seed block (`L5R_TOURN_SEEDS` runs seeds 0..n-1 of the range, so a second block needs a documented offset).
- Default decision rule (dev stage): independent pairing, one-sided exact sign test p < 0.025 (the same as two-sided .05) **and** a win rate at or above the registered effect, **and** zero
  soundness findings, **and** no per-deck collapse (below 35% on a deck where the champion is at 50% or more, with at least 20 games).
- Then confirm once on `holdout` mode with its own pre-registered sample. Only a pass on both is a promotion proposal.
- Promotion is **never automatic**: report the evidence and ask. After a promotion the champion is re-baselined (new `main`) and the A/A and held-out checks are rerun.

## Roles (agents never play games)

- **Challenger:** proposes one hypothesis at a time about a weakness in the champion; implements it behind a `BotContext` flag defaulting off, with a unit test of the decision itself;
  pre-registers; runs the tournament; records the result (negative results are kept in `docs/bots/experiments/`).
- **Adversary:** reads only public data (the view a seat has; printed card text). Builds decks and scenarios that exploit a specific champion or challenger behaviour (for example an attacker
  that never commits Cavalry, a rush that ignores province value) and reports each exploit with a reproducible seed, deck lists and the tournament command. A challenger that wins on average
  but loses badly to an adversary deck is not promoted. Adversary decks are added to a separate `adversary` list and never to the development pool.
- Branches: `claude/<issue>-bot-<name>`, one per candidate, started from current `main`.

## Cost accounting

Games are free of model tokens: the loop is `dotnet run` unattended. Tokens are spent only writing and reading code and reports. Each experiment's note records the wall-clock and the model
tokens used (the session's token counter before and after), so the cost of evidence is visible next to the evidence.
