# Highlander diagnosis: how Hard loses to Mendon (issue #1556)

Stage 2 of `docs/bots/HIGHLANDER_BRIEF.md`. This is a diagnosis, not a plan: nothing here commits Highlander to an architecture. The next step is an interview with Mendon on the patterns below, with screenshots of the positions cited.

## What was run

- **Games:** the 124 diagnosis-set games of the 158 labelled Hard (`docs/bots/highlander/holdout.json`). The 34 held-out games were not extracted or read.
  - The bot lost 118 and won 6.
  - All six bot wins are in the diagnosis set by the split's rule.
- **Extraction:** `--filter highlander-extract` (`tests/L5R.AI.Tests/HighlanderPositions.cs`) on main at 54388a218 plus this branch, 3 games at a time, 29 minutes.
  - At each of the 23,871 decisions, it asked today's Hard what it would do. That is `BotContext.Hard()` with a sampler for the deciding seat, as `Main.ChooseHard` plays it.
  - Hard searched 5,032 times; 25 searches ran past the 10-second limit.
  - Every game replayed to its recorded final state, counting the 7 games the index records as re-verified after #1449.
- **Analysis:** `python3 tools/bots/highlander/diagnose.py artifacts/bots/highlander/positions`.
  - The bot's standing is the ValueModel win chance from its own view, which uses public facts and its own hand size only.
  - A game's turning point is the turn with the largest step down. It is "clear" when that step is at least 0.20 and at least 35% of the bot's fall from its best standing.
  - Otherwise the game is gradual. The analysis then names the turn after which the bot never again reached 0.35, and what happened in that turn.
  - Each battle's paper odds are the unbowed Force of each army at the battlefield when the battle starts, before any Battle action.

## Today's Hard is the bot in these games

At the bot's own decisions with a real choice, today's Hard repeats the recorded move **98.6% of the time** (9,572 of 9,712). The differences are mainly the attack assignment (90%) and the attack declaration (93%), the decisions `lkStand` and `cavopen` changed on 2026-11-24. So the weaknesses below are current, not artefacts of an older bot.

## The ranked loss patterns

Each pattern is ranked by the lost games whose turning point it was, clear or gradual (118 games). Position references are `<replay date-time> T<turn> [<command index>]`, the bot's decision at that turn.

### 1. Out-recruited: Mendon's army grows faster (30 games)

The decisive swing comes on Mendon's turn, with no battle in it. In 27 of these 30 turns, he added Personalities and the bot's standing fell.

The bot is ahead on Gold and behind on bodies:

| Turn | Bot Gold production | Mendon's Gold production | Bot Personalities | Mendon's Personalities |
| --- | --- | --- | --- | --- |
| 5 | 16.2 | 13.7 | 0.6 | 1.6 |
| 8 | 20.5 | 18.7 | 1.9 | 3.3 |
| 10 | 22.7 | 22.7 | 2.8 | 4.6 |
| 12 | 25.2 | 26.3 | 3.5 | 5.8 |

Hard prefers Holdings where Mendon recruits. In Mendon's seat, where he bought a Personality, today's Hard would have bought a Holding 282 times; the reverse happened 88 times.

Part of the gap is units lost (patterns 2 and 5): the bot loses 4.25 units a game to Mendon's 1.22.

References:
- 20261124-131438 T10 [84] `purchase Traveling Peddler`
- 20261129-120018 T7 [66]
- 20261117-121926 T13 [223]

### 2. Hopeless defences: defenders thrown into a lost battle (27 games)

The bot defends from behind on paper, and the defenders die. In 96 battles across 61 games, it lost both the defenders and the Province. Only 41 of those were at its last Province, where a stand is defensible.

Over every battle with any Force:

| Battle | Bot won | Bot lost |
| --- | --- | --- |
| Bot defends, Mendon ahead on paper | 4 | 134 |
| Bot defends, bot ahead or level | 21 | 19 |

Each defender lost also gives Mendon 2 Honor from battle resolution, so these defences feed pattern 4.

