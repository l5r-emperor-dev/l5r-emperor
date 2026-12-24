# Gideon Stage 1 retry, registered December 23

Tracking issue #1633 and draft #1641. Start 15:47 UTC at campaign counter 1,377,373. Integrated main 8732a75c at eafe52be. The December 22 brief from da64c2e0 supersedes the transcription. Highlander is still in development. Conan is Gate 0 Hard at e4a50ad6, preserved with the Stage 1 harness at 1942b8a7. The newer engine changes attacking offers, purchases and card data. Use the preserved engine for the registered Conan comparison, and record the current build separately when comparing with Highlander. No practice change.

## One change of model form

Hypothesis. A pass can outrank all the individual actions while the evidence in favour of acting is strong. The first Proxy proposed 592 passes on 895 favourable battle decisions where Mendon passed 462 times. The expected count from its probabilities was 454. It also chose 784 passes on 1,835 occasions when Mendon acted at Action priority.

Fit a binary decision to pass or intervene for Action and Battle menus with both types of choice. Use visible pass features and pooled features of the available actions, including which effects are available, cost and tactical opportunities. Each position gets one vote. Keep the prior group assignments and the original conditional ranking within each group. Renormalise within groups to obtain a probability for each command. Test a direct majority decision and a conservative variant that gives a pass some credit for uncertainty over distinct actions. The latter requires action probability above 0.65 to override a pass that leads the individual alternatives. No card identity, inferred intentions, access to hidden cards, search or evaluation changes. Use L2 8. If overfitting, simplify by increasing shrinkage to 32. No arena-based selection.

Use the same 124 games, 16 omitted Strongholds, 10,371 positions, frozen comparator and conditional fits. The first trial's games are excluded. Compare strict, pooled and interchangeable agreement, likelihood and non-pass matches. Retain only a model beating 5,907 pooled matches and 3,423 non-pass matches, meeting 1A in full and with at most a five-point fit gap. Among eligible variants use most pooled matches, then most non-pass matches. If none qualify record that outcome before any arena spend. Estimate under 30 minutes for the binary fits.

## Fresh games if selected

Use the original speed design on 13500, followed by the same 124 diagnosis triples on 13600, then the same three development arms of 684 games each on 13700. Same samples, controls, seats, limits and scoring as the first trial. No extensions. Speed at most 1.5 times Contender. All five original behaviour measures, four closer to Mendon required. Incomplete remains unpassed. Strength at least 65% of decided games against Conan. Show Wilson intervals and exact two-sided sign tests on paired flips. Check divergent controls and report every failure. Estimate 2–20 minutes, 3–8 hours and 7–24 hours respectively. Register the separate Highlander comparison before starting it. No sealed games until the stopping rule.

### Binary fits rejected before games

Use intervention.py with v1b features and grouped folds, first with penalty 8 (15:48:20–15:48:45 UTC), then 32 (15:48:46–15:49:06 UTC). The models saw 3,188 Action and 1,590 Battle choices with both kinds of alternatives. Eight numerical tests passed. No games started.

| Penalty and rule | Strict | Historical | Interchangeable | Non-pass | False passes | Fitted historical | Gap in points |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 8 majority | 5435 | 5637 | 5670 | 3456 | 673 | 6244 | 5.85 |
| 8 conservative | 5531 | 5756 | 5783 | 3408 | 925 | 6349 | 5.72 |
| 32 majority | 5441 | 5645 | 5678 | 3467 | 642 | 6213 | 5.48 |
| 32 conservative | 5561 | 5795 | 5819 | 3391 | 949 | 6323 | 5.09 |

All four exceeded the five-point gap. Held-out log likelihoods per move were −1.932 and −1.927, respectively. All four passed the lift, family and Hard likelihood checks. Taking more actions produced relatively few extra correct plays. Retain the negatives and simplify the same intervention decision, still before any arena use.

### Simplification registered before scoring

Remove the fitted binary weights entirely. Use the existing conditional logit to estimate the chance of acting, summing over available plays. Preserve the existing preferred move unless the total probability of acting exceeds a high confidence threshold and the top move was a pass. In that case take the highest ranked play. Check thresholds 80%, 90% and 95%, shared across both contexts, and separately for Action only and Battle only to isolate the source. Same selection criteria, original folds and unchanged model likelihood. No further threshold grid. If no version qualifies, do not enter any of these in the arena.

