---
name: online-message-review
description: Add, change or review anything the L5R Emperor game and server say to each other, so that it stays small on the wire, keeps hidden information hidden and works between installed versions. Use when a message, field, command, HTTP answer or online feature is added or changed, or when the online traffic, contract or word-list check fails.
---

# Online message review

Everything between the game and the server goes through one form, `OnlineCodec` (`docs/decisions/2026-12-30-compact-online-format.md`). A new field or message is compact without code of its own; this recipe covers what the form cannot do by itself. Follow AGENTS.md for the issue, branch, handoff and merge.

## Before writing it

1. **Is it needed on the wire?** Do not send what the other end already has or can work out from what it was sent: card text, names, prices the view already shows, a second copy of a list. Legality, Gold and hidden state stay with the engine.
2. **Who may see it?** Name the players who may know the value at that moment. The server takes hidden information out of the view first and writes the message second. Never move that step after the writing, never write one message for both players, and never let a size, an order or an error text depend on something hidden. A card is named by its outside number (`NamesOutside`).
3. **Never trade security for size.** No general compression (its sizes follow the content), no smaller padding, no shorter hashes, salts or proofs, nothing outside the sealed connection, no names, tokens or device details in addresses, headers, logs or `/health`.

## Writing it

- Make a message a record whose first parameter is `Type`, in `src/L5R.Server/Protocol.cs`, and the game's side a record in `Outgoing` (`MatchSession.cs`). Send it with `ClientConnection.SendAsync` or `MatchSession.Send`. An HTTP answer uses `OnlineCodec.Pack`. Nothing is sent as JSON or free text.
- Prefer whole numbers, enums and yes/no to text, a card's number to its description, and bytes (`byte[]`) to base64. Reuse one word for one meaning.
- Keep a list in the same order from one message to the next, and add at the end: what has not changed or moved costs nothing, and a list in a new order each time is sent again.
- Send when something happens, not on a timer. One message with three fields is smaller than three messages.
- `/health` (`ServerReport`) is read by every version ever installed. Its bytes never change; something new may only follow after the end.

## Checking it

1. `dotnet run -c Release --project tests/L5R.Client.Transport.Tests`: the contract check names every changed field and what it means for installed games. Raise `MatchEngine.ProtocolVersion`, decide `OnlineVersion.OldestAccepted`, then add `-- --record-online-contract`.
2. A new message needs an example in `OnlineTraffic.Samples`. `dotnet run -c Release --project tests/L5R.Server.Tests` compares every kind of message with `online-traffic.txt` and lists the texts still spelled out in full.
3. If something grew, make it smaller before recording it: remove it, turn text into a number, keep its order, or add its fixed texts to `src/L5R.Core/OnlineWords.txt`. Words are only added at the end, in a new online version, with the `# version` line the check prints. Never put a player's text, a deck name or anything from one match in the list.
4. Growth that stays: `-- --record-online-traffic`, and give the reason and the old and new sizes in the pull request. Do not raise `OnlineTraffic.Allowed` to get past the check.
5. Run the tests that watch hidden information: `FairDealTests`, `SealedConnectionTests` and the desync soak in the server tests, and `sealed-decks` and `online-codec` in the Core tests. For a new kind of hidden information add a case that fails when it leaks.
6. Before a server update: `bash tools/check-released-game.sh`. The last released game must play a whole match on the new server, or say that it is out of date when that is intended.

Done when all of these pass, the sizes before and after are in the pull request, and it says who may see each new value. An online version that shuts older games out needs the server and the games updated together: say so in the pull request, and update the server only with Mendon's approval.
