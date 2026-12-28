using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Text;
using System.Text.Json;
using L5R.Core;
using L5R.Server;

/// <summary>Issue #1729: the connection that is encrypted up to the referee's own process.</summary>
static class SealedConnectionTests
{
    public static async Task PlaysUnreadably()
    {
        var storage = Path.Combine(Path.GetTempPath(), "l5r-server-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            string device = SealedConnection.NewKey(), refereeId;
            SeatReservation seat;
            await using (var server = await TestServer.StartAsync(storage))
            {
                refereeId = await RefereeId(server);
                seat = await Reserve(server, SealedConnection.KeyId(device));
                await using var wire = new Wiretap(server.Http.BaseAddress!.Port);
                var opponent = SealedConnection.NewKey();
                var other = await Reserve(server, SealedConnection.KeyId(opponent), seat.RoomCode);
                using (var first = await SealedPlayer.Enter(wire.Port, seat, device, refereeId))
                using (var second = await SealedPlayer.Enter(wire.Port, other, opponent, refereeId))
                {
                    await Task.WhenAll(first.Deal(), second.Deal());
                    Check((await first.Read("state")).GetRawText().Contains("\"hand\"", StringComparison.Ordinal), "The seat receives its table.");
                }
                var seen = wire.Seen();
                Check(seen.Contains("/sealed", StringComparison.Ordinal), "The wiretap sees the outer request.");
                Check(!seen.Contains("\"state\"", StringComparison.Ordinal) && !seen.Contains("\"hand\"", StringComparison.Ordinal), "No part of the table is readable on the wire.");

                // The same wiretap reads an unsealed seat, so the check above can fail.
                var plain = await server.CreateAsync();
                using var open = new ClientWebSocket();
                open.Options.SetRequestHeader("Authorization", "Bearer " + plain.SeatToken);
                await open.ConnectAsync(new Uri($"ws://127.0.0.1:{wire.Port}/rooms/{plain.RoomCode}/play"), CancellationToken.None);
                await FirstReply(open);
                Check(wire.Seen().Contains("\"hand\"", StringComparison.Ordinal), "The wiretap can read an unsealed table.");
            }
            await using (var restarted = await TestServer.StartAsync(storage))
            {
                Check(await RefereeId(restarted) == refereeId, "A local referee keeps its key.");
                using var player = await SealedPlayer.Enter(restarted.Http.BaseAddress!.Port, seat, device, refereeId);
                Check((await player.Read("state")).ValueKind == JsonValueKind.Object, "The seat still belongs to its device after a restart.");
            }
        }
        finally { if (Directory.Exists(storage)) Directory.Delete(storage, recursive: true); }
    }

    public static async Task Refusals()
    {
        var refereeKey = SealedConnection.NewKey();
        await using var server = await TestServer.StartAsync(refereeKey: refereeKey);
        var port = server.Http.BaseAddress!.Port;
        string device = SealedConnection.NewKey(), referee = SealedConnection.KeyId(refereeKey);
        Check(await RefereeId(server) == referee, "A hosted server uses the key it was given.");
        var seat = await Reserve(server, SealedConnection.KeyId(device));

        var falseReferee = false;
        try { using var socket = await Connect(port, seat, device, SealedConnection.KeyId(SealedConnection.NewKey())); }
        catch (AuthenticationException) { falseReferee = true; }
        Check(falseReferee, "A referee with another key is refused by the player.");

        // Under TLS 1.3 the player's end can finish before the referee has judged its key, so the refusal shows at the first reply at the latest.
        var stranger = false;
        try { using var socket = await Connect(port, seat, SealedConnection.NewKey(), referee); stranger = (await FirstReply(socket)).Length == 0; }
        catch (Exception e) when (e is AuthenticationException or IOException or WebSocketException) { stranger = true; }
        Check(stranger, "A stolen token with another device's key receives nothing.");

        Check(await UpgradeStatus(port, seat, "play") == HttpStatusCode.Forbidden, "A token without its key cannot play unsealed.");
        var unnamed = await server.CreateAsync();
        Check(await UpgradeStatus(port, unnamed, "play") == HttpStatusCode.Forbidden, "A hosted server never plays unsealed.");
        Check(await UpgradeStatus(port, unnamed, "sealed") == HttpStatusCode.Forbidden, "A seat without a device key has nothing to be sealed with.");
        await using (var local = await TestServer.StartAsync())
            Check(await UpgradeStatus(local.Http.BaseAddress!.Port, await local.CreateAsync(), "play", proxied: true) == HttpStatusCode.Forbidden, "A visitor through a proxy cannot play unsealed, although the proxy is on this computer.");
        using (var request = new HttpRequestMessage(HttpMethod.Post, "/rooms") { Headers = { { SealedConnection.DeviceHeader, "not-a-key" } } })
        using (var response = await server.Http.SendAsync(request)) Check(response.StatusCode == HttpStatusCode.BadRequest, "A malformed device id is refused.");

        using var genuine = await SealedPlayer.Enter(port, seat, device, referee);
        Check((await genuine.Read("deal")).ValueKind == JsonValueKind.Object, "The rightful device still plays after all the refusals.");
    }