### Confidence-only variants rejected

15:49:54–15:49:58 UTC. Run confidence.py on v1b/features and grouped. The table shows historical matches, non-pass matches, false passes and fit gap. No version improved both required counts. None will play in the arena.

| Scope | 80% | 90% | 95% |
| --- | --- | --- | --- |
| Both | 5889 / 3431 / 1056 / 4.94 | 5903 / 3424 / 1169 / 4.93 | 5907 / 3423 / 1191 / 4.91 |
| Action | 5893 / 3429 / 1079 / 4.89 | 5903 / 3424 / 1170 / 4.93 | 5907 / 3423 / 1191 / 4.91 |
| Battle | 5903 / 3425 / 1168 / 4.95 | 5907 / 3423 / 1190 / 4.90 | 5907 / 3423 / 1191 / 4.90 |

### Joint model of intervention and target selection

There are 121,761 options for 3,306 Action menus. Changing pass decisions alone leaves 308 correct non-pass predictions in those menus almost unchanged. Test the other half of the same hierarchy before committing the one strength retry. Group by verb, effect class and source type. Learn how the number of related choices changes the appeal of a play, and how the preferred target depends on what that play does. Jointly fit the probability of acting and of a particular play in one normalised distribution. The probability of acting is the sum over its members. Retain the highest-probability command as the decision so a new threshold cannot drive this comparison. Change only Action and Battle fits, with the original other families and grouped assignments. Use L2 16 and, if the fit gap exceeds five points, simplify with 64. Use both contexts together. Same selection criteria. No change to search. Report the scores as model selection on diagnosis data, never independent validation.

### Joint model selected

Run joint.py with v1b/features and grouped, penalty 16. The 16 excluded-Stronghold fits and the deployment fit ran 15:50:51–16:00:52 UTC (10m01s). No penalty 64 run was needed. CPU time 1,767 seconds user and 46 seconds system. The model learned a coefficient for the log count of target alternatives within each group. Its interaction terms let a target's value differ by effect. It retains a single probability distribution over complete commands. No independent pass threshold survived selection.

| Result | Strict | Historical | Interchangeable | Non-pass matches | False passes |
| --- | ---: | ---: | ---: | ---: | ---: |
| Hard | 4114 | 4446 | 4489 | 3268 | 151 |
| Original Proxy | 5672 | 5907 | 5930 | 3423 | 1191 |
| New Proxy | 5723 | 5981 | 6004 | 3449 | 1325 |

The revised model matched 57.67% historical against 42.87% for Hard. Fitted 6474/10371 (62.42%), a gap of 4.75 points. Mean held-out log likelihood −1.853 against −12.652 raw Hard and −2.526 calibrated. Seven rejected first choices remain misses. All eligible families met the floor. Action matches rose from 1622 to 1652, Battle 932 to 969, equip 86 to 92, Favor 5 to 6. The smaller Favor and discard families remain below Hard. The 26 additional correct non-pass plays came with 134 more false passes. This is a material risk for strength. No inference about human approval.

To reproduce the Conan comparison, use 1942b8a7 with only the new Proxy feature generator and weights, plus the test export reporting the first choice. Regenerate the weights from the joint output with weights.py. Use the same frozen deck lists and engine as the first comparison. Only the 124 diagnosis fixtures are linked into this build. The integrated branch also incorporates main's upstream rules and menu changes. Nine numerical tests passed. A separate checkout with 141 unsealed fixtures passed all 13 server tests, including the previous HTTP timeout, before any tournament.

### Deployment parity and verification

Re-exported 124 diagnosis games against the preserved build in 919.5 seconds, finishing 16:17:03 UTC. Recreate each expected menu by running joint.augment on the original v1b Action and Battle features. Compare against the new export, removing the policyChoice field, then compare that field with fit.evaluate using the deployment coefficients and grouped assignments. All 10,371 menus matched exactly, including their first choice. This checks implementation, not generalisation.

Formatting passed. The first isolated non-client run timed out during the initial Git diff in the lint step. Refreshing the fresh checkout index made that command finish in 0.44 seconds. The unchanged non-client command with two shards passed all six stages in 12m48s. Core 4,841 cases, AI 360 cases, server 13 cases. The short soak during concurrent export had 4 finished and 8 slow games, zero leaks and no stalls. Campaign counter 1,430,733 before the games.

