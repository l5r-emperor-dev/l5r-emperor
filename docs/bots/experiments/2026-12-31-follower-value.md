# Highlander: one more Follower against the next Personality (#1820)

## What was asked

Mendon, 2026-12-31, after three games against Hard with Journey's End Keep: the deck "under buys personalities and overloads individual personalities with followers", and in the last one the bot "bowed her to take the favor instead of pressing its advantage". The same day: the rule is not for the Unicorn only; it "evaluates the value of incremental followers on an individual as opposed to waiting to recruit another personality", and the bot should come closer to "my spread of followers and recruitment of personalities".

## His pattern

166 recorded games (the held-out games were not read), all decks.

| | Mendon | The bots in those games |
| --- | --- | --- |
| Attachments on a unit that already had three or more | 9 of 591 (2%) | 96 of 564 (17%) |
| Attachments on a unit that already beat every Province | 40 of 591 (7%) | 110 of 564 (20%) |
| Attachments that cost him a recruit he could have paid for | 37 of 540, and he attacked that turn in 32 | 41 of 507, and it attacked in 18 |
| Where loads differ, the least loaded Personality was chosen | 263 of 327 | 54 of 129 |
| Decks with 8 or more Followers: Personalities at turns 3, 4, 5 and 6 | 1.95, 2.30, 3.85, 5.36 | 1.04, 1.73, 2.43, 4.23 |

The bots are those that played the games, mostly older than today's.

## What was built

`TrainingOpponent.Attachments.cs`. The rules read Force, attachments, Gold and Provinces, never a Clan or a card's name.

- `hlSpread`: an attachment goes to the unbowed Personality with the fewest attachments, then the highest Force; a Spell to the weakest unit among them.
- `hlMore`: the attachment's worth on this Personality now against its worth kept in hand. Now: its Force (half for what goes past the strongest Province) and its abilities, less a share for each attachment already there, twice as much when the unit comes to beat a Province with it. Kept: its full worth when a Personality in the row can be recruited, half when none can, less with a full hand, and the recruit's Force on top when this card would spend its Gold and the bot does not attack.
- `hlFavor`: the only unit that beats a standing Province alone is not bowed for the Favor. The older `lobby` rule already refused this, but the Action search weighed it all the same, and chose it on turn 11 of the last game. The new rule is kept out of the search too.

## Agreement with his own turns

The bot's rules, without the Action search, asked at each of his Action-phase turns in the same 166 games. The setting `hlMoreP` (80 or 100) was chosen on these games, so the last column flatters the rule a little.

| | Today's bot | `hlSpread` | `hlSpread,hlMore`, 80 | 100 (chosen) |
| --- | --- | --- | --- | --- |
| He attaches (591): the bot attaches | 223 | 224 | 208 | 196 |
| … to a Personality with none yet | 138 (62%) | 176 (79%) | 173 (83%) | 174 (89%) |
| … to one with three or more | 10 | 3 | 0 | 0 |
| He stops with an attachment possible (263): the bot attaches | 104 | 108 | 76 | 45 |
| Two or more Personalities, both attach: the same one | 74 of 145 | 84 of 146 | 78 of 137 | 75 of 133 |

The bot attaches at far fewer of his attaching turns than he does because it often plays another action first; the rules change that little.

## Time-limit check

`rule-fallback-check`, the three rules together, 10 side by side, 43 turns reached: **READY**. The rules change about 9.5 decisions a game and no sampled game would be played as without them. 8 of 41 changes were hidden by the cut-off (20%, range 5% to 32%), 1 was false. Thinking a game: 12.5 minutes with the rules, 13.0 without; searches cut off: 39 against 47. Because the range crosses 20%, the check was repeated:

| Run | Action limit, both bots | Shown | Hidden | False | Result |
| --- | --- | --- | --- | --- | --- |
| 1 | 16 s | 32 | 8 | 1 | READY, hidden 20% (5% to 32%) |
| 2, another seed | 16 s | 23 | 4 | 8 | NOT CLEAN, false 26% (9% to 44%) |
| 3, another seed | 40 s (`lkTA=40`) | 23 | 2 | 0 | READY, hidden 8% (0% to 22%), false 0% |

