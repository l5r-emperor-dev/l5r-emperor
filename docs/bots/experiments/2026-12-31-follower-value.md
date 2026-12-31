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

`rule-fallback-check`, the three rules together, 10 side by side, 43 turns reached: **READY**. The rules change about 9.5 decisions a game and no sampled game would be played as without them. 8 of 41 changes were hidden by the cut-off (20%, range 5% to 32%), 1 was false. Thinking a game: 12.5 minutes with the rules, 13.0 without; searches cut off: 39 against 47. Because the range crosses 20%, the check is run once more with another seed before the arena.

## Arena, planned before the run

Block 12114, one seed, Highlander with and without `hlSpread,hlMore,hlFavor` against `hard` (Conan), Release build of the newest main, two arms together with 4 workers each, a 25-minute cutoff and the fixed mixed order (`L5R_TOURN_SHUFFLE=1`). The decks are Mendon's own local decks as they are at the start, not the built-in pool, because his complaint is about them; ten cyclic offsets keep it near the usual 684 games an arm. Looks and stopping rule as on block 12113 (`tools/bots/interim.py`, p below 0.0221). Read beside the wins: Personalities in play at turns 3 to 6, and attachments on a unit that already has three.

It cannot say which of the three rules did it. Adoption is Mendon's decision.
