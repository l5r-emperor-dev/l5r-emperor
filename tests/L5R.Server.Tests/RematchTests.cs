using System.Net.Http.Json;
using System.Text.Json;
using L5R.Core;
using L5R.Server;

/// <summary>Issue #1759: matches between the players' own decks, and rematches in the same room.</summary>
static class RematchTests
{
    private static readonly Deck Crane = CustomPractice.Preset("Crane"), Lion = CustomPractice.Preset("Lion");

    public static async Task OwnDecks()
    {
        var storage = Path.Combine(Path.GetTempPath(), "l5r-server-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            string[] devices = [SealedConnection.NewKey(), SealedConnection.NewKey()];
            SeatReservation host, guest;
            await using (var server = await TestServer.StartAsync(storage))
            {
                using (var fixedDevice = await server.Http.PostAsync("/rooms?scenario=" + CustomPractice.Scenario, null)) Check((int)fixedDevice.StatusCode == 403, "Decks are never sent over an unsealed connection.");
                host = await Room(server, devices[0]);
                guest = await SealedConnectionTests.Reserve(server, SealedConnection.KeyId(devices[1]), host.RoomCode);
                using var one = await Enter(server, host, devices[0]); using var two = await Enter(server, guest, devices[1]);

                await one.Send(new ClientDeck("deck", 1, Crane with { Entries = [new("No Such Card", 1), .. Crane.Entries] }));
                Check(await one.Error() == "deck_not_ready", "A deck the rules refuse is refused.");
                await one.Send(new ClientDeck("deck", 1, Crane));
                var deal = await two.Read("deal", d => d.GetProperty("deckCommitments")[0].ValueKind == JsonValueKind.String);
                Check(deal.GetProperty("deckCommitments")[1].ValueKind == JsonValueKind.Null, "The connection stayed, and the other deck is still to come.");
                Check(!two.HeardSoFar.Contains(Crane.Entries[^1].Name, StringComparison.Ordinal), "The opponent learns that a deck was chosen, not what is in it.");
            }
            await using (var server = await TestServer.StartAsync(storage))
            {
                using var one = await Enter(server, host, devices[0]); using var two = await Enter(server, guest, devices[1]);
                await two.Send(new ClientDeck("deck", 1, Lion));
                var deal = await one.Read("deal", BothDecks);
                await one.Send(new ClientDeck("deck", 1, Lion)); // too late: both have chosen
                Check(deal.GetProperty("deckCommitments")[0].GetString() == FairDeal.DeckCommitment(host.RoomCode, 0, Crane, deal.GetProperty("deckSalt").GetBytesFromBase64()), "A player can check that the server kept their deck, across a restart.");
                await Task.WhenAll(one.Reveal(), two.Reveal());
                var state = await one.Read("state");
                var room = (await new RoomStore(storage).LoadAllAsync()).Single();
                var expected = MatchEngine.CreateKeyedMatch(room.MatchKey!, Crane, Lion);
                Check(Hand(state, 0).SequenceEqual(expected.State.Players[0].Hand.Select(id => expected.State.Cards[id].DefinitionId)), "The cards are dealt from the two decks that were chosen, with the shared key.");
                var problem = new SealedTable(host.RoomCode, 0).Problem(state.GetProperty("seals").Deserialize<DeckSeal[]>(Protocol.Json), state.GetProperty("openings").Deserialize<CardOpening[]>(Protocol.Json), state.GetProperty("view"));
                Check(problem is null, "Every card shown is proved: " + problem);
                string[] commitments = [.. deal.GetProperty("deckCommitments").EnumerateArray().Select(c => c.GetString()!)];
                Check(room.MatchKey!.SequenceEqual(FairDeal.MatchKey(host.RoomCode, CustomPractice.Scenario, room.Deal!.Secret, [one.Value, two.Value], commitments)), "Both deck commitments are part of the key.");
            }
        }
        finally { if (Directory.Exists(storage)) Directory.Delete(storage, recursive: true); }
    }

