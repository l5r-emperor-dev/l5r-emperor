using System.Diagnostics;
using L5R.Core;
using L5R.Server;

// The native process owns the connection. Only the port crosses the process boundary.
if (args.Length is not (1 or 2)) throw new ArgumentException("Expected probe path and optional forwarded loopback port.");
var path = Path.GetFullPath(args[0]);
Process Start(string options) => Process.Start(new ProcessStartInfo(path, options)
{
    RedirectStandardInput = options == "--check-deal",
    RedirectStandardOutput = true,
    UseShellExecute = false
})!;

using (var fixture = Start("--fixture"))
{
    using var data = new MemoryStream();
    await fixture.StandardOutput.BaseStream.CopyToAsync(data);
    await fixture.WaitForExitAsync();
    var hello = new ClientHello("hello", Protocol.Version, Protocol.ContentVersion, true, "", "");
    var sample = Enumerable.Range(0, 32).Select(n => (byte)n).ToArray();
    var commit = new ClientCommit("commit", 1, Convert.ToHexStringLower(sample));
    var reveal = new ClientReveal("reveal", 1, sample);
    var encoder = new OnlineEncoder(OnlineWords.CountFor(OnlineVersion.FirstCompact));
    var first = encoder.Encode(OnlineMapper.Write(hello));
    var second = encoder.Encode(OnlineMapper.Write(commit));
    var third = encoder.Encode(OnlineMapper.Write(reveal));
    var fresh = new OnlineEncoder(OnlineWords.CountFor(OnlineVersion.FirstCompact));
    fresh.Encode(OnlineMapper.Write(hello));
    var fourth = fresh.Encode(OnlineMapper.Write(reveal));
    byte[] expected = [.. first, .. second, .. third, .. fourth];
    if (fixture.ExitCode != 0 || !data.ToArray().SequenceEqual(expected)) throw new Exception("Compact fixtures differ.");
    Console.WriteLine("PASS compact hello, commit, reveal and reconnect reveal");
}

using (var validator = Start("--check-deal"))
{
    var sample = new DealMessage("deal", "ABCDEFGH", "starter", new string('a', 64), [null, null], null);
    var bytes = new OnlineEncoder(OnlineWords.CountFor(OnlineVersion.FirstCompact)).Encode(OnlineMapper.Write(sample));
    await validator.StandardInput.BaseStream.WriteAsync(bytes);
    validator.StandardInput.Close();
    await validator.WaitForExitAsync();
    if (validator.ExitCode != 0) throw new Exception("Deal validation failed.");
    Console.Write(await validator.StandardOutput.ReadToEndAsync());
}

if (args.Length == 2)
{
    // Only for a disposable referee reached through a trusted local port forward.
    await Exercise(ushort.Parse(args[1]));
    return;
}

var storage = Directory.CreateTempSubdirectory("emperor-interop-");
try
{
    await using var server = await ServerApplication.BuildAsync(["--urls", "http://127.0.0.1:0",
        "--L5R:StoragePath", storage.FullName, "--Logging:LogLevel:Default", "None",
        "--L5R:TablesEndpoint", "", "--L5R:TablesConnection", "", "--L5R:RefereeKey", ""]);
    await server.StartAsync();
    await Exercise(new Uri(server.Urls.Single()).Port);
    await server.StopAsync();
}
finally { storage.Delete(true); }

async Task Exercise(int port)
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
    using var native = Start(port.ToString());
    try
    {
        await native.WaitForExitAsync(timeout.Token);
        Console.Write(await native.StandardOutput.ReadToEndAsync());
        if (native.ExitCode != 0) throw new Exception("Native session test failed.");
    }
    finally { if (!native.HasExited) native.Kill(); }
}
