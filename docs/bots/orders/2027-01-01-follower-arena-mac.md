# Order for Mendon's Mac: the arena for the Follower rules (#1820, #1840)

Written on the Windows PC on 2027-01-01 for a Claude session on Mendon's Mac. Arenas no longer run on the PC. Start only when `2026-12-31-rule-fallback-mac.md` is finished and Mendon has given the Mac to this order.

## The question

Does Hard win more with `hlSpread`, `hlMore` and `hlFavor`, on Mendon's own decks? The plan and what is already measured: `docs/bots/experiments/2026-12-31-follower-value.md`.

## 1. Before starting

- Mains power, lid open, nothing else running, and the CI runner off (`docs/SELF_HOSTED_RUNNER.md`; only Mendon can type its password).
- A worktree of its own at the newest `origin/main`. Do not touch the files in the main checkout.
- The decks: the address and the commit to use come with the message that gives this order. They are Mendon's and private: never commit them, or a file that holds them, to this repository. Set `L5R_DECKS_DIR` to their folder. It must hold 38 `.txt` files; 37 are played, Mantis Spirits being the same as a deck the game ships. If the script says another number, stop and ask.

## 2. Check the time limit on this Mac

The check on the PC was READY, but the limits are in seconds. First read the results of `2026-12-31-rule-fallback-mac.md`. If they show that this Mac cuts off searches much more often than the PC, tell Mendon before going on. Then:

```
L5R_RF_BASE=lkTA=40 bash tools/bots/fallback_checks.sh 30 8 follower=hlSpread,hlMore,hlFavor
```

READY: go on. Anything else: run it once more with `L5R_RF_SEED=1` under another name. If that is not READY either, stop and report.

## 3. The arena

```
bash tools/bots/arms.sh <full path outside Git> 12115 1,4,7,10,13,16,19,22,25,28 30 4 "f-base=lkTA=40" "f-more=lkTA=40,hlSpread,hlMore,hlFavor"
```

Two arms of 720 games, 4 side by side each, probably 14 hours or more. The same command goes on with a run that was stopped. After half an hour look for games with an `Error` in `*.games.jsonl`; if more than one in fifty has one, stop and report the message. Nothing else runs on the Mac meanwhile.

## 4. Looks and stopping

At one third, two thirds and the end, with the rule fixed before the run:

```
python3 tools/bots/interim.py --baseline <path>/f-base --arm <path>/f-more
```

Stop at a clear result (p below 0.0221), or from the second look on when the chance of one is below 10%. Do not stop for any other reason, and change neither rules nor decks during the run.

## 5. Report

1. Add the results to `docs/bots/experiments/2026-12-31-follower-value.md`: commit, machine, the check of step 2, wins of each arm, the looks, errors and cut-off games, Personalities in play at turns 3 to 6, and attachments put on a unit that already has three. Totals only; no deck lists.
2. Branch, handoff, audit and PR as in `AGENTS.md`; merge when every check is green. Link it on #1820.
3. Tell Mendon in plain words what it shows. The rules stay off: adoption is Mendon's decision. Remind Mendon to turn the CI runner on again.
