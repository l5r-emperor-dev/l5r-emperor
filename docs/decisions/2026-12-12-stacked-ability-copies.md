# Copies of one ability on a card are used separately

Issue #1515. Requested by Mendon: Spirit of the Scout played twice on Moshi Madoka gave her two copies of the Battle Ranged 4 Attack, but only one Attack could be made a turn.

## Reading

Core rules (Abilities): "Abilities given to a card or player 'stack,' unlike keywords and traits. A card or player can have more than one identical copy of an ability, each of which is used separately." and "Each ability on each separate source is a separate ability, even if they are identical abilities or exist on identical cards."

## Decision

- A card's copies of an ability are its printed copy (if any) and one per source that grants it (a source granting two catalogue entries of one UsageKey grants one ability). Each copy adds that ability's uses per turn (`StackedCopyUses`, `AbilityLimits.cs`). Uses are still recorded per ability on the card, so which copy was used is not tracked: any copy may be taken while uses remain.
- The inspector's per-grant "uses remaining" reads the uses as spent from the printed copy first, then the grants in order.
- Spiritual Coalescence's permanent copy now gives a further copy of an ability the target already has, sourced to the Strategy card. This replaces, for Coalescence only, the "less those the receiver already has" reading of 2026-09-19 (copy and either-or).

## Not changed

- The temporary copy choices (Copy duration, "until the next time this ability is used") still leave out abilities the receiver has.
- Once-per-game and per-period (battle, phase) limits, and static conditional grants (`StaticGrantedAbilityIds`), count one copy.
- A card in play granting the same ability twice (an ability of its used again) is one copy.

## Ruling: a recycled card grants again (issue #1524)

Mendon (2026-12-12): "If a card is legally recycled (i.e., placed in the hand from discard or into the deck from discard), it should be able to grant the ability again, even to the same personality." A grant from a card that is not in play (a Strategy or Event resolving) carries the resolution it came from (`GrantedAbility.Instance`); a card resolves again only once recycled, so each play is its own copy. Rules revision 5; a match recorded earlier keeps one copy.
