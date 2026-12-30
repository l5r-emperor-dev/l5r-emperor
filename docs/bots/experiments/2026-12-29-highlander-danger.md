# Highlander: how dangerous an opposing card is to its own deck (#1740)

## What was asked

Mendon, 2026-12-29:

> There isn't a "how dangerous is that personality/holding" for me assessment. If a personality in a province says "bow all attachments" and the deck is heavy on attachments, that personality should be high priority. similarly, an ability that "target a personality, bow them" against a deck without a lot of ability to straighten personalities is a big threat. A deck with few attachments doesn't care about the "bow all attachments" ability on the personality. Is there a way to build context for the bot to value opposing personalities as threats and then apply that to province targeting (I think we already do this with battle actions, perhaps we can evaluate using that here). also, if an action would bow/destroy/target a personality during the action phase, similar evaluations should be performed.

> Build this deck aware danger score for highlander.

Before this, a Province's card was worth its cost and Force (`hlAim`), and an enemy target was chosen by Force, attachments or a flat count of its abilities: the bot's own deck was never asked.

## What was built, off until measured

- `DeckProfile`: attachments, Followers and cards that straighten per 40 cards, the Force and Chi of its Personalities, and the route to victory. It is read once a match from the bot's own cards (their number, never their order), so the practice client needs no change.
- `Danger` (`TrainingOpponent.Danger.cs`): a card's Force, plus each timed ability's strength (destroy 6, bow 5, send home 4, and so on, read from its text by `EffectDescriptors`) times this deck's exposure to it. Half the exposure is the decklist, half what the bot has in play. No card is named.

| Ability | More when the bot's deck has | Less when it has |
| --- | --- | --- |
| hits attachments or Followers | many of them | few or none |
| bows a Personality | few cards that straighten | many |
| limited by Force or Chi, or a duel | Personalities inside the limit | Personalities beyond it |
| takes Honor or dishonors | an Honor route, or 5 Honor or less | neither |
| removes a unit | one unit that is most of its army | an even army |

- `hlDangerAim` (with `hlAim`): a face-up Personality in a Province is worth 4 for the defender it is, plus its Force and danger; the catalogue's average stays 10. A Holding is worth 2 plus its danger, 8 at most; what only helps its owner's units or Gold counts a quarter.
- `hlUnseen` (with `hlAim`): a face-down card is worth the chance that it is a Personality times what this opponent's Personalities are worth, about 6. Mendon, the same day:

  > Personalities are almost always better. In rare circumstances, a holding that is very useful is worth hitting (Slanderer, Oracle of the Void) but, usually, denying the opponent more defenders is much more valuable. So much more valuable that attacking a face down province instead of a face up holding is preferable if incremental personalities would benefit the opponent. I wouldn't be upset if the bot used a probability rating based on dynasty cards seen and inferred to choose face down province cards based on the likelihood of them containing a personality.

  The chance uses public facts only: the deck's size at the start and now, the cards seen, and that the 17 different decks of the pool hold 42% to 70% Personalities (mean 51%).
- `hlDanger`: an action that bows, destroys or sends home takes the most dangerous enemy card on offer, in the Action phase and in battle. A bow no longer goes to the unit with the most attachments as such: what is attached counts by its own danger. A Force penalty keeps its order, because it stops no ability.
- **Attacks**, corrected by Mendon the same day:

  > we should correct the override for most attachments and aiming attacks. Especially aiming attacks should always require that the target can be killed by the attack. If it is then modified by the most dangerous, that's a great modification to make because the most attachments doesn't always present the biggest threat. But, throwing a way an attack at a big threat is a bad idea if it doesn't destroy the threat.

  Under `hlDanger` an Attack is aimed only at a card it destroys, by the engine's own prediction (`AttackCueView`: every bonus and defence that applies now; an augment not yet played does not count), and at the most dangerous of those. An Attack priced by the Gold paid pays the least that does it. When nothing would be destroyed, or there is no enemy card to aim at, the Attack is not made, whatever else the action does: he said "always", and at Q11 he passed rather than play one from hand into an undefended battle.

The strengths and exposures are judgment, not fitted.

