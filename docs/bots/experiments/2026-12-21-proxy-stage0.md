# 2026-12-21 Proxy Stage 0

## Pre-registration

Tracking issue #1633, draft #1634, branch `codex/1633-highlander-trial`. Reference Hard at e4a50ad6cc0724181fc9a17ee4a6b19d158aee16. No candidate, change to play or promotion test.

Hard should reproduce its December 15 diagnosis across Strongholds. Its 10-second wall clock can cause search fallbacks. The baseline must make these discrepancies visible before fitting.

1. Run the pinned build and non-client checks with the 34 sealed fixtures absent. Refresh the existing split without moving an assigned game. Rebuild all 124 diagnosis games once with highlander-extract, search on, three workers. Check command completion, winner and final digest against the recording or the existing index re-verification. Report every mismatch.
2. Use the original decision population, seat 0, excluding only forced choices as defined by HighlanderPositions. Report strict agreement using HumanReplayCompare.Key, the historical figure pooling both pass commands, and equivalence below. Reproduce 42.8% within two percentage points on the historical definition. Give counts per family.
3. Run Hard against Hard with the existing tournament settings, same pairing, block 13000, one seed. Use the 19 development decks in pool order, cyclic distances 1, 5, 9 and 13, both seats, 152 games (76 matched pairs). This is a reproducibility check. At a 5% pair discrepancy rate it has a 98% chance of seeing at least one discrepancy under independent pairs. Four workers, 25-minute cutoff per game, no extension. Log complete accepted command fingerprints and search timeouts for both seats. Compare fingerprints, terminal state and outcome for each pair. Expect exact agreement and 50% of decided games, allowing at most two points on the rate. Report the Wilson interval as descriptive only, count independent evidence by pair and inspect every discrepancy. Report thinking times via think_times.py, per-deck counts, turn distribution, outcomes and soundness including undecideds.
4. Gate 0 passes if all three reproductions hold or the note explains each difference with evidence. A failed or unexplained check stops advancement. No human or deck holdout confirmation in this stage.

## Equivalence fixed before extraction

The strict key ignores version, payment sources and payment discards and orders unordered fields, following the historical instrument. Pool pass and pass-all for agreement only. Additionally group copies of the same visible card when owner, zone, province, attachment host, status, effective stats, modifiers, remaining uses and attached cards are the same. Keep action, effect, performer, target, costs, choices, assigned provinces and multiplicities distinct except for such interchangeable copies. Hidden or unresolved identifiers keep their identity. A missing answer is a miss. Use this diagnostic definition unchanged in later stages and always retain the strict score.

## Cost

Apple M1 Max with 10 cores. Estimate 30 to 90 minutes for extraction and 45 to 120 minutes for the mirror. Up to 36 hours per run. No token ceiling was specified. Campaign counter 215,903 at intake of the revised brief. Record final wall time and counter here.

## Reproduction

Build the AI tests in Release with the pinned SDK. On a clean results directory run the highlander-extract case with L5R_HL_SET=diagnosis, L5R_HL_SEARCH=1, L5R_HL_JOBS=3 and L5R_HL_OUT set to a positions subdirectory. The output adds an equivalent field without changing the historical agree field.

For bot-tournament, set the L5R_TOURN_ variables below. Use the same results directory with basename mirror. Leave the oracle off.

```
CHAL=hard OPP=hard MODE=dev PAIRING=same
SEED_START=13000 SEEDS=1 OFFSETS=1,5,9,13
WORKERS=4 BUDGET=25 AUDIT=1
```

Run the proxy tool stage0.py on the results directory and think_times.py on the mirror report. The audit is opt-in. It records an engine digest, a fingerprint of each accepted command and the search limits hit by either seat. None is passed to a bot.

## Result

The original test checkout contained only the 124 diagnosis fixtures. One pre-Hard fixture required by conan-positions was absent. The full non-client checks with all 141 unsealed fixtures passed in 8m46s. The hidden-sample test passed and the soak reported zero leaks. All six check stages exited successfully. After completion a local shell wrapper tried to assign a reserved variable and exited 1. The underlying script printed its success marker. These 17 extra games are only available for regression checks. The extraction remains restricted to diagnosis.
