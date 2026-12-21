# Highlander practice trial (#1633)

## Plan recorded before play

Base `e4a50ad6c`. The existing Hard (Conan) and Highlander configurations stay available as controls. This trial is opt-in. It is separate from #1623 and uses its own seeds.

Hypothesis. A player can exploit repeated hand spending, predictable duel commitments and a failure to recognize the last chance to attack. Test additional lines of play and better evaluation of those choices on Highlander, while retaining the Action search and the engine's hidden-card sampler. Keep a record of negative results.

1. Check the 19 interview decisions against stock Highlander and the trial. They are development examples. Inspect regressions, including Q17's acceptable gamble. Use only the diagnosis games for development. Reserve the 34 human holdout games for one comparison after the choices are frozen.
2. Use fresh development seeds starting at 16330 for exploratory screens, both seats. Compare the actual practice decision paths including the duel chooser. Check cost and agreement separately. The existing tests with independent redeterminizations can estimate the value of an individual move from a replay. A continuation played by bots is only a proxy for what a person will do.
3. Freeze the candidate before block 16410. On that block use four cyclic opponents per development deck (offsets 1, 5, 9 and 13 in development pool order), each pairing played with independent shuffles in both seats. That is 152 games per configuration at today's pool size. Compare trial and stock Highlander against Hard on the same games. Use the practice duel path on both sides, 25-minute game budget. Do not extend the block after seeing results.
4. Aim for at least 60% of decided games against Hard and a one-sided exact binomial p below .025 against 50%. Report paired changes from stock separately using a two-sided exact test on discordant games. Count undecided games, timeouts, exceptions, stalls, seat and deck results, and thinking time. Check whether the conclusion survives scoring undecided games against the trial. Check for deck collapses and keep any soundness failure visible. The longer-term target is 80%.
5. Confirm a promising fixed candidate once on independent deck holdout block 16411, one seed over all ordered pairs including a held-out deck, both seats. Report human agreement on untouched games separately. A stronger live opponent still needs human games and feedback. No automatic replacement of Hard.

Timing. The interview suite and initial samples will set the machine estimate. At the cost in #1594, a full comparison can take hours.

## Withdrawn on 2026-12-21

The owner replaced this plan with the Proxy campaign before the first pilot finished. The preliminary no-history interview screen gave 5/19 for stock and 9/19 for the prototype. The two pilot arms wrote two games and one game respectively on block 16330 before shutdown. No strength estimate is warranted. Blocks 16410 and 16411 were never started. Retire all three numbers. The prototype and the single practice entry have been set aside. No bot or practice change is included in the baseline PR.