**Cannot be read:** 64 of 851 Personalities and 15 of 154 Holdings have a timed ability whose text `EffectDescriptors` cannot classify; it counts as a middling 2. `--filter danger-report` lists them. Traits (untimed text) do not count at all.

## His targets

`--filter danger-picks`, the diagnosis games only: 430 choices of an enemy card for a bow, a destroy or a send-home with at least two on offer. No search; exactly his card:

| | Choices | Random | Without the rule | With `hlDanger` |
| --- | --- | --- | --- | --- |
| all | 430 | 134 | 234 | 251 |
| Action phase | 113 | 21 | 33 | 43 |
| battle | 317 | 114 | 201 | 208 |
| of all, Attacks | 46 | 18 | 27 | 37 |

The two differ in 62 choices. Most of the Action-phase gain is one ability that bows a Holding, repeated over several turns, so it is weak evidence.

`--filter danger-attacks`, every Attack offered to him in those games (710 offers; in 113 nothing would be destroyed): the bot without the rule would aim 93 at a card that survives, with it none. Nearly all of the 93 are a flaw in the older check, which read an Attack's own cost ("Destroy a Fire token", "Bow this card") as a useful effect; it is left alone outside `hlDanger`, so that `g-base` is today's Highlander.

**Face-down cards** (`--filter danger-unseen`, 838 of his turns, 2,243 face-down cards): 51% were Personalities, and the estimate says 50% to 52% nearly always. Its Brier score is 0.250, the same as saying 51% every time; knowing the opponent's whole decklist would give 0.247. So the cards seen tell almost nothing here, and the rule amounts to "about half a Personality".

**Holdings against face-down cards:** with no Personality showing he attacked only face-down Provinces in 8 of 11 attacks, a random choice 7.1: too few to show a preference. With a Personality and a face-down card standing (102 attacks) he went only to face-down Provinces in 11, a random choice 55.

**Provinces.** Mendon asked that face-down Provinces count as identical: the same face-up cards and as many face-down ones is a match.

| His own steps | Asked | Today's rules | `hlWhy,hlCav,hlAim` | with the danger rules |
| --- | --- | --- | --- | --- |
| Infantry step, by Province number | 96 | 13 | 38 | 40 |
| Infantry step, face-down alike | 96 | 15 | 39 | 41 |
| Cavalry step, by Province number | 53 | 12 | 24 | 22 |
| Cavalry step, face-down alike | 53 | 26 | 39 | 37 |

In 28 of the 53 Cavalry steps every Province was face-down, so there only the number of Provinces can differ. In the other steps where the arm attacked, the danger rules match in 41 of 85 (random 20) and 14 of 23 (random 8.5). They are no better than cost and Force for Provinces, within chance either way. He attacked a Personality's Province in 79 of the 82 Infantry steps with a face-down one beside it; the danger rules in 64.

**The infantry misses.** Mendon asked for them to be read: "It could be that my behavior is actually close to random". Counted with copies of the same card alike, the danger rules first matched 43 of 96. The 53 misses had causes in the bot:

- attacks valued exactly alike went to the first Province of the row. A Prize counts only when a playout razes the Province, so an attack the bot expects to fall short never saw the cards;
- with no shape worth a search, the Contender's own assignment was sent, which ignores the cards;
- `hlWhy` asked for more than a Province's Strength when nobody could defend. With 60% to 100% of it he attacked 12 times in 16 and razed one in 10; below that 4 in 17.

Changed for that: ties go to the better card, the Contender's assignment is re-aimed at the best card among Provinces no stronger (both under `hlAim`), and `hlWhyU` = 60 (`hlWhy`). The recorder now lets the arm plan where he declared, as in play; part of the gain is that.

| Infantry steps, same cards alike | Today's rules | `hlWhy,hlCav,hlAim` | with the danger rules |
| --- | --- | --- | --- |
| same as his, of 96 | 18 | 54 | 58 |
| random choice of as many Provinces | 22.5 | 20 | 21 |
| attacked a Personality's Province with a face-down one beside it (he: 81) | 39 of 91 | 82 of 84 | 80 of 84 |

