# Deck sizes are public: "X of Y remaining"

Status: accepted (Mendon, rules lead; 2026-12-07). Issue #1479. Replaces points 1 and 2 of [2026-10-13-no-deck-counts.md](2026-10-13-no-deck-counts.md).

## Decision

1. **The size of each Dynasty and Fate deck is public information for both players.** Hovering a deck shows "X of Y remaining": X is the number of cards in the deck now, Y the number it held at the beginning of the game (before the Provinces were filled and the opening hand drawn). Both players see it for all four decks.
2. **This is a deliberate departure from the Comprehensive Rules.** Their Game knowledge section says players are not normally entitled to know the number of cards currently in a deck, even their own. Mendon was shown that text and the October ruling and chose to show the counts.
3. **Contents and order stay hidden.** The generic hidden-card refusal (point 3 of the October decision) is unchanged. The look and search views still carry no stand-alone count.

## How it is built

- `PlayerState.DynastyDeckStart` / `FateDeckStart` are recorded once, when the engine is first built on the shuffled decks.
- `PlayerView` carries `DynastyDeckCount`, `FateDeckCount`, `DynastyDeckStart` and `FateDeckStart` as optional fields, the same for both seats. They are additions, so the protocol version stays 4; a client shows no count when a server sends none.
- The client still draws every deck at a fixed depth. The count is in the hover text of the table piles and the duel screen's Fate pile, and in the dialog a deck opens when clicked.
- The bots do not read the counts.
