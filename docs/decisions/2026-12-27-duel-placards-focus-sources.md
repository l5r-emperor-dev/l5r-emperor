# Duel placards and focus sources

Status: chosen by Mendon from mock-ups, 2026-12-27. Issue #1699. Adds to [Twin lanes](2026-09-16-duel-twin-lanes.md).

- Each player's placard (Honor, Gold, cards in hand) stands above their duelist. The hand count falls as cards are focused from the hand. The placards give way to VICTORY and DEFEAT on the result screen, which use the same space.
- Every focused card, either player's, has an icon and word under it in the brush font: HAND, DECK or DISCARD. The labels stay when the Strike reveals the cards and on the result screen.
- The duelist and attachments shrink to fit below the placard, so attachment names stay readable (fully for up to five attachments).
- The brush font has no curly apostrophe; duel headings in it use the straight one.

The source is public: the hand count already shows it. Core sends it in focus order (`PlayerView.FocusSlots`, `DuelReveal.Sources`), with a card id only when that viewer may see the card. The client does not work it out from counts.
