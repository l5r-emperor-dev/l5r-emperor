# Private match server

The ASP.NET Core server owns the rules engine and all hidden information. Each room has two persistent seats, player `0` and player `1`. The starter currently assigns Crane to player 0 and Lion to player 1; clients should read clan labels from each player's view. It runs the foundation starter scenario, whose content limitations are included in every match view. It does not claim full Emperor card support.

## Run locally

From the repository root, using its pinned .NET 10 SDK:

```sh
dotnet run --project src/L5R.Server
```

The default URL is `http://127.0.0.1:5210`. Set `ASPNETCORE_URLS` to change binding and `L5R__StoragePath` to change the room storage directory. HTTP is intended for trusted local development. The server does not provision infrastructure or a domain.

## Client protocol

**Form** (issue #1718). Everything is sent as binary messages in the compact form of `OnlineCodec` ([decision record](../../docs/decisions/2026-12-30-compact-online-format.md)). The messages below are written out like JSON only so that people can read them. Each message may point at earlier ones on the same connection, so a client must read all of them, in order. To add or change one, follow the skill `online-message-review`.

`GET /health` returns a few bytes in a layout that never changes (`ServerReport`): the online version, the oldest accepted, the content version, the referee's id, and the build's commit, local changes and day where known. `python tools/server-health.py http://127.0.0.1:5210` shows them.

**Versions** (issue #1764). A client may play when its online version is between the oldest accepted and the server's own and its content version is the same. It says both in the headers `X-L5R-Protocol` and `X-L5R-Content` with each `POST`; a request that does not fit is refused before anything is reserved, with HTTP 426 and the code `game_too_old`, `server_too_old` or `version_mismatch`. A request without the header comes from an older game and gets `game_too_old` with HTTP 503. When to raise which number: [decision record](../../docs/decisions/2026-12-30-online-versions.md).

1. `POST /rooms` creates a room and reserves player 0. No request body is required.
2. Share the returned eight-character `roomCode`. `POST /rooms/{roomCode}/join` reserves player 1; further joins receive HTTP 409.
3. Each reservation returns `{roomCode, playerId, seatToken, protocolVersion, contentVersion}`. Keep that seat's token locally for reconnection. The server stores only its SHA-256 hash. Do not share tokens or put them in URLs.
4. Connect a WebSocket to `/rooms/{roomCode}/play` with `Authorization: Bearer <seatToken>`.
5. Send the hello below within ten seconds, with the versions the client itself speaks.

```json
{"type":"hello","protocolVersion":7,"contentVersion":"emperor-lion-crane-0.5.0","catalogue":"<OnlineWords.CatalogueId>"}
```

The server then sends an independent state to each connected player:

```text
{type:"state", roomCode, playerId, sequence, view, actions,
 playersConnected:[boolean,boolean], protocolVersion, contentVersion}
```

`view` is the engine's redacted `MatchView`, including public events and implementation limitations. `actions` contains contextual actions, payment quotes and suggested commands. An action's `command` is already safe to send inside the envelope below: it has no `playerId` or `expectedVersion` fields. It may be null when the interface must collect a target or another selection. Use `sequence` from the most recent state; it is the authoritative game version.

```json
{
  "type":"command",
  "commandId":"0b4c3d570b3c4f8dad999f0de165ea71",
  "expectedVersion":0,
  "command":{"type":"pass"}
}
```

Supported command fields are `type`, `cardId`, `sourceIds`, `province`, `clanDiscount`, `clanAllegiance`, `assignments`, `cardIds`, and `targetId`. Exact legal combinations come from `actions` and the core rules engine. Unknown fields are rejected. The authenticated seat supplies the actor; clients cannot nominate another player.

Each syntactically valid envelope receives:

```text
{type:"commandResult", commandId, accepted, duplicate, sequence,
 error:null | {code,message}}
```

An accepted command is persisted before acknowledgment and followed by updated state messages for both connected seats. Rejected commands leave game state unchanged. `stale_version` is followed by the latest state; refresh the UI and request a new user choice. Do not automatically replay a stale intent using a new version.

If a connection drops before its acknowledgment, resend exactly the same envelope and command UUID after reconnecting. A recognized accepted retry returns `accepted:true, duplicate:true`; its reply sequence is the version at which that command was originally accepted, followed by a current state message. Reusing that UUID with another payload returns `command_id_reused`. The latest 1,024 accepted receipts are retained per room; older retries still cannot replay a change because their expected version is stale.

Malformed messages and handshake errors use `{type:"error", error:{code,message}, protocolVersion, contentVersion}`. Messages are limited to 32 KiB, and to 256 KiB unfolded. A message that is not in the compact form ends the connection. A new connection with the same seat token replaces the previous socket. Connection/presence changes do not increment the game version. Room creation and joining are limited to 20 requests per minute per direct client IP.

### Sealed seats (issue #1729)

The game reserves its seats with an `X-L5R-Device` header: the id of a device key it has just made (`SealedConnection.KeyId`). Such a seat is played only at `/rooms/{roomCode}/sealed`. The WebSocket there carries a TLS session that ends in this process, and the messages below travel inside it unchanged. The server admits only the seat's device key; the game admits only the referee key it expects.

- `/health` returns `refereeId`. The game trusts it from there only when the server is on the same computer. The id of any other server must be listed in the game (`MatchSession.KnownReferees`, issue #1749). The list holds ids and no addresses: the sealed connection proves that the server holds the key.
- A hosted server is given its key as the secret setting `L5R__RefereeKey`. `dotnet L5R.Server.dll --new-referee-key` prints a new key and its public id. Without the setting, the server makes its own and keeps it as `referee.key` beside the rooms.
- `/play` is refused when a referee key is configured, when the visitor is on another computer or came through a proxy, and for any seat that names a device key.
- **Limit:** the seat is still reserved over the outer connection. Whoever ends that connection could swap the device id at that moment. Accounts (#1720) close this.

### The shared deal (issue #1717)

A room created with a device key has no cards until both players have contributed to the deal:

1. The server sends `{type:"deal", game, refereeCommitment, commitments:[a,b], deckCommitments:[a,b], deckSalt, values:null}` on connecting and whenever it changes. `deckCommitments` is null in a room with fixed decks; `deckSalt` opens the receiver's own.
2. Each player answers with `{type:"commit", game, commitment}` (`FairDeal.Commitment`), which cannot be changed, and in a room created with `?scenario=custom-practice-v1` with `{type:"deck", game, deck}`. A deck that is refused is answered with the error `deck_not_ready`, and the connection stays.
3. With both commitments and both decks present, each player sends `{type:"reveal", game, value}`.
4. The server deals, sends `deal` once more with both values, and then the first `state`.

After a game (issue #1759) a player may send `{type:"rematch", game, choice}`: `same`, `newDeck`, or `decline` with `declines` naming the offer meant. When both offers match, the next game's `deal` follows at once. `{type:"leave"}` leaves the room for good. A `{type:"room", game, names, connected, left, offers, declinedBy}` message tells both players of every change. A message that names another game than the current one is ignored.

A room created without a device key, on this computer only, is dealt at once from a key the server picks.

Every `state` of such a match carries `seals` (deck orders sealed since the last state) and `openings` (the proof of each card this connection sees for the first time). `SealedTable` checks both. Cards are named `deal-0001`; a card's number changes when its deck is shuffled, and an old number is refused. A card put back on top of its deck seals that deck again. A card taken as a gift from the opponent is proved without saying when the opponent drew it (issue #1783).

## Persistence and deployment

Each private `*.room` file, in the same compact form, contains an atomic recovery snapshot with the full accepted-command replay journal, token hashes, and recent command receipts. It is never available through an HTTP route. Secret seeds, deck order, private cards, and replay records never appear in public state envelopes. Unix-created directories and room files are restricted to the server user.

**Limits** (`ServerLimits`). An Azure budget only warns, so the server limits itself: `L5R__MaxMatchesInPlay` (100), `L5R__MaxMatchesKept` (2,000), `L5R__MaxSavesPerDay` (600,000), `L5R__MaxBytesPerDay` (3 GB), `L5R__MaxMessagesPerTenSeconds` (100 a connection) and `L5R__MaxConnectionsPerMinute` (60 an address). At a match or daily limit, new matches are refused and matches in progress go on. The day is UTC, the counts restart with the server, and each day's totals are logged. 100 matches is what one processor of the hosting plan carries with room to spare, also just after a restart, at a move every 5.7 seconds in each match; that needs `TieredPGO` off (`L5R.Server.csproj`). Set `L5R__BehindProxy=true` on App Service, so that limits use the visitor's address and not the front end's; never set it on a server that visitors reach directly.

**Savings** (issue #1780). Both players' tables are built from the same cards (`L5R__ShareTables`), a move is tried on a fork of the match instead of a second copy (`L5R__ForkMatches`), and a match nobody has been connected to for 10 minutes keeps only its saved record in memory (`L5R__UnloadIdleMinutes`) until a player returns. None of them changes what a player is sent. If one is ever suspected, set the first two to `false` or the last to `0` and restart: the server then works as it did before. `L5R.Server.Tests --road-test` (`RoadTest.cs`) compares both ways over whole games.

**On Azure** (issue #1731), set `L5R__TablesEndpoint` to the storage account's table address and matches are kept in Table Storage instead, reached by the web app's managed identity (role: Storage Table Data Contributor), so there is no storage password. Only the owner of the subscription can give that role; until then set `L5R__TablesConnection` to the storage account's connection string instead (issue #1746). It is a secret: keep it in the web app's settings only, and replace the storage key once the role exists. `L5R__RefereeKey` is then required. Each accepted command adds one row. If two copies of the server run at once, the newest one takes a match over and the other can no longer save to it. After a save whose outcome is unknown, the match is read back before the next command. The rest of this section describes the files used otherwise.

Writes use a temporary file, disk flush, and atomic replacement. The engine commits in memory only after persistence succeeds. Startup replays every room and fails explicitly on incompatible or malformed storage. This prototype reconstructs a trial engine from its journal before every command to preserve transactional behavior; add engine snapshots when match length and profiling justify the optimization. Run one server process per storage directory; multi-process clustering is not implemented.

Give the image its commit, which it cannot find out by itself: `docker build -f deploy/Dockerfile --build-arg L5R_BUILD_COMMIT="$(git rev-parse HEAD)" .` Without it, `/health` says it is unknown.

The deployment examples provide a non-root container, persistent Docker volume, and a localhost-only published port:

```sh
docker compose -f deploy/compose.yaml up --build -d
```

For private internet play, place a TLS reverse proxy in front of port 5210. `deploy/Caddyfile.example` shows the WebSocket-compatible route; replace its example hostname with the actual DNS name. Desktop clients then use `https://` and `wss://`. This is deployment configuration, not a live deployment. Room codes invite one guest, and possession of a seat token is the authentication mechanism; there are no public accounts or matchmaking services. Back up the private room volume before changing content versions.

## Verification

```sh
dotnet run --project tests/L5R.Server.Tests
```

The dependency-free integration executable starts real ephemeral Kestrel servers and two WebSocket clients. It verifies private views, token-bound actors, incompatible version rejection, duplicate and stale commands, server restart/reconnection, concurrent changes, persistence rollback, malformed envelopes, and message-size limits.

## Published Lion and Crane profile

`POST /rooms?scenario=lion-crane-v1` creates the published 40/40 match. Omitting the query retains the training default. Unknown scenarios fail before reservation or persistence. Seat 0 is Crane; seat 1 is Lion, who takes the first turn. The selected scenario is stored in the replay.

A `useAbility` command includes `cardId` (absent for rulebook Favor actions), `abilityId`, optional `performerId`, `targetId`, `cardIds` (ordered Border Keep selection), and payment `sourceIds`. `chooseShinden` includes `choice: "bow"` or `"honor"`; only the targeted Personality's controller may answer. Actor and expected version remain bound by the authenticated envelope. Favor ownership and straightening restrictions appear in the projected view.

Content version is `emperor-lion-crane-0.5.0`. Replays and rooms saved under another content version are deliberately rejected as incompatible: the server logs a warning, skips those room files (they stay on disk, untouched) and starts without them. There is no silent migration of saved match semantics.
