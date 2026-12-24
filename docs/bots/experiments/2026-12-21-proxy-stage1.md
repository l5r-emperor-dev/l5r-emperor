# Proxy Stage 1. Predict Mendon's decisions

Part of #1633, branch `codex/1633-proxy-model`, base b2397aab. Stage 1 covers prediction (1A), behaviour (1B) and strength (1C). Each run below has its own fixed stopping rule. Do not tune against the 34 sealed replays or reduce a threshold if an experiment fails. The Hard control remains BotContext.Hard at e4a50ad6. Its actual answers, timings and missing answers on all 124 diagnosis games were frozen in Stage 0. No practice or default changes.

## 1A pre-registration

**Hypothesis.** Hard often spends a card or Gold too early. The diagnosis also found different choices about early Personalities, assignment and restraint in battle. A separate conditional logit by decision family, using the existing rule scores and visible costs and consequences of each option, should recover at least ten percentage points of agreement in unfamiliar Strongholds.

**Population and isolation.** Same 10,371 non-forced decisions in Mendon's seat as Stage 0, including his losses. One fold per human Stronghold (16), with all games of that Stronghold absent from the fit, including every other turn. Score once out of fold per decision. Keep rare positions, unavailable moves and absent answers in the denominator. Hard's six wins provide examples of his play from behind. No bot move is a training target. Do not input the recorded move, subsequent events, winner, seed, deck identity, Stronghold identity, game or card names, or concealed state. Use only a player's view and the supplied actions. Determine the available options before associating the observed choice. Keep a material distinction between a verb with many targets and a move specifying one target.

**Measures.** Report all three Stage 0 agreement keys on exactly the same rows. The primary definition for the lift and family guard is the published agreement with pass and pass-all pooled. Show strict and interchangeable-copy scores alongside it. Ten points means at least 1,038 additional matches, with no rounding up. Report agreement by decision family as well as overall, coverage and log-likelihood per decision. The baseline for likelihood is the softmax of Hard's pre-search option scores. Also report a temperature calibrated on training games alone. Use log-sum-exp and a shared probability floor of 1e-12 for numerical stability, including unrepresented legal answers. Their log scores and misses count against both arms.

**Families.** Determine the model from the current decision before scoring. The phase and the offers identify the type of choice, including mixed opportunities to take an action, equip, spend the Favor or pass. No model is told which alternative the human took. For the family guard, break down the actual recorded decisions by purchase, declare or decline attack, attack assignment, defence assignment, battle action including pass, Action phase abilities and passes, equip, discard, Favor, duel, focus and remaining choices. Apply the 200-decision guard to every family that qualifies. For a decision context with fewer than 60 trainable decisions in a training fold, keep the existing rule in that fold. Pool neither games from other human pilots nor held-out games.

**Fitting.** Begin with L2-regularised conditional logit corrections. Use effects, costs, card type and stats, the battle force and ledger, the Read and clocks, hand counts, payment and resources left, targeting and what existing rules recommend. No card-specific coefficients. Weight decisions equally. Keep fitted accuracy beside the validation result solely to diagnose overfitting. Simplify if the gap exceeds five percentage points. Initial L2 penalty 2 on the summed loss (half that factor times the squared norm), with fixed feature scaling. A gap above five points calls for a simpler feature set or stronger shrinkage. Retain a richer form only if its whole-Stronghold validation improves. Report the alternatives. Final tables in C# are for future play only. Do not report the training fit as independent evidence.

**Gate.** Require the ten-point lift, no family of 200 or more below Hard and better cross-validated log-likelihood than the Hard score softmax. Report runtime against Contender speed separately, with the limit of 1.5 times its arena time. The no-search pilot is proxy. The pilot that also searches with the Proxy in both simulated seats is proxysearch. Use the named pxPolicy switch and Hard's existing lookahead controls, keep Hard, Contender and Champion intact and retain all failures.

**Later parts.** Freeze the model and register the fresh blocks, decks, paired sample sizes, A/A and cost estimates before 1B and 1C. Use exactly the five published Section 4 figures for the four-of-five test and the unchanged strength requirement, a win rate of at least 65% of decided games in at least 660 games against Hard. Report the no-search pilot separately. Never extend a failed sample.

