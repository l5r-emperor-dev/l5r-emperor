# Highlander Proxy campaign

Read this first each session, then HIGHLANDER_PROXY_BRIEF.md. Tracking issue #1633. Stage 0 merged in #1634 at b2397aab. The owner replaced the earlier single-trial plan on December 21. No player-facing changes are live.

**Gideon Stage 1 failed twice. Development stopped.** Start 2026-12-21 15:15 UTC. Stop by 2027-01-20 15:15 UTC or earlier on delivery of Stage 6 or a second failure of Stage 1. Mendon judges realism in blind play. No default changes.

## Machine and corpus

Apple M1 Max, 10 cores, macOS 26.5.2, pinned .NET SDK 10.0.400, Release for game runs. Hard reference e4a50ad6cc0724181fc9a17ee4a6b19d158aee16. Split refreshed December 21. All 158 labelled Hard games retain their prior assignment, 124 diagnosis and 34 sealed. The next refit threshold is 174 diagnosis games. Never score the sealed games before the final report. Refresh the split from the index on each new session, verifying authorship of additions first.

## Runs and blocks

- 2026-12-21 15:20 UTC. Non-client checks started in a detached checkout with only the diagnosis fixtures. The standard engine clone check enumerates every available game.
- 2026-12-21 15:24 UTC. Fresh diagnosis extraction started on three workers with the Release build. It writes one result per completed replay. Use the same output directory to resume an interruption.
- 2026-12-21 15:27 UTC. The first check failed because conan-positions needs legacy fixtures. The rerun on the changed tests with all 141 unsealed fixtures passed in 8m46s. Only the 124 diagnosis games can contribute to campaign scores or fits.
- 2026-12-21 15:37 UTC. Block 13000 Hard mirror started, same pairing, four workers, 152 games. Estimate 45 to 120 minutes. No other campaign blocks used.
- 2026-12-21 16:18 UTC. At 67 completed replays and 35 finished mirror games, allow about 2 hours and 3 hours respectively from each start. The computer also ran CI work during part of this period. Same fixed samples and worker counts.
- 2026-12-21 17:10 UTC. Extraction completed in 1h46m10s. All 124 games matched, including the 17 recorded re-verifications. Hard agreement was 39.67% raw, 42.87% historical and 43.28% by equivalence. Three unanswered infantry decisions involved repeated Shieldman rejections.
- 2026-12-21 17:17 UTC. Reconstructed the five Section 4 figures using the saved Hard answers. Preserve the published values. Hard passed once more in the 895 positions here. The other nine numbers reproduce at published precision.
- 2026-12-21 17:20 UTC. Hard mirror completed in 1h43m53s. 76/152 wins, no unfinished games. Strict determinism failed. All 18 pairs with a different accepted command first diverged at a one-sided search timeout. Two changed winner, one each way. Block 13000 retired.
- 2026-12-21 17:21 UTC. Verification of the expanded audit started in the filtered checkout. The sandbox denied local server sockets. After integrating the new duel presentation work the saved-answer audit reproduced every count at 17:27 UTC. Non-client checks with local sockets from 17:30 to 17:39 UTC passed all stages. Counter 611,602 at validation.
- Before the new brief, a pilot used 16330, stopped with three games recorded under unequal load. Its withdrawn plan also reserved 16410 and 16411. Exclude these numbers from this campaign.
- 2026-12-21 17:53 UTC. Stage 1A pre-registration in #1641, no new replays or changed Hard code. At 18:00 UTC, start the first export of all 124 games using three workers. Check every proposed command on a clone in the harness. A rejection is an audit finding, never an input.
- 2026-12-21 18:06 UTC. First export (eb567958) completed in 6m12s, with 10,371 decisions, 203,423 options and 591 refused proposals. Pre-fit validation stopped at nine raw matches that the engine refused. All nine reused the first target’s Gold payment despite a free individual quote. Apply the target’s own quote in the Proxy only and repeat the same audit and population at 18:08 UTC. No model fitted on the failed instrument.
- 2026-12-21 18:15 UTC. Repeated export at 35ddc723 completed in 6m10s with 89 rejected alternatives and zero invalid exact matches. Start 16 omitted-Stronghold fits plus a separate full-fit diagnostic, L2 penalty 2, five workers, no game seed.
- 2026-12-21 18:20 UTC. First solve stopped after 4m52s without a score at the iteration cap. Repeat the numerical solve only, with a diagonal preconditioner and more update history. No change to validation, inputs, objective or accuracy tolerance.
- 2026-12-21 18:28 UTC. First model passed 1A at 5,904/10,371 vs 4,446, better likelihood even after calibrating Hard, no regression in a family over the threshold. Only 148 extra matches came from decisions where Mendon acted. Register one richer alternative before freezing. Keep the first on a failed comparison.
- 2026-12-21 18:33 UTC. Start richer candidate export on the same 124 games, followed by the same grouped validation with penalty 8. The split, payment and hidden redeal tests pass. First accepted fit and its tools retained at 1eb0d891.
- 2026-12-21 18:41 UTC. Second export completed in 7m46s. Covered 10,194 choices, up 56. Of 216,423 proposals, 184 were refused and no exact matches were invalid. Start the new fit on five workers. The shared observer reproduced all ten Stage 0 counts in 1m59s.
- 2026-12-21 18:49 UTC. The richer model failed selection with 5,894 matches, 3,417 on non-passes and a 5.65-point fit gap. Keep the first model and its own candidate generator. Retain the rejected implementation in branch history.
- 2026-12-21 18:51 UTC. Block 13100, speed mirrors only, started at 1b006a4e. Three workers per arm, 76 games each. Record every cutoff. No win-rate guard or changes to the first model.
- 2026-12-21 18:57 UTC. Speed failed at 2.791 times the Contender. Same deal twice, cut off after 27 empty attacks by one seat. Commands in both timing mirrors otherwise deterministic. Retire 13100. Register a grouped assignment decision from frozen probabilities before rechecking prediction. Block 13400 is available for a new speed test.
- 2026-12-21 18:58 UTC. Deciding whether to assign units on their combined probability increased historical matches from 5,904 to 5,907 on unseen Strongholds. Non-pass matches rose to 3,423. No coefficient or guard changed. Test timing on fresh block 13400 using the full original timing design.
- 2026-12-21 19:00 UTC. Retired deal ended by Honor after 16 turns with all three declarations followed by assignments. Start timing block 13400 at 65502562, three workers per arm, 76 games each.
- 2026-12-21 19:06 UTC. Block 13400 finished at 19:02:49 after 1m54s. All 152 games finished in identical pairs. Speed passed at 0.873 times Contender game time. Start 1B on 13200 with 124 fresh deals from diagnosis lists, two Hard controls and proxysearch against Hard for each, three triples at once. Estimate 3–8 hours. Do not extend or inspect scores early.
- 2026-12-21 19:54 UTC. Both Hard controls on 133000044 refused the same Shieldman-barred assignment 25 times after 39 accepted commands. The proxysearch game finished without a refusal. Retain all three outcomes and count only jointly decided flips. Add a regression on the earlier diagnosis position, without changing any pilot or re-running a deal.
- 2026-12-21 21:10 UTC. Two unfinished challenger games by 79/124 triples. Deal 133000019 reached the wall cutoff on turn 51. Deal 133000052 reached the turn cap after a single attack. Neither game had a refusal. Retain the failed completeness check, show descriptive counts both with and without unfinished games, and keep the strength test independent.
- 2026-12-21 22:29 UTC. All 372 records on 13200 closed after 3h22m24s. 1B incomplete. Both observed and completed-only sets meet four comparisons, with no-Province cards missing. Proxysearch 58/122 decided. Independent 1C starts on 13300. Same frozen pilots as 65502562 on the pre-1645 engine, 684 games each for the Hard mirror, Proxy and proxysearch. Both seats, three workers per arm, nine-minute cutoff, estimated 9–24 hours. Do not mix the later changes to Hard into this comparison.
- 2026-12-21 22:32 UTC. Integrated e024d36d in 05d342e0 after preserving the exact block 13300 source at 1942b8a7. Release build and all five policy tests passed on one core in a separate checkout without sealed fixtures. The 13300 runner has not been rebuilt.
- 2026-12-21 23:33 UTC. At 292/2,052 strength records there were six time cutoffs. The Mac runner shared this machine during part of the block. The CI job at e32121e2 failed on a 10-second HTTP timeout during room creation in AuthorizationAndPrivacy. All five policy cases passed there and the Windows checks passed. Recheck the failed job with the arena idle. Keep all games and record the overlap.
- 2026-12-22 01:41 UTC. The owner asked to pause as soon as the current games are recorded for morning review. Finish only the existing 2,052 games. Keep every failure, record the fixed results and stop. No retry, new comparison, further CI runs, promotion or opening of the sealed set before resumption.
- 2026-12-22 04:56:15 UTC. Block 13300 finished in 6:26:52 with 684 records per group, 2,052 total. Proxysearch 361/677 (53.32%), Proxy 227/677 (33.53%), Hard control 337/672 (50.15%). Paused for morning review. Results and handoff retained locally.
- 2026-12-23 15:47 UTC. Owner resumed. Read the original Gideon brief da64c2e0 on main 8732a75c. The missing tables are resolved. Index unchanged, 124 diagnosis and 34 sealed. Registered 13500, 13600 and 13700 for timing, behaviour and Conan strength respectively. Use 1942b8a7 for the frozen controls. No Highlander freeze yet.
- 2026-12-23 15:54 UTC. Two binary fits and the confidence-only simplification failed selection. The joint Action and Battle fit started 15:50:51 on five workers. The separate Conan build compiled. All nine Python checks and 13 server checks passed with original timeouts and sealed fixtures absent.
- 2026-12-23 16:18 UTC. Joint model passed prediction at 5,981/10,371 with 3,449 non-pass matches, 4.75-point fit gap and 1,325 false passes. All menus and first choices matched the deployed table. Non-client checks passed after refreshing the verification checkout index. Start timing block 13500 on the pinned build. Estimate 2–20 minutes.
- 2026-12-23 16:22 UTC. Timing 13500 passed at 0.775 times Contender game time. All 152 games finished in identical pairs. Run CI before 13600.
- 2026-12-23 16:43 UTC. CI finished with no failures on 89de3023. Start 13600, 124 fresh triples with three triples at a time and 20 minutes per game. Estimate 3–8 hours. Frozen build 1942b8a7 with Proxy features and weights from 89de3023. No extension.
- 2026-12-23 20:49:42 UTC. 13600 finished in 4h06m03s. All 124 trials decided. 4/5 closer to Mendon. Two Hard controls failed on the same Shieldman assignment. Investigate two divergences. Start the only strength retry on 13700, 684 games each for the Hard mirror, Proxy and proxysearch, three workers per arm and nine minutes per game. Estimate 7–24 hours. No extension.
- 2026-12-24 06:57 UTC. 13700 closed in 10h07m06s. All 2052 games recorded. 348/659, 52.81%, paired +115 −91, p=0.109. Second failure below 60%. Stop development, prepare Stage 7 and final evaluation.
- 2026-12-24 07:08 UTC. #1641 merged at bcfd9984. Stage 7. Compare locked proxysearch and Proxy on the 124 diagnosis trajectories for interview selection. Six games at a time, estimate 1–4 hours. No fitting, changes to play, or claims of out-of-sample accuracy.
- 2026-12-24 07:09:37–07:29:14 UTC. Collected 968 distinct-play disagreements across 124 replays in 19m37s. Selected 30 different games with the greatest comparable Proxy log probability gap per game. Capture in the native client from seat zero, locally only. ReplayCheck --decks found ten missing games with Kyuden Kitsune on the Hard side. Campaign counter 1,600,334 at capture review.
- 2026-12-24 07:37 UTC. All thirty native captures passed with both board and battle views at 1920×1080. Local interview packet verified. Duel questions include public focus history where the board still shows a challenge overlay. Keep images private.

