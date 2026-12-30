using System.Collections.Concurrent;
using System.Text.Json;
using L5R.Client;
using L5R.Core;
using L5R.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

/// <summary>Issue #1764: what the game does when it and the server are different versions, against real servers and stand-ins for older ones.</summary>
internal static class VersionTests
{
    private const int Now = MatchEngine.ProtocolVersion;
    private static void Check(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static async Task Until(Func<bool> condition, string what)
    {
        for (var waited = System.Diagnostics.Stopwatch.StartNew(); waited.Elapsed.TotalSeconds < 10; await Task.Delay(20)) if (condition()) return;
        throw new TimeoutException("Did not happen: " + what);
    }
    private static async Task<VersionFit?> Refused(Func<Task> attempt) { try { await attempt(); return null; } catch (VersionException e) { Check(e.Message == OnlineVersion.Message(e.Fit), "The message is the player's."); return e.Fit; } }

    private static async Task Serve(ServerVersions? versions, Func<string, string, Task> test)
    {
        var storage = Path.Combine(Path.GetTempPath(), "l5r-client-versions-" + Guid.NewGuid().ToString("N"));
        var app = await ServerApplication.BuildAsync(["--urls", "http://127.0.0.1:0", "--L5R:StoragePath", storage, "--Logging:LogLevel:Default", "Critical", "--Logging:LogLevel:L5R.Server.RoomManager", "Warning"], null, versions);
        try { await app.StartAsync(); await test(app.Urls.Single(), storage); }
        finally { MatchSession.HealthForTests = null; await app.StopAsync(); await app.DisposeAsync(); if (Directory.Exists(storage)) Directory.Delete(storage, true); }
    }

    public static void OptionsArriveWhole()
    {
        var view = MatchEngine.CreateDuelDemo().GetView(1);
        var command = new GameCommand("useAbility", 1, view.Version, CardId: "a", TargetId: "b", AbilityId: "x");
        var option = new ActionOption("useAbility", "Move", true, null, command, "a", ["b"], MoveTo: MoveSpec.Home, ChoiceLabel: "Copy it", Default: true, NewTarget: true,
            Focus: new("Select your moving Personality", "moving", "Personality", [new("b", true, command)]), ControlRefusals: new() { ["b"] = "Loyal" }, Assignment: new(["a"], [new("a", [2], ["b"])]));
        var json = Wire.Text(AvailableAction.FromCore(option));
        Check(!json.Contains("playerId", StringComparison.Ordinal) && !json.Contains("expectedVersion", StringComparison.Ordinal), "A command on the wire names no player and no version.");
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        var arrived = MatchSession.Bind([Wire.Cross<AvailableAction, ActionOption>(AvailableAction.FromCore(option))], view)[0];
        Check(JsonSerializer.Serialize(arrived, web) == JsonSerializer.Serialize(option, web), "The table has the option exactly as Practice does.");
    }

    public static Task CreateAndJoin() => Serve(new(Now + 1, Now, MatchEngine.ContentVersion), async (url, storage) =>
    {
        int Rooms() => Directory.EnumerateFiles(storage, "*.room").Count();
        MatchSession Game(int version, List<string> heard)
        {
            var game = new MatchSession { Version = (version, MatchEngine.ContentVersion) };
            game.SeatCreated += (_, _) => heard.Add("seat"); game.UpdateAvailable += () => heard.Add("update"); game.VersionRefused += () => heard.Add("refused");
            return game;
        }
        // Whatever a game asks, /health seems to fit it, so it is the server that refuses.
        Func<ServerReport, ServerReport>? hideFrom = said => said with { Protocol = 99, OldestProtocol = 1 };
        List<string> hostHeard = [], guestHeard = [], heard = [];
        using var old = Game(Now - 1, heard); using var ahead = Game(Now + 2, heard);
        foreach (var checkedFirst in new[] { true, false })
        {
            // The second time /health hides the difference, so it is the server that refuses.
            MatchSession.HealthForTests = checkedFirst ? null : hideFrom;
            Check(await Refused(() => old.CreateOrJoin(url, null)) == VersionFit.GameTooOld && old.VersionProblem == VersionFit.GameTooOld, "A game that is too old is told to update.");
            Check(await Refused(() => ahead.CreateOrJoin(url, null)) == VersionFit.ServerTooOld && ahead.VersionProblem == VersionFit.ServerTooOld, "A newer game is told that the server is behind.");
        }
        Check(Rooms() == 0 && !heard.Contains("seat") && heard.Count(h => h == "refused") == 4 && !old.Online, "Nobody took a seat and no room was opened.");
        MatchSession.HealthForTests = null;

        using var host = Game(Now, hostHeard); using var guest = Game(Now, guestHeard);
        await host.CreateOrJoin(url, null); var code = host.Seat!.RoomCode;
        foreach (var hide in new[] { null, hideFrom })
        {
            MatchSession.HealthForTests = hide;
            Check(await Refused(() => old.CreateOrJoin(url, code)) == VersionFit.GameTooOld, "The old game cannot join either.");
        }
        MatchSession.HealthForTests = null;
        await guest.CreateOrJoin(url, code);
        await Until(() => host.Snapshot is not null && guest.Snapshot is not null, "the room was still open, and the match begins");
        Check(hostHeard.Contains("update") && guestHeard.Contains("update") && host.VersionProblem is null && !hostHeard.Contains("refused"), "An older game that is accepted plays, and hears that there is an update.");
    });

    public static async Task OlderServers()
    {
        var posts = 0; var health = Array.Empty<byte>();
        var builder = WebApplication.CreateSlimBuilder(); builder.WebHost.UseUrls("http://127.0.0.1:0"); builder.Logging.ClearProviders();
        await using var fake = builder.Build();
        fake.Map("/health", () => Results.Bytes(health));
        fake.Map("/rooms", () => { posts++; return Results.StatusCode(418); });
        await fake.StartAsync(); var url = fake.Urls.Single();
        byte[] Says(int version, string content) => new ServerReport(version, version, content, SealedConnection.KeyId(SealedConnection.NewKey())).ToBytes();
        using var game = new MatchSession();
        foreach (var (version, content, expected) in new[] { (Now - 1, MatchEngine.ContentVersion, VersionFit.ServerTooOld), (Now + 1, MatchEngine.ContentVersion, VersionFit.GameTooOld), (Now, "other", VersionFit.Different) })
        {
            health = Says(version, content);
            Check(await Refused(() => game.CreateOrJoin(url, null)) == expected, $"Server {version} with {content} gives {expected}.");
        }
        Check(posts == 0, "Nothing was asked of a server that does not fit.");
        health = Says(Now, MatchEngine.ContentVersion);
        Check(await Refused(async () => { try { await game.CreateOrJoin(url, null); } catch (InvalidOperationException e) when (e is not VersionException) { } }) is null && posts == 1 && game.VersionProblem is null, "The same versions go on to the room.");
        await fake.StopAsync();
    }

    /// <summary>Issue #1754: a line that is cut while the two ends are still proving who they are is tried once more, and only once.</summary>
    public static Task CutLines() => Serve(null, async (url, storage) =>
    {
        foreach (var (cuts, joins) in new[] { (1, true), (2, false) })
        {
            var target = new Uri(url); var left = cuts; var tried = 0;
            using var relay = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0); relay.Start();
            var port = ((System.Net.IPEndPoint)relay.LocalEndpoint).Port;
            _ = Task.Run(async () =>
            {
                try { while (true) _ = Carry(await relay.AcceptTcpClientAsync()); }
                catch (Exception e) when (e is System.Net.Sockets.SocketException or ObjectDisposedException or InvalidOperationException) { }
            });
            async Task Carry(System.Net.Sockets.TcpClient client)
            {
                using var held = client; using var server = new System.Net.Sockets.TcpClient();
                try
                {
                    await server.ConnectAsync(target.Host, target.Port);
                    var (near, far) = (client.GetStream(), server.GetStream()); var buffer = new byte[8192];
                    var read = await near.ReadAsync(buffer); await far.WriteAsync(buffer.AsMemory(0, read));
                    if (System.Text.Encoding.ASCII.GetString(buffer, 0, read).Contains("/sealed", StringComparison.Ordinal) && Interlocked.Increment(ref tried) > 0 && Interlocked.Decrement(ref left) >= 0)
                    {
                        read = await far.ReadAsync(buffer); await near.WriteAsync(buffer.AsMemory(0, read)); // the server agrees to the connection, and then the line is cut
                        return;
                    }
                    await Task.WhenAny(near.CopyToAsync(far), far.CopyToAsync(near));
                }
                catch (IOException) { }
            }
            using var game = new MatchSession(); Exception? problem = null;
            try { await game.CreateOrJoin($"http://127.0.0.1:{port}", null); }
            catch (Exception e) { problem = e; }
            Check(game.Connected == joins && problem is null == joins && tried == 2, $"After {cuts} cut(s) the game {(joins ? "is in the room" : "says so and stops")}; it tried {tried} times. {problem?.Message}");
        }
    });

