# The compact online format (issue #1718)

Mendon asked that moves and everything else between the game and the server take as little data as possible, that nothing is JSON any more, that no older version is supported, and that new communication stays small. Encryption and hidden information may not suffer for it.

## What it is

`OnlineCodec` writes any message; `OnlineMapper` turns the game's records into it and back without text in between. It is not readable by people.

- **Names and common texts are numbers** (`OnlineWords.txt`). Words are only added at the end. The card names and abilities of the build are a second list, used only when both ends have exactly the same one.
- **A card's printed definition is its place in the catalogue.**
- **What the other end already holds is pointed at.** Each end remembers the last message of every kind on this connection, so a table is sent as what changed.
- **Sizes are rounded up**, to 64 bytes, and 256 above 2 KB. Four bytes check that both ends hold the same message.

It is used for every message in a room, the answers of `POST /rooms`, and the matches the server keeps. `/health` has a small layout of its own (`ServerReport`) that never changes, because games of every version read it.

## Sizes

Contents only, both players together, from recorded games.

| | JSON | Compact |
|---|---|---|
| Move, median | 475 bytes | 64 bytes |
| Table after a move, median | 91.6 KB | 320 bytes |
| Table after a move, 95 of 100 | 165 KB | 1.3 KB |
| Whole game | about 36 MB | about 0.2 MB |

`tests/L5R.Server.Tests/online-traffic.txt` has the sizes in sealed matches, which also carry the proofs of the cards. Those are random by nature and cannot be made smaller.

## Secrecy

- The form runs inside the sealed connection, which is unchanged. It encrypts nothing itself.
- Each player's message is written from that player's own view, after hidden information has been removed. The memory belongs to one connection, so it can point only at what that player was already sent.
- General compression was not used: the size of a compressed message follows its content closely. The rounding hides most differences; a very eventful move is still larger than a pass, as it was before.
- The server reads strictly: an unknown or missing field is refused. Size, depth and the number of remembered things are limited, so a small message cannot unfold into a large one. After a message that cannot be read, the connection ends.

## Hard break

Online version 7 accepts nothing older. An older game shows its general error, because it cannot read the new `/health`. Matches the server kept as JSON are set aside, not deleted.

## What keeps it small

The server tests measure every kind of message with the server's own code. They fail when one grows by more than a tenth, when a message has no measurement, when a word changed its number, or when the server or the game's connection code sends anything in another form. The skill `online-message-review` says what to do then.

## Replays and saves

Mendon also asked for the replays in this form. An export, a saved Practice and the games in `replays/games` are four bytes that say what they are, then the same compact form (`ReplayFile`). They use the word list but never the list of cards, so a later build reads them whatever cards it has.

- All 205 games were converted: 25.3 MB became 1.3 MB. Each file was compared with its original field by field, and the engine replayed every game to the result already in the index.
- The game reads only the new form. A Practice saved by an older build is not offered any more; its file stays where it is.
- `tools/ReplayCheck --convert` turns old exports into new ones.
- The size of the game itself hardly changes: nearly all of it is card art, which is already compressed.

## Considered and left out

- Sending only the events a player lacks after a reconnection: the whole log is now small enough.
- Smaller move numbers and proofs: a move already fits the smallest size.
