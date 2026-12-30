# Telling online versions apart (issue #1764)

Mendon asked that a player whose game cannot play on the server is told so before a seat is taken, that an older game which still works may play, and that identical builds are not required.

## The numbers

| Number | Where | Meaning | Raise it when |
|---|---|---|---|
| Online version | `MatchEngine.ProtocolVersion` (7) | what crosses the wire | any message changes, however small |
| Oldest accepted | `OnlineVersion.OldestAccepted` (7) | the oldest game this server lets play | an older game can no longer play, or would misunderstand a message |
| Content version | `MatchEngine.ContentVersion` | the cards and rules that replays, saves and rooms depend on; must be equal online | saved games can no longer be read. Raise the online version with it |
| Rules revision | `MatchEngine.CurrentRulesRevision` | how an old replay is replayed | a rule changes. No part in online play |
| Build | `BuildInfo` | the commit and day, for people | never by hand; it decides nothing |

The existing online version was kept and no competing number was added. `OnlineVersion.Judge` is the one rule, used by the game and by the server:

- the game's version is newer than the server's: the server has not been updated yet;
- older than the oldest accepted: the game is out of date;
- between the two: it plays, with a notice that there is an update;
- the same version with other content: they do not fit, and nobody claims to know which is older.

A newer game never plays on an older server, because a server refuses fields it does not know. So the server is updated before, or together with, a release whose online version is higher.

## Where it is checked

1. The game reads `/health` before it asks for a room or a seat, and before it reconnects. When two reconnections overlap, only the latest goes on.
2. The server checks the `X-L5R-Protocol` and `X-L5R-Content` headers before it reserves anything. They are headers because a new field in the hello would be refused by a server already running.
3. The hello is checked as before, as a backstop.

The error codes are `game_too_old`, `server_too_old` and `version_mismatch`. The game goes by the code. A server without `oldestProtocolVersion` accepts only its own version.

A game that sends no version header is refused as out of date. Only versions 5 and older send none, apart from builds of `main` made on 2026-12-30 between #1760 and this change. Version 5 cannot play on a version 6 server in any case: a room holds several games and the deal has other messages. The answer to it is a 503, because version 5 shows the server's own words only for that status.

`/health` proves nothing. It can only keep a game from playing; the sealed connection still proves the referee. The download address is fixed in the game and never comes from the server.

## The recorded shapes

`tests/L5R.Client.Transport.Tests/online-contract.txt` holds every field of every message in both directions, with nested types and the numbers of enums. The check fails when they change without a new online version, lists what changed, marks what shuts older games out, and says what to do. It cannot see a new meaning for an old field, or a new word in a text field: those still need judgement. Renaming a type that keeps its fields also shows up as a change.

Version 6 is the first one recorded. Version 7 is the [compact format](2026-12-30-compact-online-format.md): it accepts nothing older, and `/health` is no longer JSON.

## The released game plays first

Mendon asked for this check before each server update. `tools/check-released-game.sh` builds the game named in `deploy/released-game.txt` and lets two copies of it play a whole match, with a reconnection, on a server built from the current checkout. It runs on every pull request that changes the engine or the server, and by hand before an update.

- It finds what the recorded shapes cannot: a field that kept its name and changed its meaning, or an order the server now refuses.
- A server that shuts the released game out on purpose passes when that game says it is out of date. The last line then says to release a new game together with it.
- It is a rehearsal with two players on one computer. Orders are taken at random from those offered, so a rare card may not come up.

## Found by it

The game read seven fields of an action that the server never sent: `moveTo`, `choiceLabel`, `focus`, `default`, `newTarget`, `controlRefusals` and `assignment`. They worked in Practice and were missing online, so for example dragging a card to move it and the assignment reminders did not work there. All seven are sent now. They describe the player's own options and public cards.

## Limits

- A copy that is already installed cannot show new messages. The friends pack of 25 November is version 4 and shows its general error.
- The download page lists all releases. A friends pack has to be published before an outdated player finds an update there.
