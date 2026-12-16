# Highlander: the next Hard bot

Highlander is the bot meant to replace Conan as the Hard practice level. The name is internal; players see "Hard". It replaces the earlier working name Toth-Amon. Tracking issue: #1556.

The decisions below were made by Mendon in an interview on 2026-12-15. A later session treats them as settled and does not reopen them without him.

## Why now

Mendon played 158 labelled games against Hard (Conan) between 2026-11-16 and 2026-12-14 and won 152. Conan never reached its own gate (80% against the frozen Contender; it stands at 72.7 to 74.5%), but Mendon judged that his results are better evidence of what is missing than more tuning against the Contender. The roadmap's condition "begins when Conan reaches 80%" is dropped.

## The target

- **Arena:** 80% of decided games against the most recent Conan (`BotContext.Hard()` on `main` at the time of the test). This is a target, not a gate. Every test records the Conan commit it ran against, because Conan keeps changing. Mendon's own changes to Conan since the first campaign were mostly about making it feel natural rather than about outcomes.
- **Guards:** the Contender and the Champion stay in the pool; Highlander must not lose ground against them.
- **The judge:** Mendon playing against it. If it is a better opponent by his judgment, a win rate below 80% is acceptable. His stated preference is a bot that holds him close to the rate he now achieves against Hard, which he expects to be very difficult. If it is not fun, he will say so; there is no cap on strength until then.
- **Agreement with Mendon** is tracked, not gated: how often Highlander picks his move, on a held-out fifth of his games (`docs/bots/highlander/holdout.json`). He expects a bot that plays closer to him to win more, and wants this checked. He wants to see the positions where Highlander departs from him and still wins, or wins by more.

## What the bot may know

- **Its own decklist,** fully.
- **The opponent's decklist contents,** exactly as Conan's sampler knows them today: `MatchEngine.Sample` (`src/L5R.Core/HiddenSample.cs`) redeals the opponent's real hand together with their Fate deck, and each Dynasty deck together with its face-down Provinces. The bot knows which cards exist in those pools, never which card is where. `HiddenSampleTests` and `tests/L5R.AI.Tests/HiddenLeakAudit.cs` must keep passing.
- **Never** the position of a hidden card: the opponent's hand, the order of a deck, a face-down Province.
- Blind variants ("Highlander Guesser", which infers likely cards from the Stronghold and cards seen, and "Highlander No-Guesser") were considered and abandoned on 2026-12-15. Do not build them.

**Deferred, not to be built unless needed:** a per-deck memory of what an opponent's deck played in earlier games. It is added only if the win rate cannot be raised otherwise, and then it holds only cards the bot actually saw in play (revealed in Provinces, discarded, played from hand, or shown by an effect), never a decklist.

## What the evidence is

- **Only the games labelled Hard** in `replays/index.json` (`practice.botLevel`), wins and losses, including unpublished decks such as Kyuden Kitsune. The 16 unlabelled early games and the Easy game are excluded.
- **Positions are judged by what today's Hard does,** with its full lookahead and sampler, when put back in the position. What the bot did in the recorded game is not evidence of a current weakness, because Hard changed during the corpus (for example `lkStand` and `cavopen` arrived on 2026-11-24).
- **The bot's wins count too.** Mendon played them well and lost to good bot play or bad draws. Conan's play in them shows what Highlander must not lose; Mendon's play in them is reference play like any other.
- **Mendon's games are reference positions, not training data.** Each carries his move, the bot's move and the result. No imitation learning until the replay benchmark (below) says the corpus is large enough to fit play heuristics that are not deck-specific.

## Card-specific rules

Allowed, for dangerous cards or classes of card (for example Clan Champions whose ability destroys a target Personality). Every such rule is entered in one numbered registry so each can be discussed and investigated later. Prefer a rule for a class of cards where one fits. A rule acts once its card has been seen; inside the search the sampler already deals such cards from the decklist.

## Thinking time

Up to about 10 seconds on a hard decision and a few minutes per game when playing a person, with a visible "thinking" state. The arena runs a faster setting of the same bot.

## How it reaches Mendon

A fourth entry in the practice setup, "Hard (trial)", with its replays labelled separately so the corpus stays clean. It replaces Hard only when Mendon says so. The version he plays is the one with the higher arena win rate.

## Machine

This Mac only. Arena and extraction runs may go in the background and overnight, one at a time; never two Godot checks at once. Tell Mendon before starting a run expected to take more than a few hours. Alfredo's Mac is not used for now.

## The order of work

1. **Tools.** `human-compare` searches as in play at both seats (`L5R_HUMAN_SEARCH`, `L5R_HUMAN_SEATS`); `--filter highlander-extract` writes every decision of every Hard game beside today's Hard choice (`tests/L5R.AI.Tests/HighlanderPositions.cs`); the held-out split (`tools/bots/highlander/holdout.py`). Done in #1556.
2. **Diagnosis.** The recurring ways Hard loses to Mendon, ranked by the games each decided; what Conan did well in its wins; where Hard and Mendon disagree; candidate card rules as proposals; games with no clear turning point, flagged for review with Mendon; the measured replay benchmark. Report: `docs/bots/experiments/2026-12-15-highlander-diagnosis.md`.
3. **Interview.** Mendon is interviewed on the top patterns with real game screenshots, multiple choice and free text. Round 1 (2026-12-15/16) is recorded in `docs/bots/interviews/2026-12-16-highlander-interview.md`. Round 2 (2026-12-16) is in `docs/bots/interviews/2026-12-16-highlander-interview-round2.md`. Round 3 (2026-12-16) is in `docs/bots/interviews/2026-12-16-highlander-interview-round3.md`.
4. **Architecture.** Only then is it decided what Highlander is built from: more rules, deeper search, a learned evaluation, or a mix. Nothing before step 3 commits to one. The draft for Mendon's decision is `docs/bots/HIGHLANDER_ARCHITECTURE.md` (issue #1566); nothing is chosen until he decides.

## The replay benchmark

How many replays are needed before play heuristics fitted on Mendon's games stop being deck-specific. The working estimate from the interview was about 300 games across about 30 decks with 8 to 10 games each; step 2 replaces it with a measurement (fit on some of his Strongholds, test on Strongholds left out, as games are added). The `upload-replays` skill reports the corpus against it at every upload (`tools/bots/highlander/benchmark.py`).
