---
name: rule-fallback-check
description: Before a long arena run of an L5R bot rule, estimate how often the rule is cut off by the search time limit and falls back to the older bot, so that the arena does not compare the bot with itself; then decide whether the rule needs a fix or more time to think. Use when a bot rule or knob is about to go into an arena run or tournament, when an arena result shows no difference, or when asked how often a bot rule times out or falls back.
---

# Rule fallback check

A search that passes its time limit throws its work away and plays what the older rules choose. A rule that is often cut off is then measured against itself, and "no difference" says nothing about the rule. This check takes about a quarter of an hour; an arena run takes a night. Follow AGENTS.md for the issue, branch, handoff and merge.

## Run it

1. Build Release and stop other heavy work. The limit is in seconds, so load changes the answer. Run it **on the machine that will play the arena, with as many games side by side** (`L5R_RF_JOBS`).
2. From the repository root:

   ```
   bash -c 'source tools/env.sh && dotnet build -c Release tests/L5R.AI.Tests'
   L5R_RF_RULES=<rule,rule=value> L5R_RF_OUT=artifacts/bots/fallback/<name>.jsonl \
     bash -c 'source tools/env.sh && dotnet run -c Release --no-build --project tests/L5R.AI.Tests -- --filter rule-fallback-run'
   ```

   A rule Highlander already has is taken out of the other bot. `none` compares Highlander with itself: run it once for a machine and load, to see how many differences the clock makes alone. The other settings are at the top of `tests/L5R.AI.Tests/RuleFallback.cs`.
3. Several checks: `bash tools/bots/fallback_checks.sh <minutes> <jobs> name=rules ...` runs them one after another, so each has the computer to itself, and continues a run that was stopped. The reports are in `artifacts/bots/fallback/`. On a Mac it keeps the computer awake and refuses to start while the CI runner is on.
4. Several rules in one arena arm: check them together, as the arena will play them. If the result is not READY, check each alone to find the one to change.

## Read it

Both bots are asked at the same positions. A decision that was cut off is asked again with five times the limit.

| Class | Meaning |
| --- | --- |
| shown | the rule changes the move, and the arena would see it |
| hidden | the rule would change the move, but the cut-off plays the old one: the bot against itself |
| false | the moves differ only because one bot was cut off |

| Result | What it means | What to do |
| --- | --- | --- |
| FIX FIRST | more than 20% of the rule's changes are hidden | no arena run; see below |
| NOT CLEAN | more than 20% of the differences seen are false | no arena run; see below |
| TOO RARE | more than half of the games would be played exactly as without the rule, even at the high end of the range | the arena can hardly find an effect: test it on positions where it acts (`docs/bots/README.md`), or put it in a bundle |
| TOO LITTLE DATA | fewer than 10 changes seen | run longer or with another `L5R_RF_SEED` |
| READY | none of these | register the arena run and put the report in its note |

A rule about the limit itself (`lkAny`, `lkT...`) changes only decisions that are cut off, so its changes always count as false. Read the two "still played what the full search would" lines instead: the rule helps when its share is clearly higher.

Read the 95% ranges, not only the percentages. When a range crosses 20%, run it again with another seed before deciding. The 20% and one half are working limits set in issue #1811, not measured ones.

## When the rule is cut off

Look at the table by kind of search, and at the hidden and false examples under it. Then take the first of these that fits:

1. **The rule wastes time.** It adds options that never win, or searches positions it could settle by itself. Fix the rule: fewer options, fewer samples (as `hlActN` does), or no search there.
2. **The search is worth its time, and only that kind is cut off.** Give that kind a longer limit: `lkTA` for the Action phase, `lkTP` for purchases, `lkTD` for defences, `lkT` for the rest. The last column says how many seconds finish 95% of them. **Give both arms the same limit**, or the arena measures the time and not the rule.
3. **The other bot is cut off as often.** Then the limit is the problem and not the rule. Say so; do not hide it in a rule's exception.

Run the check again after any change. Report the extra thinking a game: a longer limit makes the arena slower and a person wait longer. A fix that changes how a bot plays in the game, a new limit included, needs Mendon's yes; an arena arm does not.

Done when the report says READY, or the rule is set aside with the reason, and the report is in the experiment note.

## What it does not tell

- Whether the rule is any good. It says only whether the arena can find out.
- The turns before the measured one are played by the rules alone, so the positions are close to the arena's and not the same.
- Both seats play Highlander here. An arena against another bot reaches other positions.
