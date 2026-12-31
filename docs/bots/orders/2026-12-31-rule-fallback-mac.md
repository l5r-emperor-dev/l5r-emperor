# Order for Mendon's Mac: how often did the recent bot rules fall back? (#1811)

Written on the Windows PC on 2026-12-31 for a Claude session on Mendon's Mac. Mendon starts it with:

> Run the order docs/bots/orders/2026-12-31-rule-fallback-mac.md

Mendon gives the Mac to this order alone. Work through it without asking; the only thing needed from Mendon is step 1.

## The question

Mendon, 2026-12-31: "how often are we measuring differences between a bot and a bot that falls back because the new logic is cutoff?" Answer it for the rules of the arena runs already made. Read the skill `rule-fallback-check` first; it explains every number below.

## 1. Before starting

- The Mac is on mains power with the lid open, and no arena, game or build is running.
- The CI runner on this Mac must be off, or a test job changes the timing. It needs Mendon's password, so ask Mendon to type this (Claude never enters it):

  `! sudo launchctl bootout system/dev.l5r-emperor.actions-runner`

- Use a clean checkout at the newest `origin/main`. If the usual one holds unfinished work, make a separate worktree and leave the work alone. Do not pull, build or edit in that folder while the checks run.

## 2. Run the checks

Eight side by side is what the last arena runs used here (two arms, four workers each). Seven checks of 30 minutes, each with some minutes more to finish the turns that are running: about four and a half hours. Start it in the background and wait for it to end:

```
bash tools/bots/fallback_checks.sh 30 8 \
  none=none \
  keep=hlCounter,hlWon,hlSpare,hlBorder \
  danger=hlWhy,hlCav,hlAim,hlDangerAim,hlUnseen,hlDanger \
  act=hlAct,hlActFar \
  buy=hlPress,hlProd,lkBuy,lkMix \
  any=lkAny \
  longer=lkTA=32
```

| Name | What it is |
| --- | --- |
| `none` | Highlander against itself: the differences the clock makes alone |
| `keep` | the last arena arm, block 12113 (no clear difference) |
| `danger` | the arm before it, block 12112 |
| `act`, `buy` | the Action-phase and purchase searches, the ones most likely to be cut off (blocks 12104 to 12107) |
| `any` | keep the finished part of a search that is cut off |
| `longer` | the Action phase gets 32 seconds, not 16 |

If it is stopped, the same command goes on from where it was. Leave the Mac alone meanwhile: other work on it changes the answer.

## 3. Look closer where it is needed

For each of `keep`, `danger`, `act` and `buy` that ends in FIX FIRST or NOT CLEAN, run its rules one at a time with the same script, 20 minutes each (for example `won=hlWon`). A rule that needs its partner (`hlActFar` needs `hlAct`) stays with it. When a 95% range crosses 20%, repeat that check once with `L5R_RF_SEED=1` under a new name. Stop after six more hours at most and say what was left out.

## 4. Report

1. Write `docs/bots/experiments/2026-12-31-rule-fallback.md`: the commit, the Mac, the load at the start and end of each check, one table (name, shown, hidden, false, hidden share and false share with their ranges, games unchanged, decisions cut off a game, thinking a game) and the table by kind of search for every check that is not READY.
2. Answer in plain words, first: which past arena results can be trusted, which compared the bot with itself and how much, and what `none` says about the clock.
3. For each rule that is not READY, one recommendation from the skill's list: fix it, give that kind of search a longer limit (which knob, how many seconds, how much more thinking a game), or change the limit for both bots. Say whether `any` and `longer` play what the full search would more often.
4. Branch `claude/1811-fallback-results`, handoff, audit, PR; merge when every check is green and no `nightly-broken` issue is open. Link it on issue #1811.
5. Tell Mendon the answer, and ask Mendon to turn the runner on again:

   `! sudo launchctl bootstrap system /Library/LaunchDaemons/dev.l5r-emperor.actions-runner.plist`

## Limits

- Change no bot's play and no limit in the game: recommend, and wait for Mendon's yes.
- No arena run, friends pack or release. Nothing on the online server.
- If a check fails or the numbers look wrong, say so with the output. Do not tune the check until it says READY.