**Cost.** Start 17:53 UTC, campaign counter 625,288. Estimate 5–30 minutes for the decision export and under an hour for the first fit. Analysis and implementation time are separate. No game seed block is used for 1A. No token ceiling specified. Record actuals with the results.

### Evaluation details before the first fit

Using the Release AI test runner, set L5R_PX_POSITIONS to the frozen Stage 0 positions, L5R_PX_OUT to a new features directory and select proxy-export. Replay each game to its verified digest. Give the candidate builder a seat view, its offers and memory of earlier actions only. Test each candidate on an engine copy for the rejection audit. Score a rejected first choice as a miss, without advancing to the next choice. Neither the rejection flag nor the game identifier is a feature.

Use `python3 tools/bots/proxy/test_fit.py`, then `python3 tools/bots/proxy/fit.py FEATURES OUTPUT`. The latter checks all three reference counts before estimation. The fitter uses the Python standard library. The numerical tests cover the analytical derivatives, minimum, extreme scores, pooled passes, missing answers, the rare-family fallback, omitting a Stronghold and excluding engine rejections from ranking.

1. Fit by available decision context. A choice between equipping, lobbying, using a card and passing at the same Action priority must be scored together. Include separate terms for those alternatives. Report actual equip and Favor decisions separately. Count the two kinds of discard together, end-Dynasty with purchases, Proclaim separately, battlefield selection separately, and remaining prompts under other. Classify decisions during a duel as focus or duel first. Retain Hard's prepared order for a context with fewer than 60 represented choices with at least two candidates in the training fold. Include all ties and single-candidate decisions in the score.
2. Use the exact command as the training label, or the other kind of pass if that is the only one available. Omit missing labels from the gradient only. The primary likelihood sums the two kinds of pass. Also report raw likelihood. Estimate the additional baseline's temperature separately inside each training context from 1, 5, 10, 20, 50, 100, 200, 500, 1000, and a nearly uniform limit of one million. The uncalibrated comparator uses 1.
3. Use a sparse limited-memory BFGS fit. Stop when every absolute gradient component is below 0.0001, abort on non-convergence. The implementation and evidence stay separate from the human-facing bot.

### Candidate audit

At eb567958 the three-worker export ran 18:00:44–18:06:56 UTC on December 21. All 124 final digests matched Stage 0. Of 10,371 choices, 10,138 had a historical match in the proposals. The 233 absent moves were 119 attacks, 40 defence assignments, 71 ability uses and three Straighten choices. Keep those misses.

An engine copy refused 591 of 203,423 proposals. This is measured across all options before fitting. The engine rejected nine proposals that matched a real move under the published comparison, which deliberately ignores payment. The validation script halted before a fit. The nine were all free battle equips assigned another target's positive payment. Across all proposals 502 had this problem, 50 were barred by Shieldman, 30 moved to a battlefield without opposition, and nine tried to pass all battles during a pending choice. The bot now respects each target's own quoted source list even when empty. Only the Proxy changes. A payment and retry regression and an equal-input check across three redeals passed. Repeat the export from 18:08:58 UTC, same games, same protocol.

The corrected export at 35ddc723 took 6m10s. Same count of candidates and missing actions, 89 rejected alternatives and zero invalid exact matches. The first numerical solve ran 18:15:17–18:20:10 UTC. No accuracy or likelihood result. The first worker failed the convergence check with maximum gradient component 0.00217 at 250 iterations. Keep the 0.0001 tolerance. Before any scores, change only the solver to precondition steps with the inverse initial Hessian diagonal (within-option variance plus penalty), retain 40 update pairs and allow up to 1,000 iterations. Same objective, features, training sets, regularisation and stopping criterion. No extra decisions or seeds.