About a third of the Action searches were cut off at 16 seconds, in both bots, and about one in twelve at 40. The arena therefore gives both arms `lkTA=40`. That is an arena setting: the Hard level players meet keeps its limit. Thinking a game: 14.2 minutes with the rules, 14.7 without.

## Arena, planned before the run

Block 12114, one seed, Highlander with and without `hlSpread,hlMore,hlFavor`, both with `lkTA=40`, against `hard` (Conan), Release build of the newest main (`d584241f`), two arms together with 4 workers each, a 30-minute cutoff and the fixed mixed order (`L5R_TOURN_SHUFFLE=1`). The decks are Mendon's own local decks as they are at the start, not the built-in pool, because his complaint is about them; 37 of them and the two presets, three held out by the fixed rule; ten cyclic offsets give 720 games an arm (`f-base`, `f-more`). Started on the Windows PC on 2026-12-31 and stopped after 42 games without a look at the wins: a bot failure (#1834) had ended 5 of the first 41. Mendon then moved arenas off that PC, so the run starts from the beginning on Mendon's Mac on block 12115, with the failure fixed and the time-limit check repeated there (`docs/bots/orders/2027-01-01-follower-arena-mac.md`). Looks and stopping rule as on block 12113 (`tools/bots/interim.py`, p below 0.0221). Read beside the wins: Personalities in play at turns 3 to 6, and attachments on a unit that already has three.

It cannot say which of the three rules did it. Adoption is Mendon's decision.

## Arena result: no clear difference

Block 12115, commit `e1e48946`, Mendon's MacBook (M5), 2027-01-01 from 09:29 to 15:52 UTC, two arms of 4 games side by side, 37 of Mendon's decks. The run stopped at the second look by the rule fixed beforehand.

Time-limit check on this Mac first (`lkTA=40`, 8 side by side, 318 samples, none failed): **READY**. Hidden 2% (0% to 4%), false 1% (0% to 2%); 1% of Action searches cut off, in both bots.

| Look | Decided in both | Wins without | Wins with | Changed by the rules | p | Verdict |
| --- | --- | --- | --- | --- | --- | --- |
| 1, a third | 240 of 240 | 146 | 155 | +22 / −13 | 0.175 | go on |
| 2, two thirds | 478 of 480 | 291 (60.9%) | 298 (62.3%) | +41 / −34 | 0.489 | stop: chance of a clear result 1% |

The difference is +1.5 points (95% range −2.1 to +5.0). The lead of the first third did not continue: the second third was +19 / −21. One game in each arm reached the 30-minute cutoff; there were no other errors.

What the rules did, in the 478 games decided in both arms, a game:

| | Without | With |
| --- | --- | --- |
| Attachments | 2.61 | 2.29 |
| Cards bought in the Dynasty Phase | 11.29 | 11.63 |
| Attacks declared | 2.80 | 2.90 |

Units and Personalities are only in the full logs, which the arena keeps for games Highlander did not win. So this table is the 146 games lost in **both** arms, not a picture of all games:

| | Without | With |
| --- | --- | --- |
| Personalities in play at the start of turns 3, 4, 5 and 6 (both players' turns counted) | 0.51, 0.82, 1.34, 1.54 | 0.49, 0.83, 1.38, 1.58 |
| Attachments on a unit that already had three or more | 8 of 344 (2%) | 2 of 301 (1%) |
| Attachments on a Personality with none yet | 220 of 344 (64%) | 243 of 301 (81%) |

Attachments are counted by the Personality's name, so two copies of one Personality count as one unit.

In short: the rules spread attachments as intended, but hardly changed how many Personalities were in play, and Highlander did not clearly win more or less. Today's Hard already overloaded a unit in only 2% of its attachments here, against 17% for the older bots in the recorded games, so there was little left to gain. The run cannot say which of the three rules did what, and block 12115 is used: the next fresh block is 12116.

Mendon turned the three rules on for Hard on 2027-01-01 (#1856), for the spread he asked for and not for strength. Why the bot has few Personalities in play is the next question, on the same issue.