    public static Task Reconnects() => Serve(null, async (url, _) =>
    {
        using var host = new MatchSession(); using var guest = new MatchSession();
        var notices = new ConcurrentQueue<string>(); host.Notice += notices.Enqueue;
        await host.CreateOrJoin(url, null); await guest.CreateOrJoin(url, host.Seat!.RoomCode);
        await Until(() => host.Snapshot is not null && guest.Snapshot is not null, "the match begins");
        var seat = host.Seat!;

        host.Version = (Now - 1, MatchEngine.ContentVersion);
        Check(await Refused(() => host.Resume(url, seat)) == VersionFit.GameTooOld && host.VersionProblem == VersionFit.GameTooOld, "Reconnecting with a game that is too old says so.");
        Check(host.Connected && host.Snapshot is not null, "It is said before the present connection is given up.");

        // Past the first check, the server refuses the hello and closes. The closing must not be what the player reads.
        MatchSession.HealthForTests = _ => throw new HttpRequestException("no answer");
        await host.Resume(url, seat);
        await Until(() => host.VersionProblem is not null, "the refused hello is understood"); await Task.Delay(700);
        Check(!host.Online && host.VersionProblem == VersionFit.GameTooOld, "The refusal stands after the connection has closed.");
        Check(notices.ToArray() is [var only] && only == OnlineVersion.Message(VersionFit.GameTooOld), "One message, about the version and not about the connection: " + string.Join(" | ", notices));
        MatchSession.HealthForTests = null;

        host.Version = (Now, MatchEngine.ContentVersion);
        await host.Resume(url, seat);
        await Until(() => host.Snapshot is not null && !host.Busy, "with the update, the same seat plays on");
        Check(host.VersionProblem is null, "Nothing is left of the refusal.");
    });
}
