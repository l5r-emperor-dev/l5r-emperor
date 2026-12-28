using L5R.Server;

// Issue #1729: makes the key a hosted referee is configured with. The first line is secret; the second is what the game is told to trust.
if (args is ["--new-referee-key"])
{
    var key = L5R.Core.SealedConnection.NewKey();
    Console.WriteLine($"L5R__RefereeKey (secret): {key}\nReferee id (public): {L5R.Core.SealedConnection.KeyId(key)}");
    return;
}

var app = await ServerApplication.BuildAsync(args);
await app.RunAsync();