The missed assignments have a pattern. Count the distinct destinations in each recorded assignment on the diagnosis rows. Compare Hard's chosen answer with how often the first generator can even offer that answer. Both keys require the actual assignment of units to battlefields. The maximum possible lift from adding every missing split and ranking it correctly is 134 / 10,371, or 1.29 points. These measures diagnose option coverage only. They do not enter either behaviour gate.

| Recorded choice | Choices | Hard matched | Answer available to Proxy |
| --- | ---: | ---: | ---: |
| Attack, one front | 241 | 60 | 226 |
| Attack, multiple fronts | 108 | 4 | 4 |
| Defend, up to one front | 133 | 63 | 123 |
| Defend, multiple fronts | 30 | 2 | 0 |

An example of the limitation is that each engine template places the army at one Province. Expanding subsets of that template can change who stays home. Splitting the army needs a different proposal. Hard's lookahead can supply some such shapes separately.

### First result, Gate 1A passed

At 18:20:36–18:28:41 UTC the adjusted solver completed all 17 fits in 8m05s on five workers. The most iterations any one fit needed was 248. The campaign token counter reached 857,432 after the fit, 232,144 above the stage start. No new arena seed. The corrected export, failed solve and scored fit are in the local v1b and fit1 outputs. Retain the failed v1 audit too.

| Policy | Strict | Historical | Interchangeable | Historical log likelihood per choice |
| --- | ---: | ---: | ---: | ---: |
| Hard, frozen answers | 39.67% | 42.87% | 43.28% | −12.652 before search, −2.526 calibrated |
| Proxy, whole Stronghold left out | 54.66% | **56.93%** | 57.15% | **−1.915** |
| Proxy, fitted diagnostic | 59.51% | 61.87% | 62.13% | −1.713 |

The lift was 1,458 matches, **14.06 points**. The first integer count that clears ten points is 5,484. The fit gap is 513/10,371, **4.95 points**. Every Stronghold improved, from +7.19 points on Shinden Asahina to +25.80 on Pillars of Virtue. The largest Stronghold contributed 1,249 decisions. The strict log likelihood was −1.965 against the raw Hard softmax at −13.318. Seven rejected first choices counted as misses. There were 162 decisions in sparse contexts retaining rule order.

Counts are strict / pooled pass / interchangeable, in that order. The guard applies to the pooled column in every row of at least 200 decisions.

| Decisions | n | Hard | Proxy, out of fold | Change in points | Rejected first |
| --- | ---: | ---: | ---: | ---: | ---: |
| All | 10371 | 4114 / 4446 / 4489 | 5669 / 5904 / 5927 | +14.06 | 7 |
| Action | 2880 | 669 / 669 / 681 | 1622 / 1622 / 1626 | +33.09 | 0 |
| Purchase and end | 2248 | 1342 / 1342 / 1342 | 1441 / 1441 / 1441 | +4.40 | 0 |
| Battle | 1865 | 345 / 677 / 694 | 697 / 932 / 941 | +13.67 | 5 |
| Declare or decline | 770 | 637 / 637 / 637 | 683 / 683 / 683 | +5.97 | 0 |
| Other | 581 | 347 / 347 / 349 | 358 / 358 / 361 | +1.89 | 0 |
| Equip | 456 | 75 / 75 / 84 | 86 / 86 / 91 | +2.41 | 0 |
| Attack assignment | 397 | 70 / 70 / 70 | 72 / 72 / 72 | +0.50 | 2 |
| Select battle | 361 | 179 / 179 / 179 | 236 / 236 / 236 | +15.79 | 0 |
| Proclaim | 338 | 323 / 323 / 323 | 338 / 338 / 338 | +4.44 | 0 |
| Defence | 204 | 75 / 75 / 75 | 84 / 84 / 84 | +4.41 | 0 |
| Focus | 107 | 16 / 16 / 16 | 37 / 37 / 37 | +19.63 | 0 |
| Discard | 106 | 15 / 15 / 17 | 10 / 10 / 12 | −4.72 | 0 |
| Favor | 57 | 21 / 21 / 22 | 5 / 5 / 5 | −28.07 | 0 |
| Duel | 1 | 0 / 0 / 0 | 0 / 0 / 0 | 0.00 | 0 |