The Cavalry step stays at 35 of 53 (36 before). Of the 38 infantry misses left, 20 differ in how many Provinces (10 fewer, 10 more), 9 send nobody (4 of them Cavalry waiting for the defence) and 9 aim at another card.

He is random where nothing shows: with four face-down Provinces and one attacked, his choices along the row were 8, 10, 5 and 8. He is not between two different Personalities: the higher cost plus Force in 22 of 31, chance 15.3.

These are the games the changes were read from, so the arena, not this table, is the test. Mendon then asked to "add this to the next set of validations for the bot": the comparison is now a standing check (`tools/bots/highlander/attack_agreement.py`, `docs/bots/README.md`), with `--since` for games the rules were not tuned on, and the fixes are in the `g-danger` arm below.

**Interview decisions** (`--filter highlander-decisions`, final version): 24 of 49, against 22 for `hlWhy,hlCav` and 22 for #1698's rules. Nothing that `hlWhy,hlCav` answered as he did was lost.

## Arena, planned before the run

Mendon asked for the shortest reliable test. Block 12112, one seed, 684 games an arm against `hard`, Release build, two arms together with 4 workers each and a 25-minute cutoff, games in a fixed mixed order (`L5R_TOURN_SHUFFLE=1`):

| Arm | Rules added to Highlander |
| --- | --- |
| `g-base` | none |
| `g-danger` | `hlWhy,hlCav,hlAim,hlDangerAim,hlUnseen,hlDanger` |

Looks after one third, two thirds and all of the games (`tools/bots/interim.py`), each on the first games of the order once both arms have finished them:

- **clear result** at any look: p below 0.0221 two-sided on the games whose winner changed (Pocock, three looks, 5% overall);
- **no difference to be shown**, from the second look: the chance of a clear result at the end, if the trend continued, is below 10%.

Simulated with 115 changed games in 684: with no true difference it wrongly names one in 3% of runs and plays 2.2 thirds on average; a true net of 46 games (about 7 points) is found in 98% of runs, 35 games in 82%, 23 games (about 3 points) in 44%. The run cannot say which of the six rules did it; the parts are run apart only if the whole is worth explaining. Adoption is Mendon's decision.

## Result, 2026-12-30: ahead, not proven

Run 2026-12-29 17:53 to 2026-12-30 07:43, on commit 5bd1fa6f (before main's #1739 and #1741 were merged in). Matchups decided in both arms:

| Look | Matchups | `g-base` won | `g-danger` won | Changed for / against | p |
| --- | --- | --- | --- | --- | --- |
| 1 | 223 | 135 | 145 | 20 / 10 | 0.099 |
| 2 | 445 | 269 | 284 | 43 / 28 | 0.096 |
| 3 | 665 | 396 (59.5%) | 417 (62.7%) | 72 / 51 | 0.071 |

By the rule fixed beforehand (p below 0.0221): **no clear difference**. The estimate is +3.2 points, 95% interval -0.1 to +6.4 without allowing for the looks. A real gain of about 3 points is what this run was expected to miss more often than not (23 net games: 44%); a gain of 7 or more is unlikely.

- Out of 684, 19 matchups had no winner in one arm or both: 14 and 12 games reached the 25-minute cutoff, and one game ended in the same engine exception in both arms (Togashi Rikyou's `rikyou-move` resolved in the Battle phase with no current battlefield; still on main, not fixed here).
- At the end of a game `g-danger` had 2.10 Provinces to the opponent's 1.52 (`g-base` 2.01 to 1.61), and 5.20 Personalities to 4.26 (4.97 to 4.31).
- By deck the change ran from -3 (Phoenix Talons) to +5 (Scottish Lion Deck) wins in about 35; none is more than chance.

After the run main was merged (every bot now keeps to Hunger and barred pairs, applied last), and an Attack that must be resolved is no longer withheld. Attack agreement on the merged code is unchanged: 58 of 96 and 35 of 53. The rules stay off until Mendon decides.

**Decision, 2026-12-30.** Mendon: "turn the new rules on". All six are in `BotContext.HighlanderRules`; `hlRow` (#1698) stays off.
