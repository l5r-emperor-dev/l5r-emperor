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

### Section 4 source check

The owner supplied the missing table during extraction. This separate check documents its denominators. It has no bearing on the registered Gate 0 decision. Retain the five published references unchanged.

1. Apply the December 17 agreement test at Mendon's real battle choices across all 124 games, using the fresh Hard answers already saved by the extractor. Count both kinds of pass. Check for 895 positions where BattlePolicy.Assess reports Satisfied.
2. Follow the December 16 second interview, “Cards wasted”, across all 124 games. Count hand cards entering the resolution area during Battle. An attack that failed to take the Province or a defence that lost it gives no Province result for that seat. Check for 307 of 540 cards for Hard and 107 of 423 for Mendon.
3. Use the 118 Hard losses of the first interview and diagnosis pattern 1 for the last three rows. Count hand size at the first decision of turn 10 and Personalities at home or in armies at the first decision of turn 8, including only games reaching that turn. Count unitDestroyed events per game.

With L5R_PX_POSITIONS pointing to the completed extraction, run the proxy-references case. It uses the engine's original CountedBattle test and the saved answers. No further search, model fitting or new games are involved. The first audit took 2m09s and the corrected audit 2m23s.

| Measure | Published Hard | Reconstructed Hard | Published Mendon | Reconstructed Mendon |
| --- | ---: | ---: | ---: | ---: |
| Passes in battle when ahead on paper | 26.5% | 238/895 (26.6%) | 51.6% | 462/895 (51.6%) |
| Battle cards played into battles with no Province result | 57% | 307/540 (57%) | 25% | 107/423 (25%) |
| Cards in hand at turn 10 | 4.0 | 416/104 (4.0) | 5.6 | 581/104 (5.6) |
| Personalities in play at turn 8 | 1.9 | 233/121 (1.9) | 3.3 | 397/121 (3.3) |
| Units lost a game | 4.25 | 502/118 (4.25) | 1.22 | 144/118 (1.22) |

- The only new decision-dependent figure, Hard's pass rate, is one pass above the count implied by 26.5% at the same denominator. The old per-decision Hard output is unavailable, so we cannot attribute that single difference to a particular search. **Keep the published 26.5% and all nine other references for the gates.**
- The first tally included all plays during Battle (317/551 and 115/432). Only a standing Province at the time of play can have a Province result. This excludes 11 cards on extra battlefields, five between battles and four after the Province fell. The corrected count also reproduces the four breakdowns in the second interview. Hard spent 202/277 when attacking and 105/263 when defending without a Province result. Mendon spent 85/205 and 22/218 respectively.
- The initial reading of pattern 1 restricted all three board measures to Hard losses. This gave 214/115 and 389/115 Personalities (1.9 and 3.4). The turn-8 row instead describes all 121 diagnosis games that reached that turn. That population reproduces the published Gold totals alongside both Personality counts. For hand size use the 104 of 118 Hard losses that reached turn 10, as in the first interview. For units lost, diagnose.py uses all 118 Hard losses. The results above retain these different populations.

### Diagnosis replay and agreement

Release extraction ran from 15:24:42 to 17:10:52 UTC (1h46m10s). The outputs are the 124 position files, replay-summary.log from stage0.py and diagnosis/games.json from diagnose.py. All 23,871 recorded commands were accepted. Every winner, final turn and digest checked out. Mendon won 118, Hard won six.

