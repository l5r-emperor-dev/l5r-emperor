using System.Diagnostics;
using System.Net.WebSockets;
using L5R.Core;
using L5R.Server;

// A private test transport. Reserve one temporary loopback seat per
// attempt. Never pass a seat token to the child, command line or logs.
if (args.Length is not (1 or 2)) throw new ArgumentException("Expected probe path and optional forwarded loopback port.");
var path = Path.GetFullPath(args[0]);
Process Start(string options) => Process.Start(new ProcessStartInfo(path, options)
{
    RedirectStandardInput = true,
    RedirectStandardOutput = true,
    UseShellExecute = false
})!;

using (var fixture = Start("--fixture"))
{
    using var data = new MemoryStream();
    await fixture.StandardOutput.BaseStream.CopyToAsync(data);
    await fixture.WaitForExitAsync();
    var hello = new ClientHello("hello", Protocol.Version, Protocol.ContentVersion, true, "", "");
    var expected = new OnlineEncoder(OnlineWords.CountFor(OnlineVersion.FirstCompact)).Encode(OnlineMapper.Write(hello));
    if (fixture.ExitCode != 0 || !data.ToArray().SequenceEqual(expected)) throw new Exception("Compact hello differs.");
    Console.WriteLine($"PASS compact hello ({expected.Length} bytes)");
}

if (args.Length == 2)
{
    // Only for a disposable referee reached through a trusted local port forward.
    await Exercise(new Uri($"http://127.0.0.1:{ushort.Parse(args[1])}"));
    return;
}

var storage = Directory.CreateTempSubdirectory("emperor-interop-");
try
{
    await using var server = await ServerApplication.BuildAsync(["--urls", "http://127.0.0.1:0",
        "--L5R:StoragePath", storage.FullName, "--Logging:LogLevel:Default", "None",
        "--L5R:TablesEndpoint", "", "--L5R:TablesConnection", "", "--L5R:RefereeKey", ""]);
    await server.StartAsync();
    await Exercise(new Uri(server.Urls.Single()));
    await server.StopAsync();
}
finally { storage.Delete(true); }

async Task Exercise(Uri address)
{
    using var http = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false })
    { BaseAddress = address };
    await Attempt(http, false);
    await Attempt(http, true);
}

async Task Attempt(HttpClient http, bool wrongPin)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
    var token = timeout.Token;
    var report = await http.GetByteArrayAsync("health", token);
    if (ServerReport.From(report) is null) throw new Exception("Invalid report.");
    if (wrongPin) report[12] ^= 1;
    Array.Resize(ref report, 325);
    using var probe = Start("");
    using var outer = new ClientWebSocket();
    var input = probe.StandardInput.BaseStream;
    var output = probe.StandardOutput.BaseStream;
    try
    {
        await input.WriteAsync(report, token);
        await input.FlushAsync(token);
        var id = new byte[32];
        await output.ReadExactlyAsync(id, token);
        using var request = new HttpRequestMessage(HttpMethod.Post, "rooms");
        request.Headers.Add(OnlineVersion.ProtocolHeader, Protocol.Version.ToString());
        request.Headers.Add(OnlineVersion.ContentHeader, Protocol.ContentVersion);
        request.Headers.Add(SealedConnection.DeviceHeader, Convert.ToHexStringLower(id));
        using var response = await http.SendAsync(request, token);
        response.EnsureSuccessStatusCode();
        var seat = OnlineCodec.Unpack<SeatReservation>(await response.Content.ReadAsByteArrayAsync(token));
        outer.Options.SetRequestHeader("Authorization", "Bearer " + seat.SeatToken);
        await outer.ConnectAsync(new Uri($"ws://127.0.0.1:{http.BaseAddress!.Port}/rooms/{seat.RoomCode}/sealed"), token);
        async Task Send()
        {
            var bytes = new byte[16384];
            while (await output.ReadAsync(bytes, token) is var n && n > 0)
                await outer.SendAsync(bytes.AsMemory(0, n), WebSocketMessageType.Binary, true, token);
        }
        async Task Receive()
        {
            var bytes = new byte[16384];
            while (true)
            {
                var result = await outer.ReceiveAsync(bytes.AsMemory(), token);
                if (result.MessageType != WebSocketMessageType.Binary) break;
                await input.WriteAsync(bytes.AsMemory(0, result.Count), token);
                await input.FlushAsync(token);
            }
        }
        var send = Send();
        var receive = Receive();
        var exit = probe.WaitForExitAsync(token);
        if (await Task.WhenAny(receive, exit) == receive) input.Close();
        await exit;
        outer.Abort();
        try { await Task.WhenAll(send, receive); }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or IOException) { }
        if (probe.ExitCode != (wrongPin ? 3 : 0)) throw new Exception($"Unexpected sealed probe result {probe.ExitCode}");
        Console.WriteLine(wrongPin ? "PASS rejected different referee" : "PASS sealed hello and reply");
    }
    finally { if (!probe.HasExited) probe.Kill(); }
}
