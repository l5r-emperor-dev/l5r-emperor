# Highlander stage 3: purchases

Issue #1584. Stage 3 of [the architecture brief](../HIGHLANDER_ARCHITECTURE.md), brought ahead of stage 2 because the fork test of #1577
([2026-12-17-highlander-fit.md](2026-12-17-highlander-fit.md)) found purchases the largest cost of Hard's departures from Mendon's moves.
Mendon, 2026-12-17, asked whether to go ahead with purchases first: "Continue".

## What was built

- `--filter highlander-fork` now takes a base arm and any number of compared arms (`L5R_HL_FORK=base;a;b;...`). The base's playouts are computed once a position, each arm is
  compared with it where they differ, and each summary line gives how often each side plays Mendon's recorded move there.
- Three purchase rules from Mendon's buying rules (interview round 1), all off unless named:

| Rule | What it does |
| --- | --- |
| `hlThreat` | Economy yields to a defender when an opposing Personality's threat Force (Force, plus 3 for a Tactician) beats the bot's weakest Province, or their army beats it plus the bot's own Force. |
| `hlPress` | With no opposing Personality, a Personality whose threat Force reaches their weakest Province is bought before economy. |
| `hlProd` | Among fair Holdings, production counts and cost barely (`5 * production - cost`, was `5 * (production - cost)`). Of 253 positions where Hard and Mendon bought different Holdings, his cost more 192 times and less 33. |

## Screens (fork test, Dynasty decisions of the 124 diagnosis games, 8 samples a position, against `highlander`)

| Arm | Positions that differ | Win rate there, arm / `highlander` | Samples won only by arm / only by base | p (samples) | Plays Mendon's move, arm / base |
| --- | --- | --- | --- | --- | --- |
| `mendon` (his recorded move) | 867 | 67.9% / 67.1% | 335 / 274 | 0.015 | 100% / 0% |
| `threatbody` | 12 | 22.9% / 22.9% | 3 / 3 | 1.0 | 33% / 58% |
| `threatbody`, `tb2` | 13 | 21.2% / 21.2% | 3 / 3 | 1.0 | 31% / 62% |
| `firstbody` | 134 | 47.2% / 49.8% | 57 / 85 | 0.023 | 41% / 25% |
| `body1` | 110 | 52.5% / 54.8% | 58 / 78 | 0.10 | 42% / 21% |
| `econT2` | 281 | 68.1% / 69.3% | 88 / 114 | 0.078 | 47% / 31% |
| `lkBuy`, `lkMix` (purchase search) | 247 | 64.1% / 62.0% | 211 / 171 | 0.046 | 35% / 34% |
| `hlThreat` | 34 | 43.8% / 44.9% | 12 / 15 | 0.70 | 35% / 41% |
| `hlPress` | 26 | 70.2% / 67.8% | 17 / 12 | 0.46 | 19% / 31% |
| `hlProd` | 226 | 62.5% / 62.2% | 83 / 77 | 0.69 | 39% / 25% |
| `hlThreat`, `hlPress`, `hlProd`, `lkBuy`, `lkMix` | 423 | 64.9% / 63.7% | 255 / 213 | 0.058 | 36% / 33% |

The rules that buy more like Mendon (`firstbody`, `body1`, `econT2`, `hlProd`) do not win more from his positions; `firstbody` wins less. His own purchases gain under a point.
`hlThreat` and `hlPress` rarely fire. Only the purchase search gained, and it went to the arena.

## Arena (block 12103, against `hard`)

Plain `highlander` and `highlander` plus `lkBuy,lkMix`, together under equal load (4 workers each, 10-minute cutoff), Release build of this branch; 5 h 5 min.

| Arm v `hard` | Win rate | Won where plain lost / lost where plain won | Paired difference | p |
| --- | --- | --- | --- | --- |
| `highlander` (A/A) | 53.9% (366 of 679) | | | |
| + `lkBuy`, `lkMix` | 55.0% (371 of 674) | 79 / 72 | +7 games (+1.0 point) | 0.63 |

Five of the purchase search's games hit the 10-minute cutoff (all with Crab Control); the plain arm had none.

## Conclusion

No purchase rule is adopted. The purchase search is not shown to help in play (+1.0 point, p = 0.63) and it costs time; the new rules stay as switches for later bundles.
Moving the bot's purchases toward Mendon's does not by itself win games: a purchase's worth depends on the play after it.
The next target is stage 2 (defence and the playout opponent): in #1577's fork test the choice of defenders lost most.
