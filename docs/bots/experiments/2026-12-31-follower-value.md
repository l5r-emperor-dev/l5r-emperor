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

## What was built, off unless named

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
