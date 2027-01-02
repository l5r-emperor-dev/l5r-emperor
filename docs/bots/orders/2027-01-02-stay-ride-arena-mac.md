# Order for Mendon's Mac: the arena for `hlStay` and `hlRide` (#1856)

Written on the Windows PC on 2027-01-02. Start only when Mendon has given the Mac to this order.

**The question:** does Hard win more with `hlStay` and `hlRide`, on Mendon's own decks? What is already measured: `docs/bots/experiments/2027-01-02-stay-and-ride.md`.

1. **Before starting, the decks and the report:** as in steps 1 and 5 of `2027-01-01-follower-arena-mac.md`, with this experiment's note and issue #1856. Use the newest `origin/main` and a fresh copy of the decks.
2. **Time limit:** `L5R_RF_BASE=lkTA=40 bash tools/bots/fallback_checks.sh 30 8 stayride=hlStay,hlRide`. READY: go on. Anything else: once more with `L5R_RF_SEED=1` under another name, then stop and report.
3. **Arena:**

```
bash tools/bots/arms.sh <full path outside Git> 12116 1,4,7,10,13,16,19,22,25,28 30 4 "g-base=lkTA=40" "g-stay=lkTA=40,hlStay,hlRide"
```

4. **Looks:** at one third, two thirds and the end, `python3 tools/bots/interim.py --baseline <path>/g-base --arm <path>/g-stay`. Stop at a clear result (p below 0.0221), or from the second look on when the chance of one is below 10%.
5. **Report beside the wins:** Personalities in play at turns 3 to 6, and attacks declared. The rules stay off; adoption is Mendon's decision.
