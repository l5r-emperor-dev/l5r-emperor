# Highlander: weight fit and fork test from Mendon's games

Issue #1577. Mendon, 2026-12-17, on fitting a few score weights to his decisions, testing changes from his positions, and ranking where Hard departs from his play: "Let's do it."
All runs use the diagnosis set (124 games; the held-out fifth is not opened).

## The instruments

- `--filter highlander-fit` (`L5R_HL_FIT=1`): at each of his Battle actions with a real choice, every move the bot compares, and his move, is played out to the end of the attack on
  four shared redealt samples. The end of each playout is recorded as the terms of the search's score (`Material`). A conditional-logit fit finds the weights under which his move is
  likeliest, checked by five-fold cross-validation over games. Extracting the playouts took 2 h 41 min on one core; a refit takes under a second.
- `--filter highlander-fork` (`L5R_HL_FORK=a;b`): two arms are walked through his games, each deciding his seat. Where they differ, each move is played to the end of the game on paired
  redealt samples, with the Contender on both seats afterwards. `mendon` as an arm is his recorded move, so `hard;mendon` prices each of Hard's departures from his play.
- `TrainingOpponent.Moves` and `TrainingOpponent.PlayOutAttack` expose the search's candidates and playout for these tools; the playout is split into `PlayOn`, with no change in play.

## Weight fit (1,843 decisions, 9.3 moves each)

| Term, on Material's scale (a unit's Gold Cost plus Force = 1) | Hard | Fitted |
| --- | --- | --- |
| A card in hand | 1.5 | 16.1 |
| A Province | 12 | 42.1 |
| A point of Honor | 1.5 | 2.5 |

- With each side's terms fitted separately: his own card 34.5 against the opponent's 12.6; the opponent's Honor 8.0 against his own 3.4; the opponent's units 2.5 against his own 1.
- A shape in which the last cards count more (`hlHand`'s) gets a negative weight: no support.
- The fitted weights explain his choices better than Hard's: log-likelihood -1.649 a decision cross-validated, against -1.799 for Hard's ratios at their best scale and -1.815 for chance.
  But they rank his exact move first no more often: 45.5% cross-validated, against 45.6% for Hard's weights.

## Screens of the fitted weights (`highlander` plus `lkP=42, lkH=2.5, lkC=16`, against `highlander`)

- **Agreement:** same move 41.4% against 41.3%; passes when ahead on paper 52.7% against 47.7% (Mendon 51.6%).
- **Fork test:** the two differ at 424 positions. From those, the fitted arm wins 64.7% against 66.7%: 198 samples won only by it against 269 won only by `highlander`
  (p = 0.001 over samples; 71 positions against 92, p = 0.12). The loss is largest at the choice of defenders (42.2% against 52.7%), where the fit never looked.

The fitted weights are not taken to the arena. Valuing a card more makes the bot pass more, as Mendon does, but with the Contender playing on, the cards kept are not worth what they cost.

## Where Hard departs from Mendon (`hard;mendon`, 5,747 positions, 4 samples each, 3 h 54 min)

- Over all positions, his move wins 72.9% against Hard's 72.2% (-0.6 points; 623 positions against 550, p = 0.035). A single move rarely changes the result once the Contender plays on.
- Ranked by samples won only by his move minus those won only by Hard's:

| Phase | Hard | Mendon | Positions | Won only by Hard / by Mendon | Net |
| --- | --- | --- | --- | --- | --- |
| Dynasty | purchase | a different purchase | 757 | 112 / 157 (p = 0.007) | 45 |
| Action | Border Keep (first ability) | pass | 47 | 21 / 35 | 14 |
| Battle | the Imperial Favor | pass | 29 | 2 / 15 (p = 0.002) | 13 |
| Action | Traveling Peddler (draw) | pass | 28 | 5 / 15 | 10 |
| Action | Kitsune Forest (Honor) | pass | 25 | 5 / 15 | 10 |
| Action | equip | a different equip | 133 | 14 / 23 | 9 |
| Action | equip | pass | 104 | 28 / 35 | 7 |
| Defence | assignment | a different assignment | 91 | 24 / 30 | 6 |

**Purchases are the largest single cost**, as the diagnosis found (282 against 88). After them come Action-phase abilities Hard uses where he passes, and the Favor spent in battle.

## Next

Purchases (the architecture brief's stage 3) are the next target. Each change is screened with the fork test on the 757 differing purchases before an arena block.
