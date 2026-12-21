# Highlander Proxy campaign

Read this first each session, then HIGHLANDER_PROXY_BRIEF.md. Tracking issue #1633. Stage 0 uses draft #1634. The owner replaced the earlier single-trial plan on December 21. No player-facing changes are live.

**Current stage** 0, reproducing Hard. Start 2026-12-21 15:15 UTC. Stop by 2027-01-20 15:15 UTC or earlier on delivery of Stage 6 or a second failure of Stage 1. Mendon judges realism in blind play. No default changes.

## Machine and corpus

Apple M1 Max, 10 cores, macOS 26.5.2, pinned .NET SDK 10.0.400, Release for game runs. Hard reference e4a50ad6cc0724181fc9a17ee4a6b19d158aee16. Split refreshed December 21. All 158 labelled Hard games retain their prior assignment, 124 diagnosis and 34 sealed. The next refit threshold is 174 diagnosis games. Never score the sealed games before the final report. Refresh the split from the index on each new session, verifying authorship of additions first.

## Runs and blocks

- 2026-12-21 15:20 UTC. Non-client checks started in a detached checkout with only the diagnosis fixtures. The standard engine clone check enumerates every available game.
- 13000 reserved for Stage 0 Hard mirror, same pairing. Estimate 45 to 120 minutes. No other campaign blocks used.
- Before the new brief, a pilot used 16330, stopped with three games recorded under unequal load. Its withdrawn plan also reserved 16410 and 16411. Exclude these numbers from this campaign.

## Gates

| Stage | Status | Evidence |
| --- | --- | --- |
| 0 | Pending reproduction | 2026-12-21-proxy-stage0.md |
| 1A, 1B, 1C | Not started | Prediction, behaviour, strength |
| 2 | Not started | Continuation premise |
| 3 | Not started | Anchored search |
| 4 | Not started | Inference calibration, then games |
| 5 | Not started | At most two rounds |
| 6 | Not started | Blind trial |
| 7 | Not started | Examples from diagnosis only |
| 8 | Sealed | Final comparison and report |

## Decisions taken for Mendon

- Keep the existing tracking issue and use its draft for Stage 0 only. Later stages start separate branches from current main. Retain the withdrawn plan as a negative record. Every stage involving an entry in Practice stays unmerged.
- The supplied brief refers to a missing five-row behaviour table. Pending the original table, use turn-10 hand size, turn-10 Personality count, cards spent per attack, the share of battle cards that fail to take or save a province, and the share of passes when ahead in a battle. These come from the diagnosis, interviews and previous decision tests. Fix definitions and reference figures before fitting.
- Stage 0 adds measurement only. Use the px prefix for all new opt-in bot rules from Stage 1. Do not add a no-op rule.

## Next action

Complete Stage 0. Investigate every replay, agreement or mirror discrepancy before fitting. Record elapsed time, token counts, verdict and checks. Update the handoff, audit and PR.