References:
- 20261124-111309 T6 [49] `assignDefense Doji Genshin>1`
- 20261128-092607 T8 [109] `assignDefense Kitsu Kouki>0`
- 20261129-122142 T6 [72] `assignDefense Asahina Nanae>3`
- 20261119-201928 T12 [178]

### 3. Nothing to defend with (19 games)

A Province falls with no unit able to defend it: no Personality in play, or all bowed. Of the battles at the bot's Provinces, 273 met no defending Force.

This is pattern 1 seen at the moment it costs a Province. References:
- 20261124-122839 T5 [32]
- 20261129-155554 T5 [28]
- 20261129-163147 T8 [95]

### 4. The Honor race (10 games; 28 lost by Honor victory, 5 by the bot's own dishonor)

- **Who wins this way:** 11 of the 28 Honor victories were Mendon's Kyuden Otomo and 7 were Plains of the Maiden.
- **The bot's own dishonor:** 5 games were lost at -20 Honor, each with a different bot Stronghold. Their causes were not examined.
- **The model's blind spot:** the ValueModel under-reads a lead in Honor. For example, in 20261117-121926 the bot stood at 0.87 on turn 11 and lost by Honor on turn 14.

References:
- 20261203-094850-297 T12 [175]
- 20261203-122057-375 T10 [127]
- 20261203-140958-050 T11 [135]

### 5. Units destroyed while defending, no Province lost (10 games)

The defence holds, but the units die to Mendon's Battle actions, Ranged and Melee attacks, and destroy effects. See the card table below.

References:
- 20261129-125752 T7 [68]
- 20261201-112757 T9 [99]
- 20261201-125603 T9 [98]

### 6. The bot's own attacks lose (11 games)

- **Ahead on paper but beaten by Battle actions:** 8 games.
- **Behind on paper:** 3 games.

Over every battle the bot attacked with defenders present:

| Paper odds | Bot won | Bot lost |
| --- | --- | --- |
| Ahead on paper | 40 | 49 |
| Behind or level | 6 | 69 |

The defender assigns after the attacker, so Mendon concentrates where the bot is thin; and in the attacks the bot loses he plays more Battle actions (2.2 a battle) than in those it wins (1.0). Late in the game Mendon holds 5 to 6 cards to the bot's 3 to 4.

References:
- 20261129-162626 T5 [48]
- 20261201-102402 T5 [53]
- 20261130-135218 T11 [121]
- 20261210-142153-348 T9 [113]

### 7. Passive: declining to attack (7 games)

- **How often it attacks:** in 25% of its turns, and in 33 of the 118 lost games it never attacked at all.
- **When it declines:** it has 2.6 unbowed Force on average against Mendon's 5.9 at home.
- **When Mendon declares:** he has 18.4 unbowed Force against the bot's 5.2.

So this is mostly pattern 1 again: the bot has nothing to attack with. Mendon also declines when he is weak (17% of his declines are with more unbowed Force than the bot's, against 10% of the bot's).

References:
- 20261202-100442-335 T4 [33]
- 20261204-220550-350 T4 [28]
- 20261206-165146-761 T6 [46]

### Smaller

**Defence ahead on paper, lost to Battle actions** (4 games):
- 20261201-193516-344 T7 [60]
- 20261204-083001-727 T7 [78]
- 20261209-115952-462 T9 [108]

## What Conan did well in its six wins

| Game | Mendon | Bot | Result |
| --- | --- | --- | --- |
| 20261129-164302 | Temple of Death | Plains of the Maiden | Honor, turn 11 |
| 20261202-124446-576 | Pillars of Virtue | Monastery of New Thought | Military, turn 16 |
| 20261205-095612-147 | Monastery of New Thought | Plains of the Maiden | Honor, turn 14 |
| 20261210-142823-996 | Shinden Asahina | Halls of Memory | Military, turn 9 |
| 20261212-145104-945 | Library of Rebirth | Monastery of New Thought | Military, turn 14 |
| 20261214-145659-003 | Towers of the Yogo | Shamate Keep | Military, turn 13 |