    public static async Task Offers()
    {
        var storage = Path.Combine(Path.GetTempPath(), "l5r-server-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            string[] devices = [SealedConnection.NewKey(), SealedConnection.NewKey()];
            SeatReservation host, guest;
            byte[] firstKey;
            await using (var server = await TestServer.StartAsync(storage))
            {
                host = await Room(server, devices[0]);
                guest = await SealedConnectionTests.Reserve(server, SealedConnection.KeyId(devices[1]), host.RoomCode);
                using var one = await Enter(server, host, devices[0], "Ann\u202e\n"); using var two = await Enter(server, guest, devices[1], new string('B', 60));
                await one.Send(new ClientDeck("deck", 1, Crane)); await two.Send(new ClientDeck("deck", 1, Lion));
                await Task.WhenAll(one.Read("deal", BothDecks), two.Read("deal", BothDecks));
                await Task.WhenAll(one.Reveal(), two.Reveal());
                await one.Read("state");

                await one.Send(new ClientRematch("rematch", 1, Rematch.Same)); // while the game is being played
                await one.Concede();
                await two.Read("state", s => s.GetProperty("view").GetProperty("winnerId").ValueKind == JsonValueKind.Number);
                firstKey = (await new RoomStore(storage).LoadAllAsync()).Single().MatchKey!;

                await two.Send(new ClientRematch("rematch", 1, Rematch.Same));
                var room = await one.Read("room", r => Offer(r, 1) == Rematch.Same);
                Check(Offer(room, 0) is null, "An offer made before the game was over does not count.");
                Check(room.GetProperty("names")[0].GetString() == "Ann" && room.GetProperty("names")[1].GetString() == new string('B', 24), "Names arrive as one short line of ordinary characters.");
                await two.Send(new ClientRematch("rematch", 1, Rematch.NewDeck));
                await one.Read("room", r => Offer(r, 1) == Rematch.NewDeck);
                await one.Send(new ClientRematch("rematch", 1, Rematch.Decline, Declines: Rematch.Same)); // answers the offer that has since changed
                await one.Send(new ClientRematch("rematch", 1, Rematch.Same));
                room = await two.Read("room", r => Offer(r, 0) == Rematch.Same);
                Check(Offer(room, 1) == Rematch.NewDeck, "Declining an old offer does not touch the new one, and two different offers start nothing.");
                await one.Send(new ClientRematch("rematch", 1, Rematch.Decline, Declines: Rematch.NewDeck));
                room = await two.Read("room", r => r.GetProperty("declinedBy").ValueKind == JsonValueKind.Number);
                Check(room.GetProperty("declinedBy").GetInt32() == 0 && Offer(room, 1) is null && Offer(room, 0) == Rematch.Same, "The player who offered is told that it was declined.");

                await two.Send(new ClientRematch("rematch", 1, Rematch.Same)); // accepts
                await two.Send(new ClientRematch("rematch", 1, Rematch.NewDeck)); // a second click, too late to matter
                foreach (var player in new[] { one, two })
                {
                    var deal = await player.Read("deal", d => d.GetProperty("game").GetInt32() == 2);
                    Check(BothDecks(deal) && deal.GetProperty("commitments")[0].ValueKind == JsonValueKind.Null, "The next game keeps both decks and starts a new shuffle.");
                }
            }
            await using (var server = await TestServer.StartAsync(storage)) // the server restarts between the games
            {
                using var one = await Enter(server, host, devices[0], game: 2); using var two = await Enter(server, guest, devices[1], game: 2);
                await Task.WhenAll(one.Read("deal", FairDealTests.BothCommitted), two.Read("deal", FairDealTests.BothCommitted));
                await Task.WhenAll(one.Reveal(), two.Reveal());
                var state = await one.Read("state");
                Check(state.GetProperty("game").GetInt32() == 2 && state.GetProperty("view").GetProperty("winnerId").ValueKind == JsonValueKind.Null && state.GetProperty("eventsFrom").GetInt32() == 0, "The second game starts from its beginning.");
                var saved = (await new RoomStore(storage).LoadAllAsync()).Single();
                Check(!saved.MatchKey!.SequenceEqual(firstKey) && saved.Replay.Commands.Length == 0, "It has a key of its own and none of the first game's moves.");

                await two.Concede();
                await one.Read("state", s => s.GetProperty("view").GetProperty("winnerId").ValueKind == JsonValueKind.Number);
                await Task.WhenAll(one.Send(new ClientRematch("rematch", 2, Rematch.NewDeck)), two.Send(new ClientRematch("rematch", 2, Rematch.NewDeck))); // both at once
                foreach (var player in new[] { one, two })
                {
                    var deal = await player.Read("deal", d => d.GetProperty("game").GetInt32() == 3);
                    Check(deal.GetProperty("deckCommitments").EnumerateArray().All(d => d.ValueKind == JsonValueKind.Null), "New decks are chosen by both.");
                }
                await one.Send(new ClientLeave("leave"));
                Check((await two.Read("room", r => r.GetProperty("left")[0].GetBoolean())).GetProperty("connected")[0].GetBoolean(), "Leaving for good is told apart from a lost connection.");
            }
        }
        finally { if (Directory.Exists(storage)) Directory.Delete(storage, recursive: true); }
    }

    private static async Task<SeatReservation> Room(TestServer server, string device)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/rooms?scenario=" + CustomPractice.Scenario) { Headers = { { SealedConnection.DeviceHeader, SealedConnection.KeyId(device) } } };
        using var response = await server.Http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SeatReservation>(Protocol.Json))!;
    }

    private static async Task<SealedPlayer> Enter(TestServer server, SeatReservation seat, string device, string? name = null, int game = 1)
        => await SealedPlayer.Enter(server.Http.BaseAddress!.Port, seat, device, await SealedConnectionTests.RefereeId(server), name: name, game: game);

    private static bool BothDecks(JsonElement deal) => deal.GetProperty("deckCommitments").EnumerateArray().All(d => d.ValueKind == JsonValueKind.String) && (deal.GetProperty("game").GetInt32() > 1 || FairDealTests.BothCommitted(deal));
    private static string? Offer(JsonElement room, int player) => room.GetProperty("offers")[player].GetString();
    private static IEnumerable<string?> Hand(JsonElement state, int player) => state.GetProperty("view").GetProperty("players")[player].GetProperty("hand").EnumerateArray().Select(c => c.GetProperty("definition").GetProperty("id").GetString());
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
