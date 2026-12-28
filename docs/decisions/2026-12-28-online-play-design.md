# Online play: design decisions

Status: accepted by Mendon, 28 December 2026. Issue #1716. Full design: [ONLINE_PLAY.md](../ONLINE_PLAY.md).

## Decided

- **One trusted referee server**, with sealed cards and signed orders so both players can check it. Encryption runs from each player to the referee, not player to player. Clients never hold the opponent's hidden cards.
- **Both players see everything after a match**, including both decks, so each client can verify the whole game.
- **Friends by invitation first.** Public matchmaking may follow. Players sign in.
- **US West** for now; where players are is not yet known.
- **Azure App Service (Basic B1, Linux, one instance) runs the referee.** Mendon first chose a virtual machine and changed this the same day because of its cost. The design adapts: a second TLS session inside the WebSocket so encryption still ends in our own server, moves saved as rows in Azure Table Storage, which also stops two copies of the server from running the same match.
- **The budget is $13 a month in total.** No added cost without agreement; the server enforces its own limits, because an Azure budget only warns. Online play should be able to go public later, and paying for more capacity is decided then.
- **After 5 minutes without a reconnect the opponent is given the option to win.** They may keep waiting.
- **A compact order format of our own**, small defined orders with no images or other large content on the wire.
- **Reaction pauses that hide whether a player holds a reaction are on by default.**

## Proposed in the design and accepted with it

- Short drops add up towards the 5 minutes; server outages do not count.
- Yuzu's isolation, supervision and back-pressure are built in .NET. Erlang is not added.
- Online matches get a new secure shuffle. Practice games, saves and the practice replay format are unchanged.

## Replaces

The first plan (#880): no accounts, public queue by default, password rooms, a 15-minute window ending with no result, and a rented server behind Caddy.
