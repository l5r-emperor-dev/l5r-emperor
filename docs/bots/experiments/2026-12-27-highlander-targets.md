# Highlander: which Province to attack (#1698)

## What was asked

Mendon, 2026-12-27:

> does highlander take into account what is face up in the province when attacking? If not, I suspect that the cavalry rule is a precursor to the value provided of strategically attacking provinces based on their relative value to the position of the opponent.

> 1. There should be a fair number of examples of this because I had 2 unicorn decks and a couple of cavalry personalities in other decks that I used to assign. I am sure that I even used infantry as a feint, on occasion in order to free up the higher value province for attack by a cavalry personality.
> 2. Agreed, attacks should be motivated by highest value targets. Infantry decks will do well to attack more valuable provinces during the infantry maneuvers segment. But, cavalry especially benefits from this because they can see where defenders go. It's usually better to avoid defenders, though in high confidence scenarios, defenders are an excellent target because it diminishes counterattack capabilities while (potentially) still destroying a province. Definitely worth conducting an assessment of how I play using cavalry and when I assign against infantry defenders despite there being undefended provinces that I could destroy. Target weight AND probability of victory against infantry defenders and also probability of destroying both defenders and the province should be evaluated.

Highlander did not: it aimed at the lowest Strength, the lowest index on a tie, and scored every destroyed Province alike.

## His games

The diagnosis games only (`--filter attack-targets`; the held-out fifth is not read): 338 attacks, 69 with Cavalry able to attack, 59 of which reached a Cavalry step. 333 of the 338 attacks are from games he won, so these show how he attacks, not whether a choice was better than its alternative.

**Target.** Attacks where some, not all, standing Provinces showed a face-up Personality, and he left at least one Province alone:

| | Attacks | He attacked a Personality's Province | A random choice of as many Provinces |
| --- | --- | --- | --- |
| all | 106 | 94 | 47.3 |
| no Cavalry available | 82 | 79 | 36.0 |
| Cavalry available | 24 | 15 | 11.3 |

With no Personality showing, a face-down card against a Holding: 8 of 11, random 7.8, so nothing is shown there.

**Cavalry and defenders.** In 27 Cavalry steps there were defenders placed and also an undefended Province his Cavalry could destroy. He avoided the defenders in 15 and attacked them in 12.

- Where all his Cavalry could beat a defending group and its Province's Strength together, he attacked defenders in 7 of 10; otherwise in 5 of 17 (p = 0.057, so suggestive only).
- In the 10 of those steps where he went only to defenders, 23 of 27 defenders were destroyed, the Province fell in 5, and 1 of 24 riders was lost.
- In the 17 steps where he went only to undefended Provinces with defenders elsewhere, a Province fell in 15 and no rider was lost. (Two of these had no open Province by the Force count above.)

**Feints.** Infantry was sent before a Cavalry step in 14 attacks. In none did defenders go to the infantry's Province and the Cavalry then go only to another, undefended one. The usual form is to send no infantry at all (45 of 338) and wait. A feint may be in the held-out games or have drawn no defender; nothing here can fit a rule for it.

**His own face-up cards.** Near even odds (50% to 120% of the defenders' Force) he attacked 20 of 71 times with two or more Personalities showing in his own Provinces and 11 of 29 with fewer (p = 0.35). The records do not show the effect he describes (T10, T13); the rule for it is therefore separate.

## Rules, off until measured

- `hlAim`: a destroyed Province also counts for its card. A face-up Personality is worth its cost and Force (half if they cannot pay for it, half again more when they have fewer Personalities), a face-down card 4, a Holding 2 or 5; half of that is added to the Province's 12. Ties on Strength go to the better card, and attacks on the Province with the best card are searched too. The chance of beating the defenders, and of taking both, comes from playing each attack out; units lost on both sides already count.
- `hlRow`: own Personalities lost in its attack count for less, as far as affordable face-up ones replace them.

The weights are judgment, not fitted.

## Agreement with him, before the arena

Asked at his own recorded steps (the same games the rules were read from, so this is a check that they do what was meant, not a test on new games):

| Rules added | Infantry step: exactly his Provinces | Attacked a Personality's Province, of the attacks it made with some but not all showing one | Cavalry step: exactly his Provinces |
| --- | --- | --- | --- |
| none | 13 of 90 | 37 of 82 | 10 of 47 |
| `hlWhy,hlCav` | 12 of 90 | 35 of 78 | 16 of 47 |
| `hlWhy,hlCav,hlAim` | 37 of 90 | 66 of 81 | 20 of 47 |
| `hlWhy,hlCav,hlAim,hlRow` | 37 of 90 | 66 of 81 | 19 of 47 |

With defenders placed and a Province undefended, `hlAim` goes with him on attacking or avoiding the defenders in 17 of 29 Cavalry steps, `hlWhy,hlCav` in 16: the choice between them is hardly improved.

Decision tests: 22 of 49 both with `hlWhy,hlCav` and with all four rules. `hlAim` gains T13 (the Province with the face-up Personality); `hlRow` loses T21 (it attacks from a position he calls lost). At T30 the test passes, but the attack moves from his Province to another one.

## Arena, planned before the run

Block 12111, one seed, 684 games an arm, against `hard`, Release build, four arms together with 2 workers each and a 25-minute cutoff:

| Arm | Rules added to Highlander |
| --- | --- |
| `f-base` | none |
| `f-aim` | `hlAim` |
| `f-cav` | `hlWhy,hlCav,hlAim` |
| `f-row` | `hlWhy,hlCav,hlAim,hlRow` |

Each arm is paired with `f-base` on the same games; stronger at p below 0.05 two-sided, undecided games reported, no extension. `f-cav` against `f-aim` asks whether holding the Cavalry back pays once targets have a value (it also carries `hlWhy`, which showed nothing alone on block 12110). `f-row` against `f-cav` asks about `hlRow`.

## Arena result, 2026-12-28

Block 12111 against `hard`, 684 games an arm, 90,078 s for the four together. No error other than the 25-minute cutoff; games with a refused command: 10, 11, 18 and 15 in the order below.

| Arm | Won | Lost | Undecided | Win rate, decided | Against `f-base` on the games both decided | p two-sided |
| --- | --- | --- | --- | --- | --- | --- |
| `f-base` | 403 | 267 | 14 | 60.1% | | |
| `f-aim` | 393 | 279 | 12 | 58.5% | +30 / -41 | 0.24 |
| `f-cav` | 403 | 270 | 11 | 59.9% | +56 / -59 | 0.85 |
| `f-row` | 396 | 276 | 12 | 58.9% | +56 / -66 | 0.42 |

No arm is shown to be stronger or weaker. The two questions set before the run:

- `f-cav` against `f-aim`: +44 / -36, p = 0.43. The direction is the one Mendon expected (holding the Cavalry back does better once targets have a value), but it is within chance.
- `f-row` against `f-cav`: +5 / -11, p = 0.21. Nothing in favour of `hlRow`, and it loses T21.

One block cannot see a small effect: with about 115 games that differ, a net of 21 games (3 points) either way is within chance. All rules stay off here; which go on is Mendon's decision.
