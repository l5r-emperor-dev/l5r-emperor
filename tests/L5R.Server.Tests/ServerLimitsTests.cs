using System.Net;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using L5R.Server;

/// <summary>Issue #1723: the limits that keep the hosting bill flat.</summary>
static class ServerLimitsTests
{
    public static async Task NewMatches()
    {
        await using (var full = await TestServer.StartAsync(settings: ["--L5R:MaxMatchesInPlay", "1"]))
        {
            var host = await full.CreateAsync();
            Check(await Refusal(full) == "server_full", "A full server refuses a new match.");
            await full.JoinAsync(host.RoomCode);
            using var socket = await full.ConnectAsync(host);
            Check((await Reply(socket)).Contains("\"state\"", StringComparison.Ordinal), "The match it already has goes on.");
        }
        await using (var spent = await TestServer.StartAsync(settings: ["--L5R:MaxSavesPerDay", "1"]))
        {
            var host = await spent.CreateAsync();
            Check(await Refusal(spent) == "daily_limit", "At the day's limit on saves, no new match.");
            await spent.JoinAsync(host.RoomCode); // the opponent of a match already begun is still let in
        }
        await using var talked = await TestServer.StartAsync(settings: ["--L5R:MaxBytesPerDay", "1"]);
        using (var socket = await talked.ConnectAsync(await talked.CreateAsync())) await Reply(socket);
        Check(await Refusal(talked) == "daily_limit", "At the day's limit on traffic, no new match.");
    }

    public static async Task Floods()
    {
        await using var server = await TestServer.StartAsync(settings: ["--L5R:MaxMessagesPerTenSeconds", "5", "--L5R:MaxConnectionsPerMinute", "3", "--L5R:BehindProxy", "true"]);
        var seat = await server.CreateAsync();
        using (var socket = await server.ConnectAsync(seat))
        {
            var cut = false;
            // Two windows' worth and more, in case a ten-second window ends in the middle.
            for (var i = 0; i < 15; i++) try { await socket.SendAsync("{}"u8.ToArray().AsMemory(), WebSocketMessageType.Text, true, CancellationToken.None); } catch (WebSocketException) { break; }
            try { while (await Reply(socket) is { Length: > 0 } message) cut |= message.Contains("too_many_messages", StringComparison.Ordinal); }
            catch (WebSocketException) { cut = true; }
            Check(cut, "A flood of messages ends the connection.");
        }

        // The front end's address is the same for everyone, so a limit on it would lock out every player at once.
        async Task<HttpStatusCode> Visit(string address)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/rooms/{seat.RoomCode}/play") { Headers = { { "X-Forwarded-For", address } } };
            using var response = await server.Http.SendAsync(request);
            return response.StatusCode;
        }
        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 8; i++) statuses.Add(await Visit("192.0.2.1"));
        Check(statuses.Contains(HttpStatusCode.TooManyRequests), "One address cannot keep connecting.");
        Check(await Visit("192.0.2.2") != HttpStatusCode.TooManyRequests, "Another visitor is not affected.");
        Check(await Visit("192.0.2.77, 192.0.2.1") == HttpStatusCode.TooManyRequests, "An invented address in front of the real one changes nothing.");
    }

    private static async Task<string?> Refusal(TestServer server)
    {
        using var response = await server.Http.PostAsync("/rooms", null);
        if (response.StatusCode != HttpStatusCode.ServiceUnavailable) return null;
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("error").GetProperty("code").GetString();
    }

    private static async Task<string> Reply(ClientWebSocket socket)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var message = new MemoryStream();
        var buffer = new byte[16384];
        while (true)
        {
            var part = await socket.ReceiveAsync(buffer.AsMemory(), timeout.Token);
            if (part.MessageType == WebSocketMessageType.Close) return "";
            message.Write(buffer, 0, part.Count);
            if (part.EndOfMessage) return Encoding.UTF8.GetString(message.ToArray());
        }
    }

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
