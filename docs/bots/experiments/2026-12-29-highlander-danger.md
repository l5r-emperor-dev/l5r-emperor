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

- `hlDangerAim` (with `hlAim`): a face-up card in a Province is worth its danger, scaled so that the average Personality keeps its earlier worth.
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

Provinces (as in #1698, his own steps): exactly his at the Infantry step 38 of 96 with `hlWhy,hlCav,hlAim` and 39 with the danger rules added; at the Cavalry step 24 and 21 of 53. No better than cost and Force there.

@@D@@

## Arena, planned before the run

Mendon asked for the shortest reliable test. Block 12112, one seed, 684 games an arm against `hard`, Release build, two arms together with 4 workers each and a 25-minute cutoff, games in a fixed mixed order (`L5R_TOURN_SHUFFLE=1`):

| Arm | Rules added to Highlander |
| --- | --- |
| `g-base` | none |
| `g-danger` | `hlWhy,hlCav,hlAim,hlDangerAim,hlDanger` |

Looks after one third, two thirds and all of the games (`tools/bots/interim.py`), each on the first games of the order once both arms have finished them:

- **clear result** at any look: p below 0.0221 two-sided on the games whose winner changed (Pocock, three looks, 5% overall);
- **no difference to be shown**, from the second look: the chance of a clear result at the end, if the trend continued, is below 10%.

Simulated with 115 changed games in 684: with no true difference it wrongly names one in 3% of runs and plays 2.2 thirds on average; a true net of 46 games (about 7 points) is found in 98% of runs, 35 games in 82%, 23 games (about 3 points) in 44%. The run cannot say which of the five rules did it; the parts are run apart only if the whole is worth explaining. Adoption is Mendon's decision.
