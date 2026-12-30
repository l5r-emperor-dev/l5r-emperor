using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using L5R.Core;
using L5R.Server;

/// <summary>Issue #1764: the server's side of telling versions apart.</summary>
internal static class VersionTests
{
    private const int Now = Protocol.Version;
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }

    /// <summary>What the server answers a game that says these versions; null leaves the header out.</summary>
    private static async Task<(int Status, string? Code, string? Message)> Ask(TestServer server, string path, int? protocol, string? content)
    {
        using var http = new HttpClient { BaseAddress = server.Http.BaseAddress };
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        if (protocol is not null) request.Headers.Add(OnlineVersion.ProtocolHeader, protocol.ToString());
        if (content is not null) request.Headers.Add(OnlineVersion.ContentHeader, content);
        using var response = await http.SendAsync(request);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        return response.IsSuccessStatusCode ? ((int)response.StatusCode, null, null)
            : ((int)response.StatusCode, body.GetProperty("error").GetProperty("code").GetString(), body.GetProperty("error").GetProperty("message").GetString());
    }

    public static async Task Seats()
    {
        var storage = Path.Combine(Path.GetTempPath(), "l5r-server-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            await using var server = await TestServer.StartAsync(storage, versions: new ServerVersions(Now + 2, Now, Protocol.ContentVersion));
            var refused = new (int? Protocol, string? Content, int Status, string Code)[]
            {
                (Now - 1, Protocol.ContentVersion, 426, "game_too_old"), (Now + 3, Protocol.ContentVersion, 426, "server_too_old"),
                (Now + 2, "other-content", 426, "version_mismatch"), (Now, "older-content", 426, "game_too_old"), (null, null, 503, "game_too_old")
            };
            foreach (var game in refused)
            {
                var answer = await Ask(server, "/rooms", game.Protocol, game.Content);
                Check((answer.Status, answer.Code) == (game.Status, game.Code), $"Version {game.Protocol} with {game.Content}: {answer}, expected {game.Status} {game.Code}.");
                Check(answer.Message == OnlineVersion.Message(OnlineVersion.FromCode(game.Code)!.Value), "The answer is written for the player.");
            }
            Check(!Directory.EnumerateFiles(storage, "*.room.json").Any(), "A refused game opens no room.");

            var host = await server.CreateAsync();
            foreach (var game in refused) Check((await Ask(server, $"/rooms/{host.RoomCode}/join", game.Protocol, game.Content)).Code == game.Code, "The same game is refused when it joins.");
            var guest = await server.JoinAsync(host.RoomCode); // the test server's own requests say version Now, two behind
            Check(guest.PlayerId == 1, "The refused games left the seat free, and an older game that is accepted takes it.");
            using var socket = await server.ConnectAsync(host);
            Check(socket.State == System.Net.WebSockets.WebSocketState.Open, "Its hello is accepted as well.");
        }
        finally { if (Directory.Exists(storage)) Directory.Delete(storage, true); }
    }

    public static async Task Health()
    {
        await using var server = await TestServer.StartAsync();
        var health = await server.Http.GetFromJsonAsync<JsonElement>("/health");
        Check(health.GetProperty("protocolVersion").GetInt32() == Now && health.GetProperty("oldestProtocolVersion").GetInt32() == OnlineVersion.OldestAccepted && health.GetProperty("contentVersion").GetString() == Protocol.ContentVersion, "The versions are there.");
        Check(health.GetProperty("commit").GetString() == BuildInfo.Current.Commit && health.TryGetProperty("localChanges", out _) && health.TryGetProperty("buildDate", out _), "So is the build.");
        Check(health.EnumerateObject().Select(p => p.Name).Order().SequenceEqual(["buildDate", "commit", "contentVersion", "localChanges", "oldestProtocolVersion", "protocolVersion", "refereeId", "status"]), "And nothing else.");
        Check(OnlineVersion.OldestAccepted <= Now, "The oldest accepted version is not newer than the current one.");
    }
}