**Restraint explains most of the lift.** On the 2,939 occasions Mendon passed, Hard matched 1,178 and the Proxy 2,488. That accounts for 1,310 of the 1,458 additional matches (89.8%). On the 7,432 other decisions the Proxy moved from Hard's 3,268 to 3,416, and chose a pass 1,262 times. A pass has a single label in the historical score, whereas actions can have many valid targets. A model that often passes can therefore predict more exact commands while missing good plays. In particular it matched only 62 actual attack assignments against 64 for Hard. The family including passes cleared the guard by two. This result alone says little about strength.

### One richer comparison before the arena

Register a second conditional logit on the same folds. The change addresses two measured weaknesses. Add bounded multi-front assignments using only offered units and battlefields, and more information about what an action does, what its target can do and the alternatives competing for a pass. Include current and later battlefields, ability and attachment effects, available production and pressure on the next recruit. Use L2 penalty 8 to shrink the additional features given the 4.95-point fit gap. No card identities. Keep the same minimum sample per training context, probability floor, derivative tolerance and evaluation protocol. No change to the published gates or five behaviour measures.

Retain the richer model only if it passes every 1A test, increases historical matches above 5,904 and also improves matches where Mendon took an action above 3,416. Report both, including the count of false passes. If it fails this selection test, keep the first model. Neither selection nor evaluation uses arena games. Budget 5–30 minutes for the export and 5–30 minutes for the fit.

### Richer model rejected

The second export ran 18:33:12–18:40:58 UTC (7m46s) and the fit 18:41:07–18:49:04 UTC (7m57s). Campaign counter 935,096 after evaluation. Three export workers, five fitting workers, same 16 folds and L2 penalty 8. The implementation is preserved in the experiment commit immediately following 1eb0d891. Rebuild that revision and use the same commands with `--l2 8`.

Multi-front proposals and additional action, payment, target and battle features increased coverage to 10,194/10,371. There were 184 refused proposals among 216,423, ten of them first choices. No rejected exact match. Every family of 200 or more held above Hard. Attack assignment including passes improved from 72 to 93 of 397, defence from 84 to 85 of 204 and battle from 932 to 958 of 1,865. Action dropped from 1,622 to 1,563 of 2,880. Favor fell to 2/57, discard rose to 13/106. The 21 extra attack matches included only one extra actual assignment. Most of the gain there came from declining.

| Result | Strict | Historical | Interchangeable | Historical log likelihood |
| --- | ---: | ---: | ---: | ---: |
| Out of fold | 5,671 (54.68%) | 5,894 (56.83%) | 5,913 (57.01%) | −1.757 |
| Fitted | 6,256 (60.32%) | 6,480 (62.48%) | 6,503 (62.70%) | −1.554 |

The historical score fell by ten matches. The fit gap rose to 5.65 points. On non-pass decisions the second model gained one match (3,417) and chose a pass 1,293 times. The Hard log score on this option set was −12.570, or −2.411 calibrated. Preserve the result and restore the simpler first model in full. This was an alternative in model selection. No fresh games have been used and the 1C retry remains unused.

### Freeze and arena registration

The first candidate generator from 1eb0d891 and the penalty-2 model are frozen. The rejected comparison is e4f466b7. Generate the runtime table with `python3 tools/bots/proxy/weights.py FIT src/L5R.AI/ProxyWeights.cs`. FIT holds the first model.json. Dropping coefficients below 1e-12 in magnitude changed zero first choices across the full 10,371 menus in a numerical parity check. Sparse contexts use rule order. The player retains the mandatory default-player and Loyal-discard decisions. The policy supplies a choice at every priority. The search uses those rankings, the usual Hard shapes and one additional attack whose assignment is left to the Proxy once the infantry offers exist. Both simulated seats inherit pxPolicy without lookahead. On a refused attack the Proxy uses the next ranked proposal at that version instead of retrying a barred search plan. No other bot gains these switches.