### Timing passed

13500 ran 16:18:10–16:21:42 UTC (3m32s). All 76 games for each pilot ended with a winner. In each arm all 38 duplicate deals reproduced every command and winner. Mean game time 6.460 seconds for the Proxy, 8.332 for the Contender, ratio 0.775 against the 1.5 ceiling. Mean game lengths 15.13 and 14.11 turns respectively. Timing only.

### 1B passed on 13600 with control caveats

16:43:31–20:49:34 UTC (4h06m03s), campaign counter 1,471,671 at collection. All 124 proxysearch trials ended with a winner. Proxysearch won 64 (51.61%, descriptive Wilson 42.90–60.23%). Against control A on the 123 mutually decided deals, 20 flips each way (two-sided exact p = 1). Trial outcomes were 94 military, 26 Honor and 4 Dishonor with 18 refusals.

| Measure | Observed | Hard | Mendon | Closer to Mendon |
| --- | ---: | ---: | ---: | --- |
| Pass when ahead | 546/799 = 68.34% | 26.5% | 51.6% | Yes |
| Battle cards with no Province result | 162/371 = 43.67% | 57% | 25% | No |
| Hand at turn 10 | 431/64 = 6.73 | 4.0 | 5.6 | Yes |
| Personalities at turn 8 | 356/124 = 2.87 | 1.9 | 3.3 | Yes |
| Units lost | 134/64 = 2.09 | 4.25 | 1.22 | Yes |

Four of five under the registered rule. Passing and hand size overshoot Mendon. Across wins and losses, hand is 853/123 = 6.93 and losses 398/124 = 3.21, so the latter reverses and only three measures favour Mendon. Do not infer skill from the behaviour gate.

Hard mirror 126/246 (51.22%, Wilson 45.00–57.40%), 72 refusals. Both labels of seed 137000064 failed after 25 Shieldman assignment refusals each. Of 124 pairs, 44 diverged, 13 changed winner and 42 had a one-sided timeout at the first differing command. On 137000094 only B timed out declaring an attack at v209, then the assignment differed at v210, consistent with the stored attack plan. On 137000009 the first differing assignment at v110 preceded both defence timeouts at v111. No earlier recorded fallback explains it. This one changed winner. Keep as unresolved noise. No replacements.

### 1C failed on 13700. End model development

December 23 20:49:42 to December 24 06:56:48 UTC (10h07m06s). Campaign counter 1,552,733. All 2,052 games recorded. No interim scoring. Heavy load during the run, including a one-minute system load of 115 at 23:50 UTC. Three workers per arm, same schedule but imperfect load control as arms completed at different times.

| Pilot vs Conan | Decided wins | Wilson 95% | Flips vs mirror | Exact p | Cutoffs / stalls / illegal | Refusals |
| --- | ---: | --- | --- | --- | --- | ---: |
| Conan | 324/661 (49.02%) | 45.22–52.82% | — | — | 21 / 2 / 0 | 48 |
| Proxy | 220/677 (32.50%) | 29.08–36.11% | +59 −166 of 656 | 5.75e-13 | 5 / 0 / 2 | 250 |
| Proxysearch | 348/659 (52.81%) | 48.99–56.59% | +115 −91 of 641 | 0.109 | 21 / 2 / 2 | 443 |

Even giving every unresolved game to proxysearch leaves 373/684 (54.53%), below both 60% and 65%. In 342 duplicate pairs 95 diverged, 24 had different winner fields including unfinished games. 90 diverged at a one-sided timeout. For the other five (pair indices 63, 83, 91, 152, 292), one pilot timed out declaring an attack exactly one command before the first difference, consistent with the assignment following a stored plan. No replacement games.

Median / p90 / p99 search times in seconds were 2.107 / 7.702 / 10.109 for Conan and 1.227 / 4.901 / 10.106 for proxysearch. Mean thinking per game with timing data was 76.8 and 52.8 seconds.

Better agreement alone did not translate into a demonstrated advantage over Conan. The rise in refusals and excess passing warrant review. No causal claim about either. Second failure below 60% ends development. Skip 2–6, prepare diagnosis requests and complete the final evaluation. Do not promote.