- **It pressed.** It attacked in 22 of its 38 turns (58%, against 25% in its losses) and took 20 Provinces while losing 2.
- **It traded well.** It lost 12 units to Mendon's 23. Its decisive attacks won through Mendon's Battle actions, for example 24 Force against 14 with Mendon playing 5 actions (20261129-164302 T7).
- **It closed with Honor** when its deck supports it: both Plains of the Maiden wins were Honor victories.

What Highlander must keep is the sustained attack once it has the army.

## Where Hard and Mendon disagree

Today's Hard in Mendon's seat picks his move at **42.8%** of his decisions with a real choice (4,441 of 10,371; passing this battle and passing every remaining battle counted as one decision). This excludes the held-out fifth.

| Mendon's decision | Agreement |
| --- | --- |
| Declare an attack or not | 90.6% |
| Proclaim | 95.6% |
| End the Dynasty Phase | 91.7% |
| Choose the battle | 78.2% |
| Purchases | 51.8% |
| Defence assignment | 39.3% |
| Passing in battle | 36.1% |
| Card abilities | 24.7% |
| Attack assignment | 18.3% |
| Equip | 16.4% |
| Hand discard | 10.9% |
| Focus | 8.5% |

So the two agree on *whether* to attack and differ on *what to send, what to buy and which card to play*. A low figure for card abilities includes many equivalent choices (the same card, a different target of equal value); it is a pointer for the interview, not a score.

## Candidate card rules (proposals only)

Mendon's cards whose abilities most often destroyed or sent home the bot's units, across the 124 games:

| Card | Destroyed | Sent home | Games |
| --- | --- | --- | --- |
| Dismissing the Cur | 11 | 13 | 9 |
| Breath of the Heavens | 10 | 0 | 9 |
| Unparalleled Sword | 10 | 0 | 6 |
| Murderous Thieves | 7 | 0 | 4 |
| A Paragon's Strength | 4 | 1 | 5 |
| Relentless Conviction | 4 | 0 | 4 |
| The Earth's Hunger | 4 | 0 | 4 |
| Deadly Discipline | 4 | 0 | 3 |
| Fury of a Mob | 4 | 0 | 4 |

Full list: `artifacts/bots/highlander/diagnosis/damage.json`. Every proposal is for a class of cards, read from rules text, and acts once a card of the class has been seen (inside the search the sampler already deals it):

- **CR-1, Ranged and Melee attacks** (Breath of the Heavens, Unparalleled Sword, Murderous Thieves, Moto Ming-Gwok, Akodo Dairuko, Hiruma Sniper, Strategic Strike).
  - **The threat:** a Personality without Followers, whose Force is at or below a seen attack's strength, is a destroyed unit at that battlefield.
  - **The rule:** count it as lost when committing it, and prefer attaching a Follower first.
