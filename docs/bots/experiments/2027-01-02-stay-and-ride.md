# Highlander: keep the last Personalities, and press an advantage (#1856)

## What was asked

Mendon, 2027-01-02: make Hard value its last Personalities more and test it; and "help the bot understand when it has an advantage that it can press. For example the game I noted where Shinjo Min-Hee bowed for the Imperial Favor instead of attacking me again."

## How it was tested

His 20 games against Hard from 2026-12-26 to 2027-01-01. Each arm plays the bot's seat from the recorded position to the end of that attack (`--filter stand-records`, `StandRecords.cs`). Both the opponent and the battle itself are played by the rules without search, so this compares arms on the same positions. It does not say how Hard would do against Mendon.

## Pricing the last Personalities higher: dropped

The k-th Personality in play was worth 9/k more in the search, on both sides; also tried at 4 and 18. It did not help, so it is not in the code.

| | Hard | 4 | 9 | 18 |
| --- | --- | --- | --- | --- |
| 44 defences: Personalities lost | 31 | 32 | 32 | 32 |
| 44 defences: Provinces lost | 45 | 46 | 46 | 46 |
| 68 attack declarations: Personalities lost | 8 | 9 | 9 | 10 |
| 68 attack declarations: Provinces taken | 31 | 29 | 29 | 27 |

## The cause: "no defence" was never weighed for Cavalry

The search plays each defence forward. For "no defence" it passed the Infantry step, and then the simulated bot sent its Cavalry unit to the same battle at the Cavalry step. So defending and not defending had the same value, whatever a unit was priced at, and a tie went to defending. Three tied positions were played out by hand and all showed it.

`hlStay` makes keeping the Cavalry home an option of its own, and a tie now keeps the units home. A last stand still always defends.

| 44 defences | Hard | `hlStay` | `hlStay` and the price of 9 |
| --- | --- | --- | --- |
| Personalities sent | 51 | 40 | 43 |
| Personalities lost | 31 | 26 | 27 |
| Provinces lost | 45 | 45 | 46 |
| Honor against the opponent | -45 | -33 | -35 |

It changed 9 defences and none for the worse: the same Provinces fell either way.

## Pressing an advantage

`hlFavor` (on since 2027-01-01) already stops the Favor bow on turn 11 of the Min-Hee game, but Hard then passed instead of attacking, and it passed on turn 9 too, where the older bot of the game took a Province. `hlWhy` lets it attack only with 80% of the Force of every unbowed defender. It counted 27 and 42 Force of Infantry, which is placed before Cavalry chooses where to ride.

`hlRide`: Cavalry that beats a Province plus the opponent's Cavalry is reason enough to declare. If every Province is then held, it can stay home unbowed. It reads Force and the Cavalry keyword, never a Clan or a name.

On the 39 turns when Hard's unbowed Force beat a Province, it changed two, turns 9 and 11 of that game: an attack, a Province and no loss each time. The rule is safe there, and narrow.

On 17 of the 39 Hard still does not attack. Ten turns from the games where it held more Force than the defenders and the Province together were asked again without `hlCounter`, the charge for the counter-attack: one changed (it then took a Province, as the bot did in the game). That is too little to loosen it. Why the search refuses the others is open.

## Status

Both rules are off. An arena is ordered for the MacBook (`docs/bots/orders/2027-01-02-stay-ride-arena-mac.md`). Adoption is Mendon's decision.