    internal static async Task<string> RefereeId(TestServer server) => (await server.Http.GetFromJsonAsync<JsonElement>("/health")).GetProperty("refereeId").GetString()!;

    internal static async Task<SeatReservation> Reserve(TestServer server, string deviceId, string? room = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, room is null ? "/rooms" : $"/rooms/{room}/join") { Headers = { { SealedConnection.DeviceHeader, deviceId } } };
        using var response = await server.Http.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<SeatReservation>(Protocol.Json))!;
    }

    internal static async Task<WebSocket> Connect(int port, SeatReservation seat, string device, string refereeId)
    {
        var outer = new ClientWebSocket();
        outer.Options.SetRequestHeader("Authorization", "Bearer " + seat.SeatToken);
        await outer.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/rooms/{seat.RoomCode}/sealed"), CancellationToken.None);
        return await SealedConnection.ConnectAsync(outer, device, [refereeId], CancellationToken.None);
    }

    /// <summary>Says hello and returns the whole first message, or an empty text when the server closed instead.</summary>
    private static async Task<string> FirstReply(WebSocket socket)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await socket.SendAsync(JsonSerializer.SerializeToUtf8Bytes(new ClientHello("hello", Protocol.Version, Protocol.ContentVersion), Protocol.Json).AsMemory(), WebSocketMessageType.Text, true, timeout.Token);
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

    private static async Task<HttpStatusCode> UpgradeStatus(int port, SeatReservation seat, string path, bool proxied = false)
    {
        using var socket = new ClientWebSocket();
        socket.Options.CollectHttpResponseDetails = true;
        if (proxied) socket.Options.SetRequestHeader("X-Forwarded-For", "192.0.2.1");
        socket.Options.SetRequestHeader("Authorization", "Bearer " + seat.SeatToken);
        try { await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/rooms/{seat.RoomCode}/{path}"), CancellationToken.None); }
        catch (WebSocketException) { }
        return socket.HttpStatusCode;
    }

    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

    /// <summary>Passes a connection through unchanged and keeps every byte the server sent and the player sent.</summary>
    private sealed class Wiretap : IAsyncDisposable
    {
        private readonly TcpListener listener = new(IPAddress.Loopback, 0);
        private readonly MemoryStream seen = new();
        private readonly int target;
        public int Port { get; }

        public Wiretap(int target)
        {
            this.target = target;
            listener.Start();
            Port = ((IPEndPoint)listener.LocalEndpoint).Port;
            _ = Accept();
        }

        public string Seen() { lock (seen) return Encoding.Latin1.GetString(seen.ToArray()); }
        public ValueTask DisposeAsync() { listener.Stop(); return ValueTask.CompletedTask; }

        private async Task Accept()
        {
            try { while (true) _ = Relay(await listener.AcceptTcpClientAsync()); }
            catch (Exception e) when (e is SocketException or ObjectDisposedException) { }
        }

        private async Task Relay(TcpClient player)
        {
            using (player)
            using (var server = new TcpClient())
            {
                await server.ConnectAsync(IPAddress.Loopback, target);
                await Task.WhenAny(Copy(player.GetStream(), server.GetStream()), Copy(server.GetStream(), player.GetStream()));
            }
        }

        private async Task Copy(NetworkStream from, NetworkStream to)
        {
            var buffer = new byte[16384];
            try
            {
                while (await from.ReadAsync(buffer) is var count and > 0)
                {
                    lock (seen) seen.Write(buffer, 0, count);
                    await to.WriteAsync(buffer.AsMemory(0, count));
                }
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException) { }
        }
    }
}
