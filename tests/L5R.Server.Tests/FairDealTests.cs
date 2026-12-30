using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using L5R.Core;
using L5R.Server;

/// <summary>Issue #1717: the deal both players take part in.</summary>
static class FairDealTests
{
    public static async Task Deals()
    {
        var storage = Path.Combine(Path.GetTempPath(), "l5r-server-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            string[] devices = [SealedConnection.NewKey(), SealedConnection.NewKey()];
            SeatReservation[] seats;
            string commitments;
            await using (var server = await TestServer.StartAsync(storage))
            {
                seats = [await SealedConnectionTests.Reserve(server, SealedConnection.KeyId(devices[0])), null!];
                using var first = await Enter(server, seats[0], devices[0]);
                Check((await first.Read("deal")).GetProperty("commitments")[1].ValueKind == JsonValueKind.Null, "The first player waits for the second.");
                seats[1] = await SealedConnectionTests.Reserve(server, SealedConnection.KeyId(devices[1]), seats[0].RoomCode.ToLowerInvariant());
                Check(seats[1].RoomCode == seats[0].RoomCode, "A room code typed in lower case joins the room under its own code.");
                using var second = await Enter(server, seats[1], devices[1]);
                var deal = await second.Read("deal", BothCommitted);
                commitments = deal.GetProperty("refereeCommitment").GetString() + deal.GetProperty("commitments").GetRawText();
                await first.Reveal();
                await first.Command(); // answered after the reveal has been dealt with
                Check((await first.Read("commandResult")).GetProperty("error").GetProperty("code").GetString() == "waiting_for_opponent", "There is no table yet.");
                Check(!second.HeardSoFar.Contains(Convert.ToBase64String(first.Value), StringComparison.Ordinal), "The second player is not shown the first one's value.");
            }
            await using (var server = await TestServer.StartAsync(storage))
            {
                using var first = await Enter(server, seats[0], devices[0]);
                using var second = await Enter(server, seats[1], devices[1]);
                var deal = await second.Read("deal");
                Check(deal.GetProperty("refereeCommitment").GetString() + deal.GetProperty("commitments").GetRawText() == commitments, "The commitments survive the restart.");
                Check(deal.GetProperty("values").ValueKind == JsonValueKind.Null, "The values are still hidden.");
                await second.Reveal();
                deal = await first.Read("deal", d => d.GetProperty("values").ValueKind == JsonValueKind.Array);
                Check(deal.GetProperty("values")[1].GetBytesFromBase64().SequenceEqual(second.Value), "Afterwards each player sees both values.");
                var state = await first.Read("state");

                var room = (await new RoomStore(storage).LoadAllAsync()).Single();
                Check(FairDeal.Opens(deal.GetProperty("refereeCommitment").GetString(), room.RoomCode, FairDeal.Referee, room.Deal!.Secret), "The server used the value it had committed to.");
                Check(!(first.HeardSoFar + second.HeardSoFar).Contains(Convert.ToBase64String(room.Deal.Secret), StringComparison.Ordinal), "The server's value stays secret during the match.");
                var expected = MatchEngine.CreateKeyedMatch("starter", FairDeal.MatchKey(room.RoomCode, "starter", room.Deal.Secret, [first.Value, second.Value]));
                Check(state.GetProperty("view").GetProperty("players")[0].GetProperty("hand").EnumerateArray().Select(c => c.GetProperty("definition").GetProperty("id").GetString()).SequenceEqual(expected.State.Players[0].Hand.Select(id => expected.State.Cards[id].DefinitionId)), "The hand is the one the three values deal.");
                Check(new SealedTable(room.RoomCode, 0).Problem(state.GetProperty("seals").Deserialize<DeckSeal[]>(Protocol.Json), state.GetProperty("openings").Deserialize<CardOpening[]>(Protocol.Json), state.GetProperty("view")) is null, "Every card shown is proved.");
                Check(!System.Text.RegularExpressions.Regex.IsMatch(first.HeardSoFar + second.HeardSoFar, @"card-\d{4}"), "The engine's own card numbers never leave the server.");
            }
        }
        finally { if (Directory.Exists(storage)) Directory.Delete(storage, recursive: true); }
    }