## Gates

| Stage | Status | Evidence |
| --- | --- | --- |
| 0 | Pass, with time limit differences explained | 2026-12-21-proxy-stage0.md |
| 1A | Pass on 16 Strongholds, 56.96% vs 42.87%, gap 4.90 points | 2026-12-21-proxy-stage1.md |
| Retry 1A | Pass, 57.67% vs 42.87% | 2026-12-23-gideon-retry.md |
| Speed | Pass on 13400 after failure on 13100 | 0.873 vs 1.5 limit |
| 1B | Passed 13600, previously incomplete on 13200 | 4/5, all 124 trials decided. Two failed Hard controls |
| 1C | Failed on 13300 | 361/677 decided (53.32%), 684 played, 65% required |
| Retry speed | Passed 13500 | 0.775 times Contender |
| Retry 1C | Failed on 13700 | 348/659 decided (52.81%), 684 played, 65% required |
| 2 | Not started | Continuation premise |
| 3 | Not started | Anchored search |
| 4 | Not started | Inference calibration, then games |
| 5 | Not started | At most two rounds |
| 6 | Not started | Blind trial |
| 7 | Prepared 30 positions, 20 proposed starts | REQUESTS_FOR_MENDON.md |
| 8 | Sealed | Final comparison and report |

## Decisions taken for Mendon

- Keep the existing tracking issue and use its draft for Stage 0 only. Later stages start separate branches from current main. Retain the withdrawn plan as a negative record. Every stage involving an entry in Practice stays unmerged.
- Use only the five Section 4 measures from Mendon at Gates 1B and 3. The owner supplied and confirmed the table on December 21 before any fitting. Checked all ten numbers against the published agreement table, architecture and diagnosis. No substitute measures were used.
- Stage 0 adds measurement only. Use the px prefix for all new opt-in bot rules from Stage 1. Do not add a no-op rule.
- The attachment was a text export with the tables omitted. Section 4 is confirmed. Compare the other sections with the original Markdown as soon as it is available. Do not invent missing instructions or metrics.
- The December 16 interviews specify how to read the five reference figures. Verify those figures separately from the three registered Gate 0 checks. Preserve the supplied numbers even if the current Hard or a reconstruction differs.

## Next action

Proceed to final evaluation under Section 8. Stage 3 was never reached, so there is no playable entry.
