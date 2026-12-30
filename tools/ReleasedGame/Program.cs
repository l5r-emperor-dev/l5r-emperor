using System.Diagnostics;
using L5R.Client;
using L5R.Core;

// Issue #1718: two copies of the game, built from the last released commit, play a whole match on a server built from this checkout (tools/check-released-game.sh). It uses only what a player's
// game uses, so it finds what the recorded message shapes cannot show: a field whose meaning changed, a new kind of question, an order the server now refuses.
//   ReleasedGame <server> [most moves]

var url = args[0]; var most = args.Length > 1 ? int.Parse(args[1]) : 2000;
using var host = new MatchSession(); using var guest = new MatchSession(); var notices = new List<string>();
void Note(string who, string text) { lock (notices) notices.Add($"{who}: {text}"); }
host.Notice += n => Note("host", n); guest.Notice += n => Note("guest", n);
try { await host.CreateOrJoin(url, null); }
catch (Exception e) when (e.Message.Contains("out of date", StringComparison.OrdinalIgnoreCase)) { Console.WriteLine("SHUT OUT: " + e.Message); return 3; }
if (host.Seat is null && notices.Exists(n => n.Contains("out of date", StringComparison.OrdinalIgnoreCase))) { Console.WriteLine("SHUT OUT: " + notices[0]); return 3; }
await Until(() => host.Seat is not null && !host.Busy, "a room");
await guest.CreateOrJoin(url, host.Seat!.RoomCode);
await Until(() => host.Snapshot is not null && guest.Snapshot is not null && !host.Busy && !guest.Busy, "the cards");
Require(new[] { host, guest }.All(s => s.Snapshot!.View.Players[1 - s.Snapshot.View.ViewerId].Hand.Length == 0), "a player sees the opponent's hand");

// Any order the server offers must be accepted, so take them at random; attacks and recruits come before passing, or nothing would ever happen.
var random = new Random(1718); var kinds = new SortedDictionary<string, int>(StringComparer.Ordinal); var moves = 0; var reconnected = false;
while (host.Snapshot!.View.WinnerId is null && moves < most)
{
    var (actor, options) = new[] { host, guest }.Select(s => (s, s.Snapshot!.Actions.Where(a => a.Enabled && a.Command is not null && a.Command.Type != "concede").Select(a => a.Command!).ToArray())).FirstOrDefault(p => p.Item2.Length > 0);
    if (actor is null) break; // only a choice that needs the table is left
    var active = options.Where(c => c.Type != "pass").ToArray();
    var command = active.Length > 0 && random.Next(4) != 0 ? active[random.Next(active.Length)] : options.FirstOrDefault(c => c.Type == "pass") ?? options[random.Next(options.Length)];
    var rival = actor == host ? guest : host; var version = actor.Snapshot!.View.Version;
    await actor.Submit(command);
    await Until(() => actor.Snapshot!.View.Version > version && rival.Snapshot!.View.Version == actor.Snapshot.View.Version && !actor.Busy, $"both tables after {command.Type}");
    kinds[command.Type] = kinds.GetValueOrDefault(command.Type) + 1;
    if (++moves < 40 || reconnected) continue;
    reconnected = true; var seat = guest.Seat!; version = guest.Snapshot!.View.Version;
    guest.Disconnect(); await guest.Resume(url, seat);
    await Until(() => guest.Connected && guest.Snapshot is not null && !guest.Busy, "the table after a reconnection");
    Require(guest.Snapshot!.View.Version == version, "a reconnection changed the position");
}
Require(moves >= 40 && reconnected, $"the match ended after only {moves} moves");
if (host.Snapshot.View.WinnerId is null)
{
    await host.Submit(new GameCommand("concede", host.Seat.PlayerId, host.Snapshot.View.Version));
    await Until(() => host.Snapshot.View.WinnerId is not null && guest.Snapshot!.View.WinnerId == host.Snapshot.View.WinnerId, "the end of the match");
}
Console.WriteLine($"PLAYED: {moves} moves to turn {host.Snapshot.View.TurnNumber}, one reconnection, player {host.Snapshot.View.WinnerId} won ({string.Join(", ", kinds.Select(k => $"{k.Key} {k.Value}"))})");
return 0;

async Task Until(Func<bool> done, string what)
{
    for (var clock = Stopwatch.StartNew(); !done(); await Task.Delay(2))
        if (clock.Elapsed.TotalSeconds > 20) throw new TimeoutException($"No sign of {what}. {string.Join(" / ", notices)}");
}
static void Require(bool condition, string problem) { if (!condition) throw new InvalidOperationException(problem); }