- 107 original digests matched directly. The other 17 matched both ends of a previously recorded index verification. No recording or index was modified.
- The December 15 note mentions seven reverified games. The index at its reference commit 54388a218 already lists 16 in this exact diagnosis set for the change to Event reminders in #1449. The current index adds one Red Crane Dojo game under #1589.
- Hard made 5,068 searches across both seats. It reached the wall-clock limit 450 times (8.88%, 237 in Mendon's seat and 213 in its own). The old extraction recorded 25 of 5,032. This machine also ran the mirror, local checks and CI during parts of the extraction. The effect of each source of load cannot be separated from game and machine differences. No playout exception was logged.
- Hard answered 4,114 of 10,371 non-forced human choices identically on the raw key (39.67%). Pooling the two pass commands adds 332 for **4,446 of 10,371 (42.87%)**, five more matches than the original 4,441. Allowing interchangeable copies adds 43 more for **4,489 of 10,371 (43.28%)**. At the recorded bot's own decisions historical agreement was 9,598 of 9,712 (98.83%).

| Recorded command | Choices | Raw | Historical | Equivalent |
| --- | ---: | ---: | ---: | ---: |
| all | 10371 | 4114 | 4446 | 4489 |
| useAbility | 2630 | 653 | 653 | 683 |
| pass | 2341 | 846 | 846 | 846 |
| purchase | 1802 | 933 | 933 | 933 |
| passAllBattles | 598 | 0 | 332 | 332 |
| equip | 456 | 75 | 75 | 84 |
| endDynasty | 446 | 409 | 409 | 409 |
| attack | 349 | 64 | 64 | 64 |
| declareAttack | 340 | 308 | 308 | 308 |
| proclaim | 338 | 323 | 323 | 323 |
| selectBattle | 229 | 179 | 179 | 179 |
| assignDefense | 163 | 65 | 65 | 65 |
| declineReaction | 140 | 65 | 65 | 65 |
| focus | 71 | 6 | 6 | 6 |
| discardProvince | 60 | 10 | 10 | 10 |
| chooseEitherOr | 55 | 30 | 30 | 30 |
| chooseShinden | 48 | 26 | 26 | 26 |
| discardHand | 46 | 5 | 5 | 7 |
| chooseEffect | 32 | 24 | 24 | 24 |
| Other commands with fewer than 30 examples each | 227 | 93 | 93 | 95 |

The three absent Hard answers count as misses, including two in Mendon's seat. The recorded commands themselves were legal. The affected infantry declarations are 20261202-100442-335 commands 47 and 143 and 20261207-100259-615 command 85. Replaying through the preceding declaration and asking Hard with the same memory reproduces all three. Every one of 24 attempts per position retried an attack containing a unit barred by Shieldman. In contrast, the fresh-memory diagnostic in human-compare found a legal attack or pass in each. The planned assignment survives the rejection. Leave the Hard control unchanged. Check rejected plans when testing the new policy.

### Hard mirror on block 13000

From 15:37:02 to 17:20:55 UTC (1h43m53s). Outputs mirror.games.jsonl, mirror.json, mirror.md and mirror-verify.log. All 152 games finished. The labelled Hard won **76/152 (50.0%)**, descriptive Wilson 95% interval 42.15–57.85%. Of the 76 pairs, 74 split, the labelled copy won both in one and lost both in one (exact two-sided sign test on those two flips, p = 1). The 152 results are correlated. Seat 0 won 86/152 overall, with 43/76 wins for the label in that seat and 33/76 in seat 1.

Military decided 104 games, Honor 42 and Dishonor six. Turns averaged 14.08 with a median of 13 and a 90th percentile of 19. No setup failures, stalls, illegal endings, exceptions, decision caps, turn limits or game timeouts. Twenty rejected actions were successfully retried in ten games. Both copies had the same retry counts, one each at seeds 131000088, 131000194, 131000252 and 131000260 and six each at 131000180.

**Strict determinism failed.** The stage0.py mirror audit exits 1 on this data. Identical accepted commands in 58/76 pairs, identical final digests in 61/76, same winner in 74/76. In all 18 differing traces, the very first difference has the same seat and engine version, and only one copy logged a search timeout there. In Search, exhausting the wall clock discards the search and keeps the underlying rule choice. Twelve differences started in battle, five on defence and one on infantry. Nothing was rerun or excluded. A matched seed therefore controls the deal but cannot eliminate time-limit noise. Keep arms under equal load and record timeouts in future comparisons.

The audit below identifies each first difference. A copy number is the tournament label's seat. Winners are engine seat numbers.

| Seed | Version | Acting seat | Phase | Copy that timed out | Milliseconds | Winner in copies 0 / 1 |
| ---: | ---: | ---: | --- | ---: | ---: | --- |
| 131000038 | 82 | 1 | Battle | 1 | 10006 | 1 / 1 |
| 131000046 | 212 | 1 | Battle | 0 | 10008 | 1 / 1 |
| 131000057 | 157 | 1 | Battle | 0 | 10011 | 0 / 0 |
| 131000061 | 194 | 1 | Battle | 0 | 10007 | 1 / 0 |
| 131000069 | 139 | 1 | DefenseAssignment | 0 | 10028 | 0 / 0 |
| 131000076 | 212 | 0 | InfantryDeclaration | 0 | 10032 | 1 / 1 |
| 131000080 | 132 | 1 | DefenseAssignment | 0 | 10023 | 0 / 1 |
| 131000095 | 197 | 1 | Battle | 0 | 10085 | 1 / 1 |
| 131000099 | 184 | 0 | Battle | 0 | 10059 | 1 / 1 |
| 131000103 | 203 | 1 | Battle | 1 | 10001 | 1 / 1 |
| 131000107 | 263 | 0 | Battle | 0 | 10017 | 0 / 0 |
| 131000127 | 124 | 1 | DefenseAssignment | 0 | 10024 | 0 / 0 |
| 131000137 | 149 | 0 | Battle | 0 | 10019 | 1 / 1 |
| 131000141 | 283 | 0 | Battle | 1 | 10118 | 0 / 0 |
| 131000146 | 154 | 1 | DefenseAssignment | 1 | 10267 | 1 / 1 |
| 131000156 | 80 | 0 | Battle | 0 | 10085 | 0 / 0 |
| 131000160 | 294 | 0 | Battle | 0 | 10047 | 1 / 1 |
| 131000165 | 117 | 1 | DefenseAssignment | 0 | 10053 | 0 / 0 |

Each development deck was piloted eight times. The numbers below count wins by the labelled copy, which piloted each deck in both seats across the schedule. The sample per deck is too small to test for collapse.

- 0/8 for Mantis Spirits.
- 1/8 for Dragon Enlightenment.
- 2/8 for Asahina Crane, Spider Conquer.
- 3/8 for Allan Unicorn, Classic Crane, Crab Control, Lion preset.
- 4/8 for Crane preset, Lion Legacy, Phoenix Talons, Pinned Lion.
- 5/8 for Scottish Lion Deck.
- 6/8 for Crane Dominance, Crane Favors, Dragon Destruction, Scorpion Lethargy.
- 7/8 for Classic Lion, Unicorn Maidens.

### Thinking time

think_times.py measured 3,848 searches by the labelled seat over 148 games with search. Median 2,100 ms, p90 8,190 ms, p99 10,118 ms, maximum 10,798 ms. Mean total thinking 81.7 seconds per game with a search (79.6 seconds across all 152), maximum 604.4 seconds. Across both seats 57 games had at least one deadline fallback, 527 fallbacks in total including 276 for the labelled seat. Four games had no search by that seat.

### Gate 0 verdict

**Pass under the brief's explained-difference clause.** The replay and historical agreement checks passed directly. The mirror reproduced 50% and failed strict determinism. The audit ties every first divergence to the wall-clock fallback. This establishes the baseline only. No new opponent has been fitted or evaluated.

### Integration checks and cost

The sandbox blocked all local socket binds during a follow-up check. With loopback available, the final non-client check on integrated main 516efec2 plus these changes passed all six stages in 9m31s. It included 4,827 Core cases, 346 AI cases and 13 server integration checks. HiddenSampleTests passed. The separate short soak ran 12 games, 11 finished, one slow, two retried commands and zero leaks. Release compilation and C# formatting passed. The saved-answer reference audit after the duel-view update took 3m31s and gave identical counts. The 34 reserved replays remained outside the test checkout.

Through local validation at 17:39:53 UTC the stage occupied 2h25m of wall time, with overlapping jobs. The campaign token counter moved from 215,903 at intake to 611,602, a difference of 395,699 including context and tools. These figures exclude subsequent PR administration and CI.