Build Release. Run `bash tools/bots/proxy/run.sh PART BLOCK OUTPUT` with a separate output directory for each registered sample. Re-use it only on interruption with unchanged settings. The script starts compared arms together, clears inherited trial settings, retains command fingerprints, uses the standard engine and sampler, and reports via arena.py. Only the timing sample uses the Contender, with no strength guard. Never tune on these blocks. The schedule below fixes the sample and decisions before any fresh games.

| Part | Block | Fixed design | Expected time |
| --- | ---: | --- | --- |
| speed | 13100 | 76 Proxy self games and 76 Contender self games, development deck offsets 1 and 5, both labels on the same deals, three workers per arm, five-minute cutoff | 2–20 min |
| behaviour | 13200 | Original 124 diagnosis deck pairs in filename order, including repeated lists. One new seed per pair. Three concurrent copies of each pair, the two Hard mirror labels and proxysearch in Mendon's seat against Hard. Three pairs at a time, 20 minutes per game | 3–8 hours |
| strength | 13300 | All 342 ordered development pairs, same seed both seats. 684 games each for the Hard mirror, proxy versus Hard and proxysearch versus Hard. Three workers per arm, nine-minute cutoff | 9–24 hours |

A game uses 1,000,000 + 10,000 × block + zero-based pair index as in the tournament. Each sample has an A/A mirror. Keep every failure, time limit and unfinished game. For the timing mirror check determinism and the ratio of mean full game times (Proxy at most 1.5 times Contender), without comparing win rates. For the searching controls check duplicate commands and outcomes as in Stage 0, including one-sided timeouts. Report Wilson intervals descriptively and the paired two-sided exact sign test on jointly decided flips. No sequential looks or early stopping for gain. The 1C decision uses the registered 65% of decided games with at least 660 games played. A gain of more than 15 points must repeat on a new block before it can count.

For 1B the same ProxyMeasures observer that reproduces the recorded counts now observes accepted commands from each fresh game. The five references and their denominators stay as in the Stage 0 audit. Seat zero supplies all figures. For the original Hard-loss subset use games where Hard lost to the challenger. Show an all-game sensitivity result too. A tie at the midpoint does not count. The guard requires at least four of the following five comparisons using unrounded quantities.

| Measure | Hard | Mendon | Closer to Mendon |
| --- | ---: | ---: | ---: |
| Passes in battle when ahead on paper | 26.5% | 51.6% | >39.05% |
| Battle cards played into battles with no Province result | 57% | 25% | <41% |
| Cards in hand at turn 10 | 4.0 | 5.6 | >4.8 |
| Personalities in play at turn 8 | 1.9 | 3.3 | >2.6 |
| Units lost a game | 4.25 | 1.22 | <2.735 |

The shared observer reproduced the original Stage 0 audit in 1m59s. The scorer reproduced the 76 original mirror pairs and their 18 divergences and counted zero of five at the midpoints. No strength result can establish human realism on its own.

### Speed failed, block 13100 retired

At 1b006a4e from 18:51:18–18:57:22 UTC (6m04s), both mirrors repeated every accepted command. The Contender averaged 4.650 seconds, the Proxy 12.979 seconds. Ratio **2.791**, above 1.5. Both copies of Lion Legacy against Pinned Lion, seed 132000190, hit the five-minute limit on turn 74 after 779 accepted commands and no refusals. The first seat declared 27 attacks without assigning a single unit. The other 74 games finished in 384.34 combined seconds (Contender 345.45). Both slow copies count.

A diagnostic replay of the failed deal explains the discrepancy. On turn 10, 87.4% of predicted probability was on sending units. The most likely individual assignment had 9.2%, below the 12.6% on passing. At turn 23, a 67.3% chance of committing was divided among assignments with a maximum of 8.7%. Repeated empty attack phases allowed the armies and Action menus to grow. This deal is for diagnosis only.

### Assignment decision repair, registered before scoring

Keep fitted scores and folds frozen. On a choice exclusively between passing and assigning units, decide which of those two outcomes has greater total probability. Choose the most likely command within that outcome. Evaluate both attack and defence this way as one change. All other rankings and all probability scores stay unchanged. Compare with the first policy on exactly the original left-out decisions. Require strictly higher overall agreement, higher agreement on non-passes, all original guards and the five-point fit limit. Use a fresh speed mirror before any subsequent arena comparison. Never extend block 13100.