    public static async Task Refusals()
    {
        await using var server = await TestServer.StartAsync();
        string device = SealedConnection.NewKey(), other = SealedConnection.NewKey();
        var seat = await SealedConnectionTests.Reserve(server, SealedConnection.KeyId(device));

        using (var silent = await Enter(server, seat, device, commitment: ""))
            Check(await silent.Error() == "deal_commitment", "A player must commit.");
        using (var first = await Enter(server, seat, device))
        {
            await first.Read("deal");
            await first.Reveal();
            Check(await first.Error() == "deal_too_early", "Nobody reveals before both have committed.");
        }
        using (var changed = await Enter(server, seat, device, commitment: FairDeal.Commitment(seat.RoomCode, 0, FairDeal.NewSecret())))
            Check(await changed.Error() == "deal_commitment", "A commitment cannot be changed by reconnecting.");
        using (var response = await server.Http.PostAsync($"/rooms/{seat.RoomCode}/join", null))
            Check((int)response.StatusCode == 403, "The opponent needs a device key too.");

        var opponent = await SealedConnectionTests.Reserve(server, SealedConnection.KeyId(other), seat.RoomCode);
        using var host = await Enter(server, seat, device);
        using (var liar = await Enter(server, opponent, other))
        {
            await liar.Read("deal");
            await liar.Reveal(FairDeal.NewSecret());
            Check(await liar.Error() == "deal_mismatch", "A value that does not match its commitment is refused.");
        }
        using var honest = await Enter(server, opponent, other);
        await Task.WhenAll(host.Deal(), honest.Deal());
        await host.Read("state");
    }

    internal static bool BothCommitted(JsonElement deal) => deal.GetProperty("commitments").EnumerateArray().All(c => c.ValueKind == JsonValueKind.String);

    private static async Task<SealedPlayer> Enter(TestServer server, SeatReservation seat, string device, string? commitment = null)
        => await SealedPlayer.Enter(server.Http.BaseAddress!.Port, seat, device, await SealedConnectionTests.RefereeId(server), commitment);

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}

/// <summary>A sealed seat played by hand.</summary>
sealed class SealedPlayer(WebSocket socket, byte[] value, int game) : IDisposable
{
    private readonly StringBuilder heard = new();
    public byte[] Value => value;
    public string HeardSoFar => heard.ToString();

    public static async Task<SealedPlayer> Enter(int port, SeatReservation seat, string device, string refereeId, string? commitment = null, string? name = null, int game = 1)
    {
        var match = FairDeal.MatchName(seat.RoomCode, game);
        var value = FairDeal.PlayerValue(device, match, seat.PlayerId);
        var player = new SealedPlayer(await SealedConnectionTests.Connect(port, seat, device, refereeId), value, game);
        await player.Send(new ClientHello("hello", Protocol.Version, Protocol.ContentVersion, PlayerName: name));
        await player.Send(new ClientCommit("commit", game, commitment ?? FairDeal.Commitment(match, seat.PlayerId, value)));
        return player;
    }

    /// <summary>Waits for both commitments, then reveals.</summary>
    public async Task Deal()
    {
        await Read("deal", d => d.GetProperty("commitments").EnumerateArray().All(c => c.ValueKind == JsonValueKind.String));
        await Reveal();
    }

    public Task Reveal(byte[]? instead = null) => Send(new ClientReveal("reveal", game, instead ?? value));
    public Task Command() => Send(new CommandEnvelope("command", Guid.NewGuid().ToString(), 0, new WireGameCommand("pass")));
    public Task Concede() => Send(new CommandEnvelope("command", Guid.NewGuid().ToString(), 0, new WireGameCommand("concede")));
    public async Task<string?> Error() => (await Read("error")).GetProperty("error").GetProperty("code").GetString();
    public Task Send<T>(T message) => socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(message, Protocol.Json), WebSocketMessageType.Text, true, CancellationToken.None);

    public async Task<JsonElement> Read(string type, Func<JsonElement, bool>? wanted = null)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var buffer = new byte[16384];
        while (true)
        {
            using var bytes = new MemoryStream();
            ValueWebSocketReceiveResult part;
            do
            {
                part = await socket.ReceiveAsync(buffer.AsMemory(), timeout.Token);
                if (part.MessageType == WebSocketMessageType.Close) throw new InvalidOperationException($"The server closed instead of sending '{type}'.");
                bytes.Write(buffer, 0, part.Count);
            } while (!part.EndOfMessage);
            heard.Append(Encoding.UTF8.GetString(bytes.ToArray()));
            var message = JsonSerializer.Deserialize<JsonElement>(bytes.ToArray());
            if (message.GetProperty("type").GetString() == type && (wanted is null || wanted(message))) return message;
        }
    }

    public void Dispose() => socket.Dispose();
}
