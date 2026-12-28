# Online play

Design for two players in different places playing a full game with their own decks, each from their own side of the table. **Status: designed, not built or deployed** (28 December 2026). It replaces the first plan (issue #880), which had no accounts and a public queue from the start. Decisions are recorded in [2026-12-28-online-play-design.md](decisions/2026-12-28-online-play-design.md); work is tracked in issue #1716.

Rules, hidden information and storage stay in `L5R.Core` and `src/L5R.Server`. The client sends intentions and shows what it is given (AGENTS.md, product boundaries).

## The shape of it

One referee server runs each match. Players never connect to each other.

```text
player A  ── TLS 1.3 ──┐                     ┌── TLS 1.3 ──  player B
                       └──  referee server ──┘
                            (rules engine, one worker per match)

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

## Provably fair deal (#1717)

Today's shuffle uses a 64-bit seed and SplitMix64, a fast generator that is not designed to be unpredictable, and visible copy numbers (`card-0001`) come from the same seed. That is fine against a bot and not acceptable between people. Online matches use a new generator; **practice games, saves and existing replays keep the current one unchanged.**

1. Each player sends their deck to the referee, which checks it. The opponent receives only a salted commitment to it.
2. The referee commits to a random 256-bit secret `S` by sending `SHA-256(label, match, S)`.
3. Each player sends a commitment to their own random 256-bit value. When both have arrived, both reveal.
4. The match key is `HKDF-SHA256(S, valueA, valueB, match, deck commitments)`. Separate keys are derived for each shuffle, for copy numbers and for salts. Random numbers come from HMAC-SHA256 in counter mode, with rejection sampling so no position is favoured.
5. Each deck order is sealed: every position is hashed with its own salt, and the root of that Merkle tree is sent to both players. A new root is sent whenever an order changes.
6. When a player may see a card, the referee sends the card, its salt and its path. The client checks it against the root before showing it.

A card shuffled back into a deck gets a new copy number, so it cannot be followed.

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
- **The referee proves itself** twice: by its TLS certificate, and by a signature from a key the client already knows. The client ships with the current key and the next one, so it can be replaced.
- **Invitations** are single use, expire, and show who sent them. Only the invited account can take the seat.
- **Match ticket:** the lobby issues a short-lived, single-use ticket bound to the device key. The game connection accepts nothing else.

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

The server already saves every accepted action before confirming it and restores matches after a restart.

## Recordings (#1721)

Every match is recorded automatically: the signed orders, chain values, the secrets revealed at the end, and the rules revision and content version. Both players receive a copy they can verify and replay. This is a new record for online matches; the practice replay format does not change.

## Server

ASP.NET Core on .NET, beside the rules engine it already hosts.

- **One worker per match** handles that match's messages in order. Matches share nothing, so a failure stays in one match and the server restores it from its saved actions.
- **One worker per connection**, with a limited outgoing queue. A slow connection is dropped and asked to catch up; it never holds up the match or another player.
- **No polling:** a match does nothing until a message or a timer arrives.

These are the ideas worth taking from [Yuzu](https://github.com/DevNullLtd/Yuzu), whose Erlang gateway keeps one supervised process per connection in front of a C++ server. Erlang itself is not adopted: it would add a second language and another hop, and would not speed up the rules. Reconsider it if thousands of connections are open at once. Keep the connection code behind a clean interface so it can be split off.

## Hosting (#1723)

| Piece | Where |
|---|---|
| Referee | Azure, US West: a small Linux virtual machine with a persistent disk |
| Signing key, recordings | Key vault and object storage |
| DNS, downloads, sign-in and lobby pages | Cloudflare |

- **Game traffic goes straight to the referee.** Cloudflare's proxy decrypts what passes through it, so decks and moves do not use it. The cost is that the server's address is public.
- **A virtual machine, not App Service** (decided 28 December 2026). A Basic App Service plan (one core, 1.75 GB) has the capacity and supports WebSockets, a persistent folder and free certificates, with less upkeep. Three things count against it for real matches: [TLS ends at Microsoft's front end](https://learn.microsoft.com/en-us/azure/app-service/configure-custom-container), not in our server; its persistent folder is [a network share that cannot lock files](https://learn.microsoft.com/en-us/azure/app-service/faq-app-service-linux), and every action is saved before it is confirmed; and a restart after a configuration change can briefly run two copies, while a match must live in one. The cost of a virtual machine is that we keep it updated ourselves: automatic security updates, key-only sign-in, and only the needed ports open.
- **Capacity:** the engine and card data took 105 MB of memory before any match, and each match in progress about 0.3 MB. A command, including both players' views, took about 25 ms of processor time on the development machine (12 recorded games). Processor time, not memory, sets the limit; the load test finds the real figure.
- Azure Container Apps does not suit this: a match must live in exactly one process, and [replica counts there are a target, not a guarantee](https://learn.microsoft.com/en-us/azure/container-apps/scale-app). Cloudflare Containers have [temporary disks by default](https://developers.cloudflare.com/containers/).
- Releases wait for matches in progress to finish: a match saved under another content version is not loaded.
- US West is a starting point. Move or add a region when it is known where players are.
- An Azure subscription and a domain on Cloudflare are available; no server has been created yet. Anything that adds cost is confirmed with the owners first.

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
4. Accounts and invitations (#1720); reconnection, claims and recordings (#1721)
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
- The size of the virtual machine (first estimate: 2 processors, 4 GB), and who can deploy.
- How long recordings are kept on the server.
- How long a match is kept when both players leave.
- An outside review of the cryptography before public play.
