using System.Collections.Generic;
using System.Linq;
using System.Net;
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
        if (response.IsSuccessStatusCode) return ((int)response.StatusCode, null, null);
        var error = (await Wire.Body<ErrorMessage>(response)).Error;
        return ((int)response.StatusCode, error.Code, error.Message);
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
            Check(!Directory.EnumerateFiles(storage, "*.room").Any(), "A refused game opens no room.");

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
        var said = await server.Http.GetByteArrayAsync("/health"); var health = ServerReport.From(said)!;
        Check(health.Protocol == Now && health.OldestProtocol == OnlineVersion.OldestAccepted && health.Content == Protocol.ContentVersion, "The versions are there.");
        Check((health.Commit, health.LocalChanges, health.Date) == (BuildInfo.Current.Commit, BuildInfo.Current.LocalChanges, BuildInfo.Current.Date), "So is the build.");
        Check(said.Length == 70 + Protocol.ContentVersion.Length, "And nothing else.");
        // Games already installed read this layout, so these bytes may never change.
        var report = new ServerReport(7, 6, "content", new string('a', 64), new string('b', 40), true, new DateOnly(2026, 12, 30));
        Check(Convert.ToHexStringLower(report.ToBytes()) == "4c3552010000000700000006" + new string('a', 64) + new string('b', 40) + "02000b4a8b07" + "636f6e74656e74", "The layout of /health is fixed: " + Convert.ToHexStringLower(report.ToBytes()));
        Check(ServerReport.From([.. report.ToBytes(), 1, 2, 3]) == report && ServerReport.From(report.ToBytes().AsSpan(..^1)) is null && ServerReport.From("{\"status\":\"ok\"}"u8) is null, "Later additions are ignored, and anything else is no report.");
        var unknown = report with { Commit = null, LocalChanges = null, Date = null }; Check(ServerReport.From(unknown.ToBytes()) == unknown, "What the build could not tell reads as unknown.");
        Check(OnlineVersion.OldestAccepted <= Now, "The oldest accepted version is not newer than the current one.");
    }
}