The assignment decision repair passed the pre-registered comparison. Use `fit.py FEATURES OUTPUT --rescore-from FIT --group-assignments` to apply the two-stage choice to the frozen fits. The rescore ended at 18:58:22 UTC. No new coefficients, training or likelihood changes. Strict agreement is now 5,672/10,371 (54.69%), historical **5,907/10,371 (56.96%)** and interchangeable 5,930/10,371 (57.18%). The fitted diagnostic is 59.49%, 61.86%, 62.11%. The 508-match historical fit gap is 4.90 points. Attacker assignment including passes is 74/397, defence 85/204. No other family changed. Non-pass matches increased from 3,416 to 3,423 and false passes fell from 1,262 to 1,191. Seven rejected first choices remain counted as misses. The 1C retry has not been used.

Check the old deal only to reproduce and verify the defect. Confirm the new decision rule on **block 13400** with the same timing design as 13100, no extension. Keep 13200 and 13300 reserved for behaviour and strength respectively. Estimate 2–20 minutes.

The isolated regression on the retired seed now ended by Honor on turn 16, 158 commands. There were three declarations and three assignments. The observed deal is excluded from evidence for the repaired speed.

### Repaired speed passed

At 65502562, 19:00:55–19:02:49 UTC (1m54s), all 152 games finished. For both bots the two copies of all 38 deals agreed on every command and winner. Mean full-game time was 3.854 seconds for the Proxy and 4.414 seconds for the Contender, ratio **0.873** against the 1.5 ceiling. Mean game lengths were 15.37 and 13.82 turns respectively. The longest Proxy game took 17.8 seconds. This comparison measures speed only. Campaign counter 995,060 at the first post-run check.

### Diagnostic on the frozen predictions

During block 13200, examine only the previously saved out-of-fold predictions. Run `python3 tools/bots/proxy/restraint.py FEATURES GROUPED POSITIONS` on the first corrected export, frozen grouped rescore and Stage 0 positions. Sum the probability of both kinds of pass within each menu, then add across menus. Compare this expected count with the number of times the policy put a pass first. A refused first choice still counts as a proposal here and as a miss for agreement. This is a replay diagnostic only. Gate 1B still uses accepted commands in the fresh games.

| Recorded opportunities | Decisions | Mendon passed | Hard proposed pass | Expected passes from probabilities | Proxy proposed pass | Of those, passes with probability below half |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| All | 10,371 | 2,939 | 1,329 | 2,953.3 | 3,679 | 966 |
| Action priority | 3,306 | 1,471 | 441 | 1,484.8 | 2,101 | 731 |
| Battle actions | 1,879 | 817 | 490 | 811.9 | 969 | 200 |
| Ahead on paper | 895 | 462 | 238 | 454.0 | 592 | 138 |

A pass can outrank each individual play even where the combined probability favours acting. The sum of pass probabilities is close to the observed total, which does not establish calibration on individual decisions. In the 895 ahead positions, the policy proposed 130 more passes than Mendon made. It matched 499 choices to Hard’s 308, but on the 433 occasions where Mendon acted it matched 85 to Hard’s 94. On his 153 Strategy uses in that group it proposed 90 passes, matching his actual play five times to Hard’s 19. One of the 592 proposed passes in the ahead group was refused. The frozen Hard run found one more pass than the published reference. Keep 26.5% for every gate.

The result suggests a distinction between deciding to act and choosing the particular card, target or payment. It also shows why the 14.09-point lift needs an independent playing test. Neither the frozen policy nor the registered arena design has changed.

## 1B result, incomplete

Block 13200 ran 19:06:02–22:28:26 UTC (3h22m24s) with 65502562. Campaign counter 1,124,867 at completion. Recorded all 372 games. The scorer exited 1 because two of the 124 proxysearch games were unfinished. Keep these records and the completeness check. **Four of the five figures are closer to Mendon in both summaries. Do not record a clean pass.** The first column includes every measured command up to termination. A card from an interrupted battle may have a result that is still unknown. The second column drops both unfinished games to show how much that could matter. Neither treatment recovers the missing outcomes.

