# Online play

Design for two players in different places playing a full game with their own decks, each from their own side of the table. **Status: designed, not built or deployed** (28 December 2026). It replaces the first plan (issue #880), which had no accounts and a public queue from the start. Decisions are recorded in [2026-12-28-online-play-design.md](decisions/2026-12-28-online-play-design.md); work is tracked in issue #1716.

Rules, hidden information and storage stay in `L5R.Core` and `src/L5R.Server`. The client sends intentions and shows what it is given (AGENTS.md, product boundaries).

## The shape of it

One referee server runs each match. Players never connect to each other.

```text
player A ══ sealed connection ═╗
                               ╠═ App Service front end ═▶ referee server ─▶ Table Storage
player B ══ sealed connection ═╝   (passes sealed bytes)   (rules engine)    (every move)

sign-in, invitations, downloads  ── Cloudflare ──  lobby pages
```

- **The referee sees both hands.** It has to, to rule on them. Encryption therefore runs from each player to the referee, not from player to player. A design with no referee ("mental poker") was rejected: L5R searches, reorders and reshuffles decks constantly, and each of those would need its own cryptographic protocol.
- **A client never receives what its player may not see.** The client is public code and can be modified, so anything sent to it must be assumed read. It holds its own cards and sealed commitments to the rest.
- **Both players can check the referee.** During play each client checks what its player can see. After the match everything is revealed and each client replays the whole game.

### What the proof covers

| Attempt | Caught |
|---|---|
| Player plays a card they do not hold, or an illegal move | At once: the referee refuses it |
| Player or server changes a deck order, or a drawn card, after the deal | When the card is revealed, or after the match |
| Server or one player steers the shuffle | Prevented, if at least one player's contribution is random |
| Server gives a wrong ruling | After the match, by replay |
| Someone on the network reads or alters messages | Prevented by TLS; altered orders also fail their signature |
| Someone poses as the referee or as a friend | Prevented by the referee's signing key and by sign-in |

**Not covered:** a dishonest server could secretly tell one player the other's hand, a server could abandon a match before the deal, and a player could take advice from a person or a program. The first needs trust in whoever runs the server.

## Sealed connection

The referee runs on Azure App Service, which [ends TLS at its own front end](https://learn.microsoft.com/en-us/azure/app-service/configure-custom-container). To keep hands private up to our own process, each player's connection carries a second TLS session inside the WebSocket.

- **Outside:** `wss://` with an ordinary certificate, ending at the front end.
- **Inside:** TLS between the client and the referee process, using .NET's `SslStream` over `WebSocketStream`. No cryptography of our own.
- **Both ends prove who they are.** The client accepts only the referee key it already knows; the referee accepts only the device key named in the match ticket. The public certificate system plays no part in the inner session.

A trial on Windows, both ends on one computer: TLS 1.3 with AES-256-GCM, 22 bytes added to each message, a median round trip of 0.18 ms, and nothing readable outside. A false referee and an unknown device were both refused. The code is `SealedConnection` (#1729), and its tests run on every platform check. If TLS 1.3 is unavailable there, TLS 1.2 with the same class of cipher is the fallback.

Whoever administers the Azure account could still read the server's memory. No hosting choice removes that.

## Provably fair deal (#1717)

Today's shuffle uses a 64-bit seed and SplitMix64, a fast generator that is not designed to be unpredictable, and visible copy numbers (`card-0001`) come from the same seed. That is fine against a bot and not acceptable between people. Online matches use a new generator; **practice games, saves and existing replays keep the current one unchanged.**

1. Each player sends their deck to the referee, which checks it. The opponent receives only a salted commitment to it.
2. The referee commits to a random 256-bit secret `S` by sending `SHA-256(label, match, S)`.
3. Each player sends a commitment to their own random 256-bit value. When both have arrived, both reveal.
4. The match key is `HKDF-SHA256(S, valueA, valueB, match, deck commitments)`. Separate keys are derived for each shuffle, for copy numbers and for salts. Random numbers come from HMAC-SHA256 in counter mode, with rejection sampling so no position is favoured.
5. Each deck order is sealed: every position is hashed with its own salt, and the root of that Merkle tree is sent to both players. A new root is sent whenever an order changes.
6. When a player may see a card, the referee sends the card, its salt and its path. The client checks it against the root before showing it.

**Built so far:** steps 1 to 4 (`FairDeal`, `MatchEngine.CreateKeyedMatch`). A player's value is made from the private key of their seat, so a restart in the middle of the deal loses nothing. Values are exchanged only after both commitments are in, and the game leaves a match whose commitments change. The key and the server's value are kept in the server's private copy of the match, never in a replay. A deck can be changed until both players have chosen. The sealed deck orders are described next. Checking the server's own value after the match comes with the recordings (#1719, #1721).

**Rematches (issue #1759).** A room holds one game after another. Each has a number, and everything that was tied to the match before (values, commitments, key, seals) is tied to `CODE#2`, `CODE#3` and so on, so nothing carries over. After a game each player may offer a rematch with the same decks or with new ones. The server keeps both offers and starts the next game in the same step in which they match, so it does not matter who was first or whether both clicked at once; accepting is making the same offer. Every message names its game, so a late click cannot act on the next one. Offers are not saved: after a server restart they are made again. The next game itself is saved.

**Built as `SealedDecks` (server) and `SealedTable` (game).** Each order has two trees, because a card's place in the deck says when it was drawn:

- *What a card is.* Proved to everyone who sees its face.
- *Where it lay.* Proved to the deck's owner, and to both players for a card dealt into a province. The opponent of a card played from hand is not told its place.

The game leaves the match, and says why, if a card is not the one that was sealed, comes without proof, did not come from the top of the deck, or if a seal changes. It remembers the seals over a reconnect, but not after the game itself is restarted. The proofs add about 10 KB to the first state and about 240 bytes to each move.

A card shuffled back into a deck gets a new copy number, so it cannot be followed. Only the server's messages use these numbers (`deal-0001`); the engine, its replays and its records keep one number for each card (`card-0001`). The event log keeps the number a card had at the time. Known limit: some lists of cards are in the order of the engine's numbers, so their order can hint at which cards are the same.

Only standard algorithms from the .NET library are used: SHA-256, HMAC, HKDF, ECDSA P-256. Truncated or unsalted hashes are not used here. The existing `MatchEngine.Digest()` does not include deck order and has no salt, so it stays a replay check and is **never sent during a match**: a player could try guesses against it.

## Orders and updates (#1718)

### Identifiers

| | Form | Size |
|---|---|---|
| Card | Catalogue number (`oracle-l5r-6653`); 2,151 cards, highest number 10,965 | 2 bytes |
| Copy in this match | Scrambled copy number; says nothing about which card it is | 2 bytes |
| Ability, choice, log line | Entry in a generated code table | 1 to 2 bytes |

### Format

A small binary language of defined orders, sent as binary WebSocket messages. **Orders are data. The server never executes anything a client sends; the rules engine decides what each order may do.**

```text
order   = code (1) · sequence (1-2) · prompt (1-2) · fields · signature (64)
update  = sequence · changed fields · changed offers · log codes · view hash (32) · chain value and signature
```

- The code tables are generated from the engine. Both ends compare a hash of the tables, the rules revision and the content version when connecting, and refuse to start if any differs.
- An update holds only what changed. Hidden information is removed for that player first and the comparison is made second, so a change they may not see cannot leave a trace.
- Every order names the prompt it answers, so a late click cannot answer the next question. Resending an order is harmless.
- Card text, images and other large content are never sent; both players already have them.

### Sizes

Measured on recorded games, contents only. The compact figures are an estimate from a sizing script, not a working format.

| | Today (JSON) | Compact (estimate) | Budget |
|---|---|---|---|
| Move, median | 58 bytes | 3 bytes | |
| Table update, median | 95 KB | 1.7 KB | 2 KB |
| Table update, 95th percentile | 161 KB | 8.3 KB | 8 KB |
| First table | | 11.5 KB | 16 KB |

Today's update sizes come from 12 games, the rest from 9 games (1,818 moves). Signatures, hashes and network headers add roughly 100 bytes or more to each message, so making moves smaller still gains nothing; updates are where the saving is.

The engine took a median of 1.6 ms to carry out a command and 5 ms to prepare a player's view on the development machine. Rare commands took far longer (the slowest 442 ms) and need a look before release. Otherwise distance to the server dominates.

## Signed chain and verification (#1719)

- Every order is signed with the player's device key and names the match, sequence, prompt and previous chain value.
- The server chains each step: `SHA-256(previous, sequence, player, order commitment, sealed state)` and signs it. When part of an order is private, the opponent sees a salted commitment to it.
- After each update the client hashes its own view and compares it with the hash the server sent. A mismatch triggers a full table; a second mismatch stops the match and keeps the evidence.
- After the match both players receive the secrets, both decks and the private parts. Each client replays the match in its own engine and shows **Verified**, or the first step that does not check.

Players therefore see each other's whole deck after a match. This was chosen: without it only the server could check the hidden parts.

## Who is playing (#1720)

- **Sign-in** opens the system browser and uses an established provider (OpenID Connect with PKCE). The game never handles a password. The provider is not chosen yet.
- **Device key:** each device creates a signing key, keeps it in the operating system's protected storage and ties it to the account.
- **The referee proves itself** in the sealed connection and in its signatures, with keys the client already knows. The client ships with the current key and the next one, so it can be replaced.
- **Invitations** are single use, expire, and show who sent them. Only the invited account can take the seat.
- **Match ticket:** the lobby issues a short-lived, single-use ticket bound to the device key. The device key is also what opens the sealed connection.

Together these stop someone in the middle: they would need the referee's private key to pose as it, and the player's device key to pose as the player.

## Reaction pauses (#1722)

If the game paused only when a player held a reaction, every pause would tell the opponent about the hand.

- Whether a window is offered depends only on what the opponent can see and what a legal deck could hold.
- A player with nothing to play gets the same window. It passes itself after a random 3 to 5 seconds, and can be held open.
- This is **on by default**. Both players can agree to turn it off before the match for a faster game.

L5R has many windows, so the time this adds is measured on recorded games before the numbers are fixed. Offered actions, prompts, log lines, message sizes and response times are reviewed for the same leak.

## Dropping out and coming back (#1721)

- The client reconnects by itself with its last sequence number and receives only what it missed, or a full table if the gap is large.
- When the game has waited on an absent player for **5 minutes in total**, the opponent may claim the win or keep waiting. Nothing is awarded automatically.
- Short drops add up, so returning briefly does not reset the time. Server outages and restarts do not count. The claimant must be connected, and absence is checked again when the claim arrives.
- If both players are absent, no win is offered. How long such a match is kept is still to be set.

The server already saves every accepted action before confirming it and restores matches after a restart. App Service can restart or move the server at any time, so this path is routine, not exceptional: clients reconnect by themselves and the match carries on.

## Recordings (#1721)

Every match is recorded automatically: the signed orders, chain values, the secrets revealed at the end, and the rules revision and content version. Both players receive a copy they can verify and replay. This is a new record for online matches; the practice replay format does not change.

## Server

ASP.NET Core on .NET, beside the rules engine it already hosts.

- **One worker per match** handles that match's messages in order. Matches share nothing, so a failure stays in one match and the server restores it from its saved actions.
- **One worker per connection**, with a limited outgoing queue. A slow connection is dropped and asked to catch up; it never holds up the match or another player.
- **No polling:** a match does nothing until a message or a timer arrives.

These are the ideas worth taking from [Yuzu](https://github.com/DevNullLtd/Yuzu), whose Erlang gateway keeps one supervised process per connection in front of a C++ server. Erlang itself is not adopted: it would add a second language and another hop, and would not speed up the rules. Reconsider it if thousands of connections are open at once. Keep the connection code behind a clean interface so it can be split off.

## Hosting (#1723)

**Azure App Service, Basic B1 on Linux, one instance, West US 3** (decided 28 December 2026, for cost).

| Piece | Where | List price per month |
|---|---|---|
| Referee | App Service B1: one core, 1.75 GB | $12.41 |
| Moves, recordings, accounts | Azure Table Storage | a few cents |
| DNS, downloads, sign-in and lobby pages | Cloudflare | free plan |

For comparison, the virtual machine first proposed (2 processors, 4 GB, 64 GB disk, fixed address) lists at about $39 before backups. Prices are Microsoft's published pay-as-you-go rates in US dollars on 28 December 2026, without tax or traffic.

### Keeping the bill flat

The budget is **$13 a month in total**, and nothing may add to it without the owners agreeing first. The plan is a fixed price; everything else is chosen to stay near zero.

| Matches a month | Saving moves | Keeping them | Traffic out (first 100 GB free) |
|---|---|---|---|
| 100 | under $0.01 | under $0.01 | 0.1 GB |
| 1,000 | $0.02 | under $0.01 | 1 GB |
| 10,000 | $0.24 | $0.05 | 11 GB |

Estimates at list price, before tax, from about 250 moves and 1.1 MB of traffic a match. The full 10,000 matches would need more processor than this plan has; the table shows that storage and traffic are not what grows.

- **An Azure budget only sends a warning.** [It does not stop anything](https://learn.microsoft.com/en-us/azure/cost-management-billing/costs/tutorial-acm-create-budgets), and it can lag by a day. The limits below are therefore built into the server.
- **The server limits itself:** a maximum number of matches at once and per account, message and connection limits per player, and a daily ceiling on saves and traffic. At a limit it refuses new matches with a clear message; matches in progress finish. The code is `ServerLimits`; limits per account wait for accounts (#1720).
- **It cannot grow by itself.** Basic has no automatic scaling, and the plan stays at one instance.
- **Not used, because they bill by use or by month:** Application Insights and Log Analytics, Key Vault, a container registry, paid databases, IP-based certificates, paid security add-ons. Logs go to small rotated files in the plan's included storage.
- **Going public** is a cost decision, not a surprise. When B1 is measured to be near its limit, first make the server cheaper per match, then ask: Basic B2 (two cores) lists at $24.82, and a small independent server starts at about $6.

### Working within App Service

| Limit | Answer |
|---|---|
| TLS ends at the front end | The sealed connection above |
| The persistent folder is [a network share that cannot lock files](https://learn.microsoft.com/en-us/azure/app-service/faq-app-service-linux) | Not used for matches. Every move is one row in Table Storage, confirmed before the player is told |
| Two copies of the server can briefly overlap | Rows are keyed by match and move number, and [a second row with the same key is refused](https://learn.microsoft.com/en-us/rest/api/storageservices/insert-entity). Each save also confirms, in the same transaction, that this copy still owns the match. The code is `TableRoomStore` (#1731). A copy that has lost a match cannot write to it, and stops |
| The server can restart without warning | Matches are rebuilt from their moves. On a planned stop, the server refuses new matches, gives up its matches and closes connections |
| Idle connections may be cut | Both ends send a small message every 30 seconds |
| No staging slot on Basic | Releases go out when no match is in progress, and only after the same build has passed locally |
| One core | One command, with both views, took about 25 ms of processor time on the development machine. Measure on B1 before inviting more than a few matches |

- **Always On** is enabled, and the plan stays at one instance.
- The server reaches storage with a managed identity, so no storage password exists. Until the subscription's owner has given that identity its role, a connection string in a protected app setting stands in (#1746). The referee's key is a protected app setting.
- Accounts and invitations use the same storage, not SQLite or a paid database.
- Storage sits behind a small interface: files for local play and tests, tables on Azure. A return to a virtual machine would change only that and the deployment.
- .NET 10 is used directly if App Service offers it on Linux, otherwise through the existing container file.
- **DNS:** the game's subdomain is a CNAME to the app, plus Azure's ownership TXT record, set to DNS only. The free certificate [needs that direct CNAME](https://learn.microsoft.com/en-us/azure/app-service/configure-ssl-certificate).
- The game fills in `https://play.l5r.online` itself (Mendon, 2026-12-30, #1752). That name is public; no other addresses, account names or keys belong in this repository.

### To measure on B1 before friends are invited

- Time to save one move. It adds to every move, and has not been measured.
- Processor time per command, and how many matches run comfortably at once.
- How long a match pauses during a restart.
- The real bill after the first weeks, against the table above.

## Logs and privacy

- One structured line per connection event and per order, with time, match, seat, outcome and client address. Never hands, deck orders, secrets, tokens or salts.
- Addresses and accounts are personal data. Players are told what is kept and why, access is restricted, and an account can be deleted.
- Logs are kept one month, oldest deleted first if space runs short.
- Bans apply to accounts first. Address bans are time-limited, since addresses are shared.

## Build order

0. A baseline match between a Mac and a Windows PC on one home network, with today's server and the published Lion/Crane decks (#73, first part); then the same match through the Azure server, as soon as deploy access is arranged
1. Fair deal (#1717) and order format (#1718), tested locally with no hosting
2. Signed chain and verification (#1719)
3. Players' own decks (#70) and reaction pauses (#1722)
4. Sealed connection and match storage on Azure (#1723, first part); accounts and invitations (#1720); reconnection, claims and recordings (#1721)
5. Production hosting (#1723), then a full match with every stage in place (#73, completed)
6. Public matchmaking (#1724), later

### Testing on two computers

A Mac and a Windows PC are available, so each stage is played between them before it counts as done, starting before any hosting exists.

- The server runs on one computer and the other connects through an SSH tunnel. The client accepts only `https://` addresses or this same computer, and a tunnel appears as this same computer, so no certificate and no weaker setting is needed.
- Both must be built from the same commit; the handshake refuses different versions.
- Each session covers a full match, pulling the network during a choice and during a payment, closing and reopening one client, and restarting the server.
- A home network hides real delay. Add artificial delay and loss for a first look; only a match through the Azure server shows true internet behaviour. That early test uses TLS, throwaway seats and the published decks, and the server is stopped afterwards: it has no accounts or sealed deal yet.

**First release:** invite links, reconnect countdown, recordings, rematch, concede, report a problem. **Next:** optional clocks, choosing which phases to stop at, undo when both agree. **When public:** a queue, spectators, rankings, blocking and reporting.

## Taken from other games

| Practice | Source |
|---|---|
| Remove hidden information, then compare | [boardgame.io](https://github.com/boardgameio/boardgame.io/blob/main/src/master/filter-player-view.ts) |
| Numbered updates and catching up after a drop | [Lichess](https://github.com/lichess-org/lila-ws/blob/master/src/main/scala/History.scala) |
| An answer names its prompt | [Pokémon Showdown](https://github.com/smogon/pokemon-showdown/blob/master/sim/SIM-PROTOCOL.md) |
| Pauses that reveal nothing | [Throneteki](https://github.com/throneteki/throneteki/blob/master/docs/engine.md) |
| Claiming a win after 5 minutes | [Keyteki](https://github.com/keyteki/keyteki/blob/master/server/game/game.js) |

Use the ideas, not the code. Yuzu, Lichess and Keyteki are AGPL.

## Still open

- Sign-in provider.
- Who can deploy.
- The sealed connection on a Mac.
- How long recordings are kept on the server.
- How long a match is kept when both players leave.
- An outside review of the cryptography before public play.