- **CR-2, "destroy a card without attachments" and "lower Force"** (The Earth's Hunger, Deadly Discipline, A Stain Cleansed, Hida Kaiji).
  - **The rule:** value any attachment as protection, and do not commit a lone unattached unit where one has been seen.
- **CR-3, send home by Personal Honor** (Dismissing the Cur, the most damaging card in the corpus; A Paragon's Strength).
  - **The threat:** an enemy Courtier or Paragon in play threatens every unit with equal or lower Personal Honor, and Dismissing the Cur also destroys a unit without attachments.
  - **The rule:** count that as a send-home in the battle estimate.
- **CR-4, destroy a dishonorable Personality** (Relentless Conviction). A dishonorable Personality committed to a battle where one has been seen is a likely loss.
- **CR-5, more units than the enemy army** (Fury of a Mob). Keep the unit count level where it has been seen.

Mendon named Clan Champions as an example. None ranks in this corpus; they enter the registry when they are seen doing damage.

## Games with no clear turning point (for review with Mendon)

41 games: 39 the bot lost and 2 it won. Each is a slide over several turns. The turn named is where the bot's standing last fell below 0.35 (or, in its wins, where Mendon's did).

Full list with curves: `artifacts/bots/highlander/diagnosis/casebook.md`, section "no clear turning point". The games:

| Game | Mendon | Bot | Winner | Where the slide passed the line |
| --- | --- | --- | --- | --- |
| 20261117-121926 | Kyuden Otomo | Steel Soul Dojo | Mendon, honor T15 | T13: development: no battle decided it |
| 20261129-120018 | The Temple of Death | Yasuki Palaces | Mendon, military T13 | T7: development: no battle decided it |
| 20261129-155554 | The Temple of Death | Steel Soul Dojo | Mendon, military T13 | T5: Province taken undefended: nothing able to defend |
| 20261129-203825 | The Temple of Death | The Towers of the Yogo | Mendon, military T11 | T5: development: no battle decided it |
| 20261129-232249 | Yasuki Palaces | Library of Rebirth | Mendon, dishonor defeat T17 | T6: development: no battle decided it |
| 20261130-234345 | Yasuki Palaces | Plains of the Maiden | Mendon, dishonor defeat T23 | T12: development: no battle decided it |
| 20261201-102402 | Plains of the Maiden | Eternal Victory Dojo | Mendon, honor T12 | T5: own attack ahead on paper, lost to Battle actions |
| 20261201-133023 | Halls of Memory | Yasuki Palaces | Mendon, military T13 | T5: defence outnumbered on paper |
| 20261202-100442-335 | Shinden Asahina | The Temple of Death | Mendon, honor T11 | T4: development: declined to attack |
| 20261202-141242-734 | Pillars of Virtue | Shinden Asahina | Mendon, military T10 | T6: Province taken undefended: nothing able to defend |
| 20261203-233909-980 | Shamate Keep | Shinden Asahina | Mendon, military T9 | T5: Province taken undefended: nothing able to defend |
| 20261204-081033-496 | Shamate Keep | Shinden Asahina | Mendon, military T9 | T5: Province taken undefended: nothing able to defend |
| 20261204-114153-413 | Shamate Keep | The Temple of Death | Mendon, military T9 | T5: Province taken undefended: nothing able to defend |
| 20261204-150604-300 | Monastery of New Thought | Shinden Asahina | Mendon, military T12 | T6: Province taken undefended: nothing able to defend |
| 20261204-215408-208 | Monastery of New Thought | Kyuden Otomo | Mendon, military T10 | T4: development: no battle decided it |
| 20261204-220550-350 | Monastery of New Thought | Yasuki Palaces | Mendon, military T13 | T4: development: declined to attack |
| 20261205-084713-011 | Monastery of New Thought | Yasuki Palaces | Mendon, military T9 | T3: development: no battle decided it |
| 20261205-091503-597 | Monastery of New Thought | Steel Soul Dojo | Mendon, military T15 | T13: development: no battle decided it |
| 20261205-100528-117 | Monastery of New Thought | The Temple of Death | Mendon, military T9 | T3: development: no battle decided it |
| 20261206-165146-761 | The Aerie | Pillars of Virtue | Mendon, military T11 | T6: development: declined to attack |
| 20261206-174344-167 | The Aerie | Pillars of Virtue | Mendon, military T11 | T4: development: declined to attack |
| 20261206-181003-298 | The Aerie | Yasuki Palaces | Mendon, military T15 | T3: development: no battle decided it |
| 20261207-100259-615 | The Aerie | Shinden Asahina | Mendon, military T13 | T5: Province taken undefended: nothing able to defend |
| 20261207-103532-282 | The Aerie | Library of Rebirth | Mendon, military T12 | T5: development: declined to attack |
| 20261208-185754-408 | Kyuden Kitsune | Koshin Keep | Mendon, military T11 | T3: development: no battle decided it |
| 20261208-203728-536 | Kyuden Kitsune | Shinden Asahina | Mendon, military T10 | T5: development: no battle decided it |
| 20261209-105059-066 | The Towers of the Yogo | Library of Rebirth | Mendon, military T12 | T5: development: declined to attack |
| 20261209-163739-292 | Shamate Keep | The Temple of Death | Mendon, military T9 | T5: Province taken undefended: nothing able to defend |
| 20261209-165136-082 | Steel Soul Dojo | The Temple of Death | Mendon, military T12 | T6: development: no battle decided it |
| 20261210-095729-210 | Steel Soul Dojo | Yasuki Palaces | Mendon, military T10 | T6: defence outnumbered on paper |
| 20261210-142823-996 | Shinden Asahina | Halls of Memory | bot, military T9 | T5: Province taken undefended: nothing able to defend |
| 20261211-100310-195 | Eternal Victory Dojo | Kyuden Otomo | Mendon, military T7 | T3: Province taken undefended: nothing able to defend |
| 20261211-103139-366 | Halls of Memory | Pillars of Virtue | Mendon, military T9 | T5: Province taken undefended: nothing able to defend |
| 20261211-103838-174 | Halls of Memory | Monastery of New Thought | Mendon, military T9 | T5: Province taken undefended: nothing able to defend |
| 20261211-104524-037 | Halls of Memory | Eternal Victory Dojo | Mendon, military T9 | T3: Province taken undefended: nothing able to defend |
| 20261212-145104-945 | Library of Rebirth | Monastery of New Thought | bot, military T14 | T6: development: no battle decided it |
| 20261212-233444-934 | The Towers of the Yogo | Monastery of New Thought | Mendon, military T18 | T11: own attack behind on paper |
| 20261213-081906-881 | Eternal Victory Dojo | Pillars of Virtue | Mendon, military T7 | T3: Province taken undefended: nothing able to defend |
| 20261213-214933-852 | Halls of Memory | Pillars of Virtue | Mendon, military T11 | T3: development: no battle decided it |
| 20261214-161335-768 | Kyuden Kitsune | Shamate Keep | Mendon, military T12 | T6: development: no battle decided it |
| 20261214-165219-619 | Kyuden Kitsune | Koshin Keep | Mendon, military T15 | T3: Province taken undefended: nothing able to defend |

## The replay benchmark

Measured with `python3 tools/bots/highlander/benchmark.py --measure artifacts/bots/highlander/positions`: a logistic heuristic over the 23 card-agnostic ValueModel features of Mendon's view, fitted on his diagnosis-set games. "Across decks" scores each Stronghold after fitting on his other Strongholds; "within decks" scores each game after fitting on every other game, its own Stronghold's included.

| Decision | Decisions | Majority | Across decks | Within decks | Gap |
| --- | --- | --- | --- | --- | --- |
| Declare an attack or not | 770 | 55.8% | 84.4% | 86.4% | 1.9 points |
| Buy a Personality or a Holding | 1,802 | 52.8% | 60.0% | 60.8% | 0.8 points |
| Assign defenders or none | 163 | 99.4% | (he almost always defends when asked) | | |

The across-deck score for the attack decision as training games are added: 10 games 82.2%, 20 82.6%, 40 83.0%, 60 83.4%, 80 84.7%, 100 85.1%, all 124 84.4%.

**The answer, as measured:**
- **Decisions about the position, like whether to attack, are not deck-specific in his play.** The heuristic loses 2 points on a Stronghold it never saw, and stops improving at about 80 games. For these, the 124 games across 16 Strongholds are already enough.
- **Decisions about which card to buy or play cannot be measured this way.** Position features predict his purchases barely better than a coin, because the choice depends on the cards on offer. Until card-aware features measure it, the interview's estimate stands for card-level heuristics: about 300 games across about 30 Strongholds, with 8 to 10 games each.

`benchmark.json` records this target, and the `upload-replays` skill reports the corpus against it at every upload.

## What could not be determined

- **Whether another move would have won.** The diagnosis finds where the bot lost and what it did there, not that a different move would have saved the game. Each turning point is a candidate for the interview and for counterfactual playouts, not a proven mistake.
- **The ValueModel is crude.** It was fitted on Contender games, where it predicts the winner in 65.8% of positions, and it under-reads Honor. The gradual games may have clear turning points that a better evaluation would find.
- **Bowing is not an engine event,** so Battle actions that bow units are not counted in the card table, only those that destroy or send home.
- **The 5 dishonor losses** were not examined.
- **The held-out 34 games** were not extracted. The agreement rate on them is for later.