| Section 4 measure | All recorded play | Completed games only | Hard reference | Mendon reference | Closer to Mendon in both |
| --- | ---: | ---: | ---: | ---: | --- |
| Passes in battle when ahead on paper | 466/725 (64.28%) | 434/687 (63.17%) | 26.5% | 51.6% | Yes |
| Battle cards played into battles with no Province result | 204/399 (51.13%) | 194/385 (50.39%) | 57% | 25% | No |
| Cards in hand at turn 10 | 363/54 (6.72) | 363/54 (6.72) | 4.0 | 5.6 | Yes |
| Personalities in play at turn 8 | 351/124 (2.83) | 345/122 (2.83) | 1.9 | 3.3 | Yes |
| Units lost a game | 94/58 (1.62) | 94/58 (1.62) | 4.25 | 1.22 | Yes |

Use `arena.references(records)` on all test records and on the subset with a winner and no error. As in the registration, the third and fifth rows use games lost by Hard, including only those reaching turn 10 for the hand count. Removing the condition on winning changes these two figures to 825/118 (6.99) and 397/124 (3.20) across all records or 810/116 (6.98) and 381/122 (3.12) in completed games. Only three of the five would be closer. Among the 64 completed losses the pilot had 7.21 cards on turn 10 in games reaching that turn, lost 287 units, and spent 134/222 battle cards with no Province result. Wins had 60/163 such cards. Saving cards is leaving some opportunities unused. The counts alone cannot tell whether an individual play was a mistake.

The published reference for passing is Hard answering in Mendon’s positions. In the first Hard control on the new deals, Hard passed in 1,146/1,700 favourable decisions (67.41%) across 123 completed games. The controls reach different positions. Absolute distance from the published figure cannot by itself attribute a behaviour change to the policy. Keep the same five fixed references.

**Paired results.** Proxysearch won 58/122 decided games (47.54%, descriptive 95% Wilson 38.89–56.34%). In 121 jointly decided deals against the first labelled Hard control, 24 flipped to wins and 18 to losses, two-sided exact sign p = 0.4408. The Hard mirror was 122/246 (49.59%, 43.40–55.80%). The first control piloting the same seat as the challenger won 52/123. Of 124 mirror pairs, 11 command sequences diverged, every first difference at a one-sided timeout. Three changed winner. No inference of a gain. This is the recorded deck mix. Strength uses a separate paired development sample.

**Unfinished games.** Both Hard controls on 133000044 stopped after the same 39 accepted commands. On turn 4 they repeated an assignment barred by Shieldman 25 times. The proxysearch game took 234 accepted commands with no refusals. The diagnosis regression at command 47 of 20261202-100442-335 reproduced the stale plan. Turning on pxPolicy in that memory after the refusal produced an accepted alternative. All five Proxy option and four registry checks passed on the frozen engine. During this run PR #1645 independently fixed the upstream attack offers and bot plans.

- On 133000019 the 20-minute cutoff interrupted battle on turn 51 after 900 accepted commands. All 19 declarations led to assignments. Of 33 search fallbacks, 30 were by Hard.
- On 133000052 both armies reached 18 Personalities. Just one declaration and one assignment in 80 turns. All eight Provinces stood. Both bots hit 36 attack declaration deadlines apiece. The game reached the turn cap after 1,003 accepted commands. Neither unfinished challenger game had a refusal.

**Cost.** Search times for the labelled seat, in seconds. Means include games with zero searches. The two Hard labels together logged 1,104 fallbacks across both seats in 128 games. The challenger games logged 705 across both seats in 69 games.

| Pilot | Searches | Median | p90 | p99 | Max | Mean thinking per game | Max per game |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Hard mirror | 7,558 | 2.731 | 8.299 | 10.093 | 11.096 | 109.0 | 459.2 |
| Proxysearch | 3,667 | 1.557 | 6.217 | 10.402 | 17.150 | 73.9 | 440.1 |

