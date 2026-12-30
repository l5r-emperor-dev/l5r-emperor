# Cards under changed control (issue #1761, ruling R-125)

Mendon asked for a check that a card whose control has changed returns to its owner's pile, that its controller uses it as his own, and that deck lists are never touched.

## Checked

`control-ownership` plays 40 matches between the decks that ship with the game. In each, units, Holdings and hand cards start under the other player's control. After every move it checks each card's owner, pile, hand and deck.

- Every card that left play (191 before the change) was in its owner's pile, or out of the game as its owner's. No fault was found there.
- The deck lists were unchanged, and the next match was dealt from them as before.
- Every place that puts a card into a hand or deck was read, and the cards whose text says "owner" were listed against their code.

## Changed (rules revision 24; recorded games replay as they were played)

| Case | Before | Now |
|---|---|---|
| A gifted Strategy whose play pauses for a Reaction or a choice | went back to the giver's control in the middle of the action | stays with the player who plays it until the action has ended |
| A gifted card whose effect lasts (such as Bonds of Hospitality) | went back to the giver's control at once | stays with the player who played it while it lasts |
| Border Keep - experienced and Face of Ninube with a gift in the hand | the gift went into the holder's deck | it goes into its owner's deck |
| Elemental Adroitness played as a gift | came back to the hand under its owner's control | comes back as the holder's to play (as R-076) |

## A gift going from a hand into a deck

Comprehensive Rules, "Fate and Dynasty decks": "If a card you own is about to enter another player's deck, it enters your deck instead in the same manner." So a gift is shuffled into its owner's deck when the hand is shuffled in, and goes to the bottom of its owner's deck when the cards go to the bottom. Mendon confirmed on 2026-12-30: "follow the comprehensive rules".

## Reading awaiting Mendon's confirmation

- A card put face-down or face-up underneath another is out of play and counts as its owner's. Unchanged.