## 1C run

Block 13300 started at 22:29:23 UTC on December 21. Same engine and policies as block 13200. The build differs only by a test of a rejected plan. The newly merged upstream changes to Focus Effects and to all bots’ legal attackers belong to a later build. Do not change any running arm.

### Integration checkpoint

The block 13300 runner corresponds to 1942b8a7. The source branch subsequently integrated main e024d36d in 05d342e0. PR #1643 fixes Focus Effects and #1645 removes barred attackers from engine offers and bot plans. Neither change is present in any of the running arms. In a separate diagnosis-only test checkout with legacy unsealed fixtures, a one-core Release build succeeded with zero warnings. All five Proxy option tests passed. The updated regression at command 46 of 20261202-100442-335 gives the eligible attacker extra Force in the fixture, checks that the barred Personality is absent from every proposed attack, and simulates a refusal of the eligible unit’s first assignment. The next command must differ and be accepted. The old regression on the actual refusal remains reproducible at 1942b8a7.

## 1C result and pause for review

All 2,052 games were recorded. Block 13300 ran from 2026-12-21 22:29:23 to 2026-12-22 04:56:15 UTC, elapsed 6:26:52. The campaign counter at the review checkpoint was 1,178,527 tokens (553,239 since Stage 1 began, including context and tools). Each group has 684 distinct scheduled records. The saved per-game records match the final reports, including the unfinished games.

**Failed.** Proxysearch won 361 of 677 decided games (53.32%). The requirement was at least 65% of decided games in at least 660 games played. The percentage is based on games with a winner. Paired flips compare the same decks, seed and challenger seat against the labelled Hard control when both games had winners.

| Challenger against Hard | Wins / decided | Win rate | Descriptive 95% Wilson | Unfinished | Paired flips and joint sample | Two-sided sign p |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Hard | 337/672 | 50.15% | 46.38–53.92% | 12 | Baseline | — |
| Proxy alone | 227/677 | 33.53% | 30.08–37.17% | 7 | +67 / −176 in 667 | 1.80544e-12 |
| Proxy with search | 361/677 | 53.32% | 49.56–57.05% | 7 | +118 / −95 in 668 | 0.131512 |

Of 342 duplicate Hard deals, the command traces differed on 20. Eighteen first differed when one search timed out. On 134000056 and 134000058, one trace ended at the game cutoff before the other. The winner field differed on seven deals, including any change from a winner to an unfinished game. Treat the observed +23 net flips as inconclusive (p = 0.132). The standalone pilot won 33.53%, well below the searching version at 53.32%. The latter ranged from 7/36 with Asahina Crane to 30/36 with Unicorn Maidens. These small deck samples are descriptive.

Unfinished outcomes on the frozen version, with engine refusals and time limits retained. Hard had 8 killed, 4 illegal. The Proxy alone had 4 killed, 3 illegal. Proxysearch had 4 killed, 2 illegal, 1 out of time. Across all three groups, 9 game records mention Shieldman in the failure message. An unresolved game remains recorded and contributes no win to either side. The run did not use the subsequent upstream fix.

Timing in seconds for the labelled seat. Per-game summaries include games with zero searches. The Mac CI job overlapped the first part of the block. The wall-clock deadline makes timing sensitive to that load.

| Pilot | Searches | Median | p90 | p99 | Max | Mean thinking per game | Max per game |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Hard | 16,932 | 1.401 | 4.133 | 10.008 | 10.892 | 48.8 | 322.5 |
| Proxy with search | 17,564 | 0.762 | 2.645 | 8.496 | 10.694 | 31.4 | 242.3 |

This result measures play against the pinned Hard bot. There has been no human evaluation of this pilot. The 34 reserved replays remain sealed. The owner requested a pause at the end of the current block. No second attempt, extension or promotion. At e32121e2 the Windows jobs and all five policy tests on macOS passed. Mac CI failed at the server’s ten-second test-room creation timeout. Verification under lower load remains pending.
