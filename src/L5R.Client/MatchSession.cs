using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using L5R.Core;

namespace L5R.Client;

public sealed record SessionSnapshot(MatchView View, ActionOption[] Actions, string Mode, string? RoomCode = null,
    bool[]? PlayersConnected = null);
/// <param name="DeviceKey">Issue #1729: the private key this seat was reserved with. Secret, like the token: it stays in the seat file and never reaches a server, log or replay.</param>
/// <param name="Commitments">Issue #1717: the three commitments this match was dealt from, kept from the moment they were first seen; none may change after that.</param>
/// <param name="Game">Issue #1759: which game in this room it is; Commitments belong to that one.</param>
/// <param name="RefereeId">The referee that issued the seat (<see cref="SealedConnection.KeyId"/>).</param>
public sealed record RoomSeat(string RoomCode, int PlayerId, string SeatToken, int ProtocolVersion, string ContentVersion, string? DeviceKey = null, string? RefereeId = null, string? Commitments = null, int Game = 1);

/// <summary>Issue #1759: who is in the online room and what they offer after a game. Offers are "same", "newDeck" or null.</summary>
public sealed record RoomStatus(int Game, string?[] Names, bool[] Connected, bool[] Left, string?[] Offers, int? DeclinedBy = null);

/// <summary>Issue #1764: everything the game sends in a room, except the inside of a command (<see cref="MatchSession.ToWire"/>). The online contract test reads the shapes from here.</summary>
internal static class Outgoing
{
    internal sealed record Hello(string Type, int ProtocolVersion, string ContentVersion, bool EventDeltas, string PlayerName, string Catalogue);
    internal sealed record Commit(string Type, int Game, string Commitment);
    internal sealed record DeckChoice(string Type, int Game, Deck? Deck);
    internal sealed record Reveal(string Type, int Game, byte[] Value);
    internal sealed record RematchChoice(string Type, int Game, string Choice, string? Declines = null);
    internal sealed record Leave(string Type);
    internal sealed record Command(string Type, string CommandId, long ExpectedVersion, [property: JsonPropertyName("command")] object Payload);
}

/// <summary>Issue #1764: the game and the server cannot play together. Its message is the one the player sees.</summary>
public sealed class VersionException(VersionFit fit) : InvalidOperationException(OnlineVersion.Message(fit)) { public VersionFit Fit { get; } = fit; }

/// <summary>The presentation submits intentions here. It never changes engine state.</summary>
public sealed partial class MatchSession : IDisposable
{
    public event Action? Changed;
    public event Action<string>? Notice;
    public event Action<RoomSeat, string>? SeatCreated;
    /// <summary>Issue #1764: the server refused this version of the game, or this game refused the server's. It stays set until another attempt, so a closing connection cannot replace it.</summary>
    public VersionFit? VersionProblem { get; private set; }
    public event Action? VersionRefused;
    /// <summary>There is a newer version, and this one can still play.</summary>
    public event Action? UpdateAvailable;
    /// <summary>The versions this game says it has; only the checks change them.</summary>
    internal (int Protocol, string Content) Version { get; set; } = (MatchEngine.ProtocolVersion, MatchEngine.ContentVersion);
    internal static Func<ServerReport, ServerReport>? HealthForTests { get; set; }
    internal void DropForTests() => _socket?.Abort();
    /// <summary>Issue #1394: something failed that the player should not have met (a bot or engine exception). The host writes a crash report with it at once; the session has already told the player
    /// through <see cref="Notice"/> and kept the match going.</summary>
    public event Action<string, Exception>? Failure;
    /// <summary>Tests only (issue #1394): an exception to throw in place of executing a local command, so the failure path can be shown without a real engine fault.</summary>
    internal static Func<GameCommand, Exception?>? LocalExecuteFault { get; set; }
    /// <summary>Issue #1394 (E1): the event log this online table holds; states after the first carry only what follows it.</summary>
    private GameEvent[] _onlineEvents = [];
    /// <summary>Bytes received from the server by this session (measurement).</summary>
    public long BytesReceived { get; private set; }
    /// <summary>Tests only (issue #1394, E1): ask for the whole log in every state, as before, to measure the difference.</summary>
    internal static bool FullEventsForTests { get; set; }
    /// <summary>Tests only (issue #1394, C8): a shorter wait for the server's answer.</summary>
    internal static TimeSpan? BusyTimeoutForTests { get; set; }
    private CommandResult ExecuteLocal(GameCommand command) => LocalExecuteFault?.Invoke(command) is { } fault ? throw fault : _engine!.Execute(command);
    public SessionSnapshot? Snapshot { get; private set; }
    // Local lifecycle identity, never serialized or sent as a rules command.
    public long Generation { get; private set; }
    public bool Online => _socket is not null;
    public bool Connected => _socket?.State == WebSocketState.Open;
    public bool Busy { get; private set; }
    // Presentation identity only: a fresh practice clears inspection state; reconnecting to the same room preserves it.
    public string MatchKey { get; private set; } = Guid.NewGuid().ToString("N");
    public RoomSeat? Seat { get; private set; }

    /// <summary>Issue #1759: the online room as the server last described it; null until it has.</summary>
    public RoomStatus? Room { get; private set; }
    public event Action<RoomStatus>? RoomChanged;
    public string OpponentName => Seat is { } seat && Room?.Names[1 - seat.PlayerId] is { } name ? name : "Your opponent";
    /// <summary>The next game in the room has been agreed on and its cards are not dealt yet; the table still shows the finished one.</summary>
    public bool NextGameComing => Online && Snapshot is not null && Seat is { } seat && seat.Game != _shownGame;
    /// <summary>The server waits for this player to choose a deck (<see cref="ChooseDeck"/>).</summary>
    public bool DeckNeeded { get; private set; }
    private int _shownGame;
    // The deck this player brought to the room, and the game it was chosen for. A rematch with the same decks keeps it.
    private Deck? _deck; private int _deckGame;

    /// <summary>Sends the deck for the game being prepared. The server checks it; a refusal comes back as a notice and the deck is needed again.</summary>
    public async Task ChooseDeck(Deck deck)
    {
        if (Seat is not { } seat) return;
        (_deck, _deckGame, DeckNeeded) = (deck, seat.Game, false);
        await Send(new { type = "deck", game = seat.Game, deck });
        Changed?.Invoke();
    }

    /// <summary>Offers a rematch, or accepts the opponent's by making the same offer. The server starts the next game when both offers match, whichever came first.</summary>
    public Task OfferRematch(bool newDeck) => Seat is { } seat ? Send(new Outgoing.RematchChoice("rematch", seat.Game, newDeck ? "newDeck" : "same")) : Task.CompletedTask;
    public Task DeclineRematch(string offer) => Seat is { } seat ? Send(new Outgoing.RematchChoice("rematch", seat.Game, "decline", offer)) : Task.CompletedTask;

    /// <summary>Leaves the room for good and tells the opponent, as far as the connection still allows.</summary>
    public async Task LeaveRoom()
    {
        if (Connected && Seat is { } seat)
        {
            // Dropping the connection right after sending would lose the message, so this waits until the server has told the room.
            var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Hear(RoomStatus room) { if (room.Left[seat.PlayerId]) told.TrySetResult(); }
            RoomChanged += Hear;
            try { await Send(new { type = "leave" }); await told.Task.WaitAsync(TimeSpan.FromSeconds(2)); }
            catch (Exception e) when (e is WebSocketException or IOException or InvalidOperationException or OperationCanceledException or TimeoutException or ObjectDisposedException) { }
            finally { RoomChanged -= Hear; }
        }
        LeavePrivateTable();
    }
    private MatchEngine? _engine;
    // FromTestState review positions have no reconstructible replay initial state.
    // Keep this lifecycle flag in the session, including across hotseat changes.
    private bool _preparedReview;
    private WebSocket? _socket;
    private string _seatServer = "";
    private CancellationTokenSource? _connection;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private int _localSeat, _practiceNameSeat;
    public string LocalDisplayName { get; set; } = "";
    private MatchView NamedView(MatchView view) => NamedOpponent(string.IsNullOrWhiteSpace(LocalDisplayName) ? view : view with
    { Players = view.Players.Select(p => p.Id == (Online ? view.ViewerId : _practiceNameSeat) ? p with { Name = LocalDisplayName } : p).ToArray() });
    private MatchView NamedOpponent(MatchView view) => !Online || Room?.Names[1 - view.ViewerId] is not { } name ? view : view with { Players = [.. view.Players.Select(p => p.Id != view.ViewerId ? p with { Name = name } : p)] };

    public void StartPractice(bool economy, bool published = false, int seat = 0)
    {
        _practiceLabels = null; // issue #1266: labels belong to the custom practice they were given with
        Generation++; Disconnect();
        // A fixed seed shuffled every deck identically, game after game — Practice looked unshuffled
        // even though the shuffle itself was correct. Match the server's per-match randomness (RoomManager.cs).
        // Issue #975: L5R_PRACTICE_SEED fixes the match (the native checks play real matches and print the seed they used, so a failure can be replayed exactly).
        var seed = ulong.TryParse(System.Environment.GetEnvironmentVariable("L5R_PRACTICE_SEED"), out var fixedSeed) ? fixedSeed : BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(sizeof(ulong)));
        if (System.Environment.GetEnvironmentVariable("L5R_PRACTICE_SEED") is not null || System.Environment.GetCommandLineArgs().Any(a => a.StartsWith("--capture", StringComparison.Ordinal))) Console.WriteLine($"PRACTICE_SEED: {seed}");
        _engine = published ? MatchEngine.CreatePublishedMatch(seed) : economy ? MatchEngine.CreateEconomyScenario(seed) : MatchEngine.CreateStarterMatch(seed);
        _preparedReview = false;
        MatchKey = Guid.NewGuid().ToString("N");
        _localSeat = published ? seat : _engine.ActivePlayerId;
        _practiceNameSeat = _localSeat;
        BeginAutosave(); RefreshLocal();
    }

    /// <summary>Demo hosts own their own MatchSession; this never replaces the main practice session.</summary>
    public void StartDuelDemo(string scenario, ulong seed, int seat = 0)
    {
        _practiceLabels = null; // issue #1266: labels belong to the custom practice they were given with
        if (seat is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(seat));
        Generation++; Disconnect(); StopAutosave();
        _engine = MatchEngine.CreateDuelDemo(scenario, seed);
        _preparedReview = false;
        _localSeat = _practiceNameSeat = seat;
        RefreshLocal();
    }

    public Task BeginDuelDemo()
    {
        if (_engine is null || !_engine.GetView(0).Scenario.StartsWith("duel-demo/", StringComparison.Ordinal) || _engine.GetView(0).LastDuel is not null)
            return Task.CompletedTask;
        var scenario = DuelDemoScenarios.Get(_engine.GetView(0).Scenario[10..]);
        var command = _engine.QueryActions(0).FirstOrDefault(a => a.Enabled && a.Command?.AbilityId == scenario.ChallengeAbility)?.Command;
        if (command is null) { Notice?.Invoke("The prepared challenge is unavailable."); return Task.CompletedTask; }
        return Submit(command);
    }

    public void LeavePrivateTable()
    {
        if (!Online) return;
        Generation++; Disconnect(); StopAutosave(); Seat = null; Room = null; _deck = null; Snapshot = null; _engine = null; _preparedReview = false; Changed?.Invoke();
    }

    /// <summary>Scripted UI verification only (issue #303): a real engine state built to put one kind of Gold cost
    /// on screen. Reached only through the --capture-mode=gold-* harness, never from a menu or a room.</summary>
    public void StartShowcase(string kind)
    {
        _practiceLabels = null; // issue #1266: labels belong to the custom practice they were given with
        Generation++; Disconnect(); StopAutosave();
        _engine = MatchEngine.CreateGoldPaymentShowcase(kind);
        _preparedReview = false;
        MatchKey = Guid.NewGuid().ToString("N");
        _localSeat = 0; _practiceNameSeat = 0;
        RefreshLocal();
    }

    public bool BattleValuesReview { get; private set; }

    private TutorialRunner? _tutorial;
    /// <summary>The scripted lesson being played offline (issue #935), or null. While it runs, what the table offers and accepts is the lesson's, and the opponent's side is played by its script.</summary>
    public TutorialRunner? Tutorial => _tutorial;
    /// <summary>The lesson is being played out against the practice opponent (the Rings lesson's last step).</summary>
    public bool TutorialFreePlay => _tutorial is { FreePlay: true };

    public void StartTutorial(string? lessonId = null)
    {
        _practiceLabels = null; // issue #1266: labels belong to the custom practice they were given with
        Generation++; Disconnect(); StopAutosave();
        _tutorial = lessonId is null ? TutorialRunner.Start() : TutorialRunner.Start(lessonId); _engine = _tutorial.Engine; _preparedReview = true;
        MatchKey = Guid.NewGuid().ToString("N"); _localSeat = _practiceNameSeat = TutorialRunner.Seat;
        RefreshLocal();
    }

    /// <summary>The coach's Back button: the table as it was before the last button or move (the lesson is played again up to there; the engine is deterministic).</summary>
    public bool TutorialBack()
    {
        if (_tutorial?.Back() is not { } earlier) return false;
        Generation++;
        _tutorial = earlier; _engine = earlier.Engine; _preparedReview = true;
        MatchKey = Guid.NewGuid().ToString("N");
        RefreshLocal();
        return true;
    }

    /// <summary>Ends the lesson wherever it is and drops its table.</summary>
    public void LeaveTutorial() { if (_tutorial is null) return; Generation++; _tutorial = null; _engine = null; _preparedReview = false; Snapshot = null; Changed?.Invoke(); }

    /// <summary>The coach panel's button.</summary>
    public void TutorialContinue() { if (_tutorial?.Continue() == true) RefreshLocal(); }

    internal void StartPreparedReview(MatchEngine engine, int seat, bool battleValues = false)
    {
        ArgumentNullException.ThrowIfNull(engine);
        if (seat is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(seat));
        Generation++; Disconnect(); StopAutosave(); _engine = engine; _preparedReview = true; BattleValuesReview = battleValues;
        MatchKey = Guid.NewGuid().ToString("N"); _localSeat = _practiceNameSeat = seat;
        RefreshLocal();
    }

    public void StartBattleValuesReview(string scenario)
    {
        var engine = MatchEngine.CreateBattleValuesShowcase(scenario);
        StartPreparedReview(engine, 0, battleValues: true);
    }

    public void SwitchPracticeSeat()
    {
        if (_engine is null || Online || _tutorial is not null) return;
        _localSeat = 1 - _localSeat;
        RefreshLocal();
    }

    /// <summary>The practice opponent is the bot, so nobody can read anything from the engine passing in an empty battle for a player with nothing to play (issue #894).</summary>
    public void AllowIdleBattlePasses() => _engine?.AllowIdleBattlePasses();

    /// <param name="labels">issue #1266: the deck names and bot level the export carries for its readers (sanitised to a plain name; never a path).</param>
    public void StartCustomPractice(Deck yourDeck, Deck opponentDeck, PracticeLabels? labels = null)
    {
        // Construct and validate before disconnecting/replacing a running session.
        var seed = BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(sizeof(ulong)));
        var engine = MatchEngine.CreateCustomMatch(seed, yourDeck, opponentDeck);
        // A new match: the table drops what it queued or kept (an unfinished duel) for the last one (issue #1103).
        Generation++; Disconnect(); _engine = engine; _preparedReview = false; MatchKey = Guid.NewGuid().ToString("N"); _localSeat = 0; _practiceNameSeat = 0;
        _practiceLabels = labels is null ? null : new(PlainLabel(labels.YourDeck), PlainLabel(labels.OpponentDeck), PlainLabel(labels.BotLevel)); BeginAutosave(); RefreshLocal();
    }

    private PracticeLabels? _practiceLabels;
    /// <summary>A label as the export may carry it (issue #1266): letters, digits, spaces and ! &amp; ' ( ) , - _ only, at most 60 characters; null when nothing is left.</summary>
    internal static string? PlainLabel(string? label)
    {
        if (label is null) return null;
        var kept = new string(label.Select(c => char.IsLetterOrDigit(c) || " !&'(),-_".Contains(c) ? c : ' ').ToArray());
        kept = System.Text.RegularExpressions.Regex.Replace(kept, " {2,}", " ").Trim();
        if (kept.Length > 60) kept = kept[..60].TrimEnd();
        return kept.Length == 0 ? null : kept;
    }

    public void FollowPracticePriority()
    {
        if (_engine is null || Online || _tutorial is not null) return;
        _localSeat = _engine.PriorityPlayerId;
        RefreshLocal();
    }

    private void RefreshLocal()
    {
        // A lesson that sets up a new table partway (Keywords) hands the session a new engine; the table redraws as for a new match.
        if (_tutorial is not null && !ReferenceEquals(_engine, _tutorial.Engine)) { _engine = _tutorial.Engine; Generation++; MatchKey = Guid.NewGuid().ToString("N"); }
        if (_engine is null) return;
        var view = _engine.GetView(_localSeat); // issue #1394 (C10): built once (it was built twice, the second time only to read its scenario)
        Snapshot = new(NamedView(view), _tutorial?.Actions() ?? _engine.QueryActions(_localSeat), view.Scenario.StartsWith("duel-demo/", StringComparison.Ordinal) ? "Duel Demo" : _tutorial is not null ? "Tutorial" : "Practice");
        AutosaveIfDue(); // issue #1394 (S1)
        Changed?.Invoke();
    }

    public bool CanExportPracticeReplay => _engine is not null && !Online && !_preparedReview && !BattleValuesReview;
    // issue #1266: the export names the decks and the bot level (custom practice only) and carries the final state's digest, which Replay checks.
    public byte[]? ExportPracticeReplay() => !CanExportPracticeReplay ? null : ReplayFile.Write(_engine!.ExportReplay() with { Practice = _practiceLabels, FinalDigest = _engine.Digest() });
    /// <summary>The same as long as nothing has changed in the match, for the checks that a presentation changes nothing.</summary>
    internal string? PracticeReplayMark => ExportPracticeReplay() is { } replay ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(replay)) : null;

    /// <summary>One move of the practice opponent. Issue #642: like a player whose action is refused, it chooses again: each refusal is reported to <paramref name="refused"/> (the
    /// bot remembers it) and the opponent is asked once more at the same position, up to a dozen tries. Without a callback a refusal is shown as a notice, as before.</summary>
    public bool StepPracticeOpponent(Func<MatchView, ActionOption[], GameCommand?> choose, Action<GameCommand, string?, long>? refused = null)
    {
        if (_engine is null || _tutorial is { FreePlay: false } || Online || _engine.WinnerId is not null || _engine.PriorityPlayerId == _localSeat) return false;
        if (_engine.Version == _stuckVersion) return false;
        var opponent = 1 - _localSeat;
        for (var attempt = 0; attempt < 12; attempt++)
        {
            var view = _engine.GetView(opponent);
            GameCommand? command;
            try { command = choose(view, _engine.QueryActions(opponent)); }
            catch (Exception e) when (e is not OutOfMemoryException) { return Stalled(opponent, e); }
            if (command is null) return Stalled(opponent, null);
            CommandResult result;
            try { result = ExecuteLocal(command); }
            catch (Exception e) when (e is not OutOfMemoryException) { return Stalled(opponent, e); }
            if (result.Accepted) { RefreshLocal(); return true; }
            // A card that stops the practice opponent is not the player's to read about: its refusal is never worded as a "barred" notice, so the player never gets a dialog for the bot.
            if (refused is null) { Notice?.Invoke(BarNotice.TryParse(result.Error) is { } bar ? $"The practice opponent was stopped by {bar.Source}." : result.Error ?? "The practice opponent could not act."); RefreshLocal(); return false; }
            refused(command, result.Error, view.Version);
        }
        return PlayFallback(opponent, "could not find a move the rules accepted");
    }

    // Issue #1394: a practice opponent that fails at one position (its decision throws, it finds no move, the engine throws on its move) is retried a few times, then plays the simplest legal move
    // so the match goes on. Each failure is reported once per position (Failure, for the crash report); the player is told what happened.
    private const int StallsBeforeFallback = 3;
    private long _stallVersion = -1, _reportedVersion = -1, _stuckVersion = -1;
    private int _stalls;

    private bool Stalled(int opponent, Exception? error)
    {
        if (_engine!.Version != _stallVersion) { _stallVersion = _engine.Version; _stalls = 0; }
        if (error is not null) Report("practice opponent", error);
        return ++_stalls >= StallsBeforeFallback && PlayFallback(opponent, error is null ? "could not find a move" : "ran into an error");
    }

    private void Report(string where, Exception error)
    {
        if (_engine?.Version is { } version && version == _reportedVersion) return;
        _reportedVersion = _engine?.Version ?? -1;
        Failure?.Invoke(where, error);
    }

    /// <summary>The opponent's simplest legal move: a pass or a decline first, then any other move the engine accepts; never a concession.</summary>
    private bool PlayFallback(int opponent, string why)
    {
        _stalls = 0; _refusals = 0;
        static int Simplest(ActionOption a) => a.Type.StartsWith("pass", StringComparison.Ordinal) || a.Type.StartsWith("decline", StringComparison.Ordinal) ? 0 : 1;
        foreach (var option in _engine!.QueryActions(opponent).Where(a => a.Enabled && a.Command is not null && a.Type is not ("concede" or "wait")).OrderBy(Simplest))
        {
            CommandResult result;
            try { result = ExecuteLocal(option.Command!); }
            catch (Exception e) when (e is not OutOfMemoryException) { Report("practice opponent fallback", e); continue; }
            if (!result.Accepted) continue;
            Notice?.Invoke($"The practice opponent {why}, so it played a simple move instead: {option.Label}.");
            RefreshLocal();
            return true;
        }
        // Nothing the opponent may do is accepted: stop asking at this position rather than spinning, and say so.
        _stuckVersion = _engine.Version;
        Notice?.Invoke("The practice opponent cannot move from here. Export a practice replay from the menu so this position can be looked at.");
        RefreshLocal();
        return false;
    }

    // Issue #1214: a practice opponent that thinks for seconds (Hard plays its battles out ahead) decides on a private copy of the match in the background, so the table stays responsive. Its answer is
    // used only if nothing has happened at the table meanwhile; otherwise it is dropped and the opponent decides again.
    private Task<GameCommand?>? _thinking;
    private MatchEngine? _thinkingEngine;
    private long _thinkingVersion, _thinkingGeneration, _refusedVersion = -1;
    private int _refusals;

    /// <summary>True while a background decision of the practice opponent is running for the current match and the opponent holds priority.</summary>
    public bool OpponentThinking => _thinking is { IsCompleted: false } && _thinkingGeneration == Generation && _engine?.PriorityPlayerId != _localSeat;

    /// <summary>One move of a slow practice opponent. Call it every frame: the first call starts a decision on a copy of the match (<paramref name="choose"/> gets that copy's view, actions and the copy
    /// itself, which it may sample from, and runs on another thread); a later call, once the decision is ready and the match is unchanged, plays it. Refusals go to <paramref name="refused"/> and the opponent
    /// chooses again, up to a dozen times at one position, as in <see cref="StepPracticeOpponent"/>; a decision that throws or finds no move is retried a few times (issue #1394). After either limit the
    /// opponent plays its simplest legal move. A decision still running for an earlier match is dropped (issue #1394: the new match does not wait for it; the caller cancels the bot that was making it).
    /// Returns true when a move was played.</summary>
    public bool StepPracticeOpponentAsync(Func<MatchView, ActionOption[], MatchEngine, GameCommand?> choose, Action<GameCommand, string?, long> refused)
    {
        if (_thinking is not null && _thinkingGeneration != Generation) _thinking = null;
        if (_engine is null || _tutorial is { FreePlay: false } || Online || _engine.WinnerId is not null || _engine.PriorityPlayerId == _localSeat)
        {
            // A decision still running for this match is kept (and dropped once it finishes, its position gone), so two decisions never share one bot's memory.
            if (_thinking is { IsCompleted: true }) _thinking = null;
            return false;
        }
        var opponent = 1 - _localSeat;
        if (_thinking is null)
        {
            if (_engine.Version == _stuckVersion) return false;
            if (_engine.Version != _refusedVersion) { _refusedVersion = -1; _refusals = 0; }
            if (_refusals >= 12) return PlayFallback(opponent, "could not find a move the rules accepted");
            // Issue #1394 (C10): only the copy is taken on the table's thread; the opponent's view and actions are built from it on the worker, with the decision.
            var copy = _engine.Clone();
            _thinkingEngine = _engine; _thinkingVersion = copy.Version; _thinkingGeneration = Generation;
            _thinking = Task.Run(() => choose(copy.GetView(opponent), copy.QueryActions(opponent), copy));
            _thinking.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously); // an abandoned decision's fault is not a crash
            return false;
        }
        if (!_thinking.IsCompleted) return false;
        var task = _thinking; _thinking = null;
        if (!ReferenceEquals(_thinkingEngine, _engine) || _engine.Version != _thinkingVersion) { _ = task.Exception; return false; }
        if (task.IsFaulted) return Stalled(opponent, task.Exception!.GetBaseException());
        if (task.IsCanceled || task.Result is not { } command) return Stalled(opponent, null);
        CommandResult result;
        try { result = ExecuteLocal(command); }
        catch (Exception e) when (e is not OutOfMemoryException) { return Stalled(opponent, e); }
        if (result.Accepted) { _refusals = 0; RefreshLocal(); return true; }
        if (_engine.Version != _refusedVersion) { _refusedVersion = _engine.Version; _refusals = 0; }
        _refusals++;
        refused(command, result.Error, _thinkingVersion);
        return false;
    }

    /// <summary>Core never asks a player who holds no Reaction to pass once a Reaction has resolved or the other player has passed (issue #644): the window is handed on or closed
    /// there, online and solo alike (the small timing leak that costs was accepted for the proclaim and entry windows in #639/#644). A window can still open on a player whose only
    /// option is the pass (Core does not decide that at the opening). Against a real opponent that pass is explicit, as bluffing is part of the game; solo against the practice bot
    /// there is no opponent to bluff, so silently pass on the player's behalf whenever declining is their only legal option (a real reaction, e.g. an actual Proclaim decision,
    /// still prompts).</summary>
    public bool StepPracticeReaction()
    {
        if (_engine is null || _tutorial is { FreePlay: false } || Online || _engine.WinnerId is not null) return false;
        if (!_engine.HasPendingChoice || _engine.PriorityPlayerId != _localSeat) return false;
        var enabled = _engine.QueryActions(_localSeat).Where(a => a.Enabled).ToArray();
        if (enabled is not [{ Type: "declineReaction" } only]) return false;
        var result = _engine.Execute(only.Command!);
        RefreshLocal();
        return result.Accepted;
    }

    /// <summary>The outgoing command payload: every GameCommand field except the acting seat and the expected
    /// version (the server binds both from the authenticated connection). A field missing here is silently
    /// dropped online, so the transport tests compare this against GameCommand by reflection (issue #303). Deck search
    /// (issue #312) adds no field: its commands ride Choice (a deck or a card definition id), Province, SourceIds and
    /// TargetId. The search's view fields (MatchView.PendingSearch, MatchView.ShownCards) travel inside MatchView itself,
    /// which this session deserializes as the core record, so they need no mapping here; the transport test
    /// SearchViewsCrossTheWire fails if a MatchView property is ever missing from the wire.</summary>
    public static object ToWire(GameCommand command) => new
    {
        type = command.Type,
        cardId = command.CardId,
        sourceIds = command.SourceIds,
        province = command.Province,
        clanDiscount = command.ClanDiscount,
        clanAllegiance = command.ClanAllegiance,
        assignments = command.Assignments,
        cardIds = command.CardIds,
        targetId = command.TargetId,
        abilityId = command.AbilityId,
        performerId = command.PerformerId,
        choice = command.Choice,
        deckPosition = command.DeckPosition,
        targetPlayerId = command.TargetPlayerId,
        goldAmount = command.GoldAmount,
        costOption = command.CostOption,
        selections = command.Selections,
        createdCard = command.CreatedCard,
        paymentDiscards = command.PaymentDiscards,
        provinces = command.Provinces
    };

    // Issue #1394 (C8): an action the server never answers (a connection that died without closing, a stalled server) no longer locks the table for ever. After a wait the table
    // is released and the player told; a late answer still arrives and is applied as usual.
    private long _submissions;
    private async Task ReleaseIfUnanswered(WebSocket? socket, long submission)
    {
        await Task.Delay(BusyTimeoutForTests ?? TimeSpan.FromSeconds(15));
        if (!Busy || submission != _submissions || !ReferenceEquals(_socket, socket)) return;
        Busy = false;
        Notice?.Invoke("The server has not answered your last action. It may still arrive; if the table does not move, use Reconnect.");
        Changed?.Invoke();
    }

    public async Task Submit(GameCommand command)
    {
        if (Busy) return;
        if (_tutorial is not null)
        {
            var lesson = _tutorial.Execute(command);
            if (!lesson.Accepted) Notice?.Invoke(lesson.Error ?? "That is not part of this step.");
            RefreshLocal();
            return;
        }
        if (_engine is not null && !Online)
        {
            CommandResult result;
            try { result = ExecuteLocal(command); }
            catch (Exception e) when (e is not OutOfMemoryException)
            {
                // Issue #1394: the engine rolled the command back; the player is told, the crash report gets the exception, and the match carries on from where it was.
                Report("command " + command.Type, e);
                Notice?.Invoke("That action failed because of an error in the game, and nothing changed. A crash report was saved; you can carry on.");
                RefreshLocal();
                return;
            }
            if (!result.Accepted) Notice?.Invoke(result.Error ?? "That action is unavailable.");
            RefreshLocal();
            return;
        }
        if (!Connected || Snapshot is null)
        {
            Notice?.Invoke("Connection lost. Reconnect to continue this match.");
            return;
        }
        Busy = true;
        Changed?.Invoke();
        var commandSocket = _socket;
        try
        {
            await Send(new Outgoing.Command("command", Guid.NewGuid().ToString("N"), command.ExpectedVersion, ToWire(command)));
            _ = ReleaseIfUnanswered(commandSocket, ++_submissions);
        }
        catch (Exception e) when (e is WebSocketException or OperationCanceledException or InvalidOperationException)
        {
            if (ReferenceEquals(_socket, commandSocket))
            {
                Busy = false;
                Notice?.Invoke("Could not send the action. Reconnect before continuing.");
                Changed?.Invoke();
            }
        }
    }

    /// <summary>A room code as the server writes it, from however it was typed or pasted: any case, with spaces or dashes.</summary>
    public static string CleanRoomCode(string? typed) => string.Concat((typed ?? "").Where(char.IsAsciiLetterOrDigit)).ToUpperInvariant();

    /// <param name="deck">This player's own deck. The room's creator decides by giving one that both play their own; without it the room has fixed decks, which only the checks use.</param>
    public async Task CreateOrJoin(string baseUrl, string? roomCode, bool published = false, Deck? deck = null)
    {
        var uri = ValidateServer(baseUrl);
        var generation = Generation; _attempts++;
        using var client = new HttpClient { BaseAddress = uri, Timeout = TimeSpan.FromSeconds(12) };
        var path = CleanRoomCode(roomCode) is not { Length: > 0 } code ? (deck is not null ? "rooms?scenario=" + CustomPractice.Scenario : published ? "rooms?scenario=" + PublishedContent.Scenario : "rooms") : $"rooms/{code}/join";
        // Before anything is asked for, so that a game that cannot play here takes no seat and opens no room (issue #1764).
        VersionProblem = null;
        var health = await Health(client);
        CheckVersion(health);
        var refereeId = RefereeFor(uri, health);
        client.DefaultRequestHeaders.Add(OnlineVersion.ProtocolHeader, Version.Protocol.ToString(System.Globalization.CultureInfo.InvariantCulture));
        client.DefaultRequestHeaders.Add(OnlineVersion.ContentHeader, Version.Content);
        var deviceKey = SealedConnection.NewKey();
        client.DefaultRequestHeaders.Add(SealedConnection.DeviceHeader, SealedConnection.KeyId(deviceKey));
        using var response = await client.PostAsync(path, null);
        if (!response.IsSuccessStatusCode)
            throw await Refusal(response);
        RoomSeat seat;
        try { seat = OnlineCodec.Unpack<RoomSeat>(await response.Content.ReadAsByteArrayAsync(), strict: false, MaximumAnswer); }
        catch (InvalidDataException e) { throw new InvalidOperationException("The server sent an invalid room response.", e); }
        seat = seat with { DeviceKey = deviceKey, RefereeId = refereeId };
        SeatCreated?.Invoke(seat, uri.ToString());
        // The seat is saved for Reconnect, but a match started while the server answered keeps the table (issue #1103).
        if (Generation != generation) throw new OperationCanceledException("A new match started while connecting. Your seat is saved; use Reconnect to join it.");
        (_deck, _deckGame) = (deck, 1);
        await Connect(uri, seat);
    }

    /// <summary>The server's own reason, when it gave one (it is full, or at its limit for the day).</summary>
    private async Task<Exception> Refusal(HttpResponseMessage response)
    {
        try
        {
            var error = OnlineCodec.Unpack(await response.Content.ReadAsByteArrayAsync(), MaximumAnswer)["error"];
            if (OnlineVersion.FromCode((error?["code"] as WireText)?.Text) is { } fit) return Refused(fit);
            if (response.StatusCode == System.Net.HttpStatusCode.ServiceUnavailable && error?["message"] is WireText { Text: { Length: > 0 and < 300 } reason }) return new InvalidOperationException(reason);
        }
        catch (InvalidDataException) { }
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return new InvalidOperationException("There is no room with this code on that server. Check the code.");
        if (response.StatusCode == System.Net.HttpStatusCode.Conflict) return new InvalidOperationException("This room already has two players.");
        return new InvalidOperationException("Could not enter the room. Check the server address and room code.");
    }

    private long _attempts; // connections asked for or given up; one that is no longer the latest when its server answers stands down
    public async Task Resume(string baseUrl, RoomSeat seat)
    {
        var uri = ValidateServer(baseUrl);
        var (generation, attempt) = (Generation, ++_attempts);
        VersionProblem = null;
        // The server may have changed since the seat was taken. One that does not answer here is left to the connection itself, which says what is wrong.
        using (var client = new HttpClient { BaseAddress = uri, Timeout = TimeSpan.FromSeconds(6) })
        {
            ServerReport? health = null;
            try { health = await Health(client); }
            catch (Exception e) when (e is HttpRequestException or OperationCanceledException or InvalidOperationException) { }
            if (Generation != generation) throw new OperationCanceledException("A new match started while connecting. Your seat is saved; use Reconnect to join it.");
            if (_attempts != attempt) throw new OperationCanceledException("This attempt to reconnect was replaced by a newer one.");
            if (health is { } known) CheckVersion(known);
        }
        if (Seat?.RoomCode != seat.RoomCode) _deck = null;
        await Connect(uri, seat);
    }

    private const int MaximumAnswer = 64 * 1024, MaximumTable = 16 * 1024 * 1024;
    private static async Task<ServerReport> Health(HttpClient client)
    {
        var said = ServerReport.From(await client.GetByteArrayAsync("health")) ?? throw new InvalidOperationException("That server is from another version of the game.");
        return HealthForTests?.Invoke(said) ?? said;
    }

    /// <summary>Issue #1764: compares this game with what the server says of itself. That is a claim and no proof, so it can only keep this game from playing.</summary>
    private void CheckVersion(ServerReport health)
    {
        var fit = OnlineVersion.Judge(Version.Protocol, Version.Content, health.Protocol, health.Content, health.OldestProtocol);
        if (!fit.CanPlay()) throw Refused(fit);
        if (fit == VersionFit.OlderButAccepted) UpdateAvailable?.Invoke();
    }

    private VersionException Refused(VersionFit fit)
    {
        VersionProblem = fit;
        VersionRefused?.Invoke();
        Changed?.Invoke();
        return new VersionException(fit);
    }

    private static Uri ValidateServer(string value)
    {
        if (!Uri.TryCreate(value.TrimEnd('/') + "/", UriKind.Absolute, out var uri) || (uri.Scheme != "https" && uri.Scheme != "http") || !string.IsNullOrEmpty(uri.UserInfo))
            throw new InvalidOperationException("Enter an HTTPS server address, or http://localhost:5210 for local play.");
        if (uri.Scheme == "http" && !uri.IsLoopback)
            throw new InvalidOperationException("Remote servers must use HTTPS to protect your player seat.");
        return uri;
    }

    /// <summary>Issue #1752: where a private match is played unless the player enters another address.</summary>
    public const string HostedServer = "https://play.l5r.online";

    /// <summary>Issue #1749: the hosted referees this version of the game trusts, by the public id of their key. The sealed connection proves that a server holds that key, so its address does not matter.</summary>
    private static readonly HashSet<string> KnownReferees = new(StringComparer.Ordinal) { "252a20e0a460a0b238976b8ba704e9615ff55957fbf5272577ed2c11aa1863a2" };

    /// <summary>Whether a seat may be played against the referee with this id. Only a server on this same computer may name a key that is not listed.</summary>
    internal static bool Trusts(Uri server, string? refereeId) => refereeId is not null && (server.IsLoopback || KnownReferees.Contains(refereeId));

    /// <summary>The referee key to expect at a server. What the server says here is only a claim: <see cref="Connect"/> has it proved.</summary>
    private static string RefereeFor(Uri server, ServerReport health)
    {
        return Trusts(server, health.RefereeId) ? health.RefereeId
            : throw new InvalidOperationException("This version of the game does not know that server, so it cannot check that the referee is genuine.");
    }

    private async Task Connect(Uri server, RoomSeat seat)
    {
        // A seat saved before issue #1729 has no device key. It can finish its game against a server on this computer, and nowhere else.
        var isSealed = seat.DeviceKey is not null;
        if (isSealed ? !Trusts(server, seat.RefereeId) : !server.IsLoopback) throw new InvalidOperationException("This seat cannot be checked against a referee this version of the game knows.");
        if (_engine is not null || Seat?.RoomCode != seat.RoomCode || Seat.PlayerId != seat.PlayerId) { Generation++; StopAutosave(); }
        Disconnect();
        _engine = null;
        _preparedReview = false;
        Snapshot = null; Room = null; DeckNeeded = false;
        Seat = seat; _seatServer = server.ToString(); _shownGame = seat.Game;
        MatchKey = server.AbsoluteUri + FairDeal.MatchName(seat.RoomCode, seat.Game);
        var connection = new CancellationTokenSource();
        var token = connection.Token;
        var outer = Outer();
        WebSocket socket = outer;
        ClientWebSocket Outer()
        {
            var made = new ClientWebSocket();
            // Issue #1394 (C8): a ping every 20 s and a 30 s limit on the answer, so a connection that died without closing (Wi-Fi, a laptop asleep) is found instead of waited on.
            made.Options.KeepAliveInterval = TimeSpan.FromSeconds(20); made.Options.KeepAliveTimeout = TimeSpan.FromSeconds(30);
            made.Options.SetRequestHeader("Authorization", "Bearer " + seat.SeatToken);
            return made;
        }
        _connection = connection;
        _socket = socket;
        var builder = new UriBuilder(new Uri(server, $"rooms/{Uri.EscapeDataString(seat.RoomCode)}/{(isSealed ? "sealed" : "play")}")) { Scheme = server.Scheme == "https" ? "wss" : "ws" };
        Busy = true;
        Changed?.Invoke();
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            await outer.ConnectAsync(builder.Uri, timeout.Token);
            token.ThrowIfCancellationRequested();
            if (isSealed)
            {
                WebSocket inner;
                try { inner = await SealedConnection.ConnectAsync(outer, seat.DeviceKey!, [seat.RefereeId!], timeout.Token); }
                // Issue #1754: a line that drops before the two ends know each other is tried once more, from the start. A referee that cannot prove itself is never tried again.
                catch (Exception e) when (e is IOException or WebSocketException or OperationCanceledException && !timeout.IsCancellationRequested && ReferenceEquals(_socket, socket))
                {
                    _socket = socket = outer = Outer();
                    await outer.ConnectAsync(builder.Uri, timeout.Token);
                    inner = await SealedConnection.ConnectAsync(outer, seat.DeviceKey!, [seat.RefereeId!], timeout.Token);
                }
                socket = inner;
                token.ThrowIfCancellationRequested();
                _socket = inner;
            }
            _onlineEvents = []; _encoder = new(OnlineWords.CountFor(OnlineVersion.FirstCompact)); (_answered, _sameCatalogue) = (false, false);
            await Send(new Outgoing.Hello("hello", Version.Protocol, Version.Content, !FullEventsForTests, LocalDisplayName, OnlineWords.CatalogueId), socket, token);
            _ = Receive(socket, token);
        }
        catch (Exception e)
        {
            if (ReferenceEquals(_socket, socket)) Disconnect();
            else { socket.Dispose(); connection.Dispose(); }
            if (e is AuthenticationException) throw new InvalidOperationException("The server could not prove that it is the genuine referee, so the game did not join. No move was sent.", e);
            throw;
        }
    }

    /// <summary>Network action templates deliberately omit actor/version. Bind from our authenticated view.</summary>
    internal static ActionOption[] Bind(ActionOption[] actions, MatchView view)
    {
        GameCommand Own(GameCommand command) => command with { PlayerId = view.ViewerId, ExpectedVersion = view.Version };
        return [.. actions.Select(a => a with
        {
            Command = a.Command is null ? null : Own(a.Command),
            Focus = a.Focus is null ? null : a.Focus with { Choices = [.. a.Focus.Choices.Select(c => c with { Command = Own(c.Command) })] }
        })];
    }

    private Task Send(object message)
    {
        var socket = _socket;
        var connection = _connection;
        if (socket is null || connection is null) throw new InvalidOperationException("Not connected.");
        return Send(message, socket, connection.Token);
    }

    private async Task Send(object message, WebSocket socket, CancellationToken token)
    {
        await _sendLock.WaitAsync(token);
        // Written only when it is its turn, because each message may point at the ones before it.
        try
        {
            if (!ReferenceEquals(socket, _socket)) return;
            if (_answered) (_encoder.Words, _encoder.SameCatalogue) = (OnlineWords.Count, _sameCatalogue);
            await socket.SendAsync(_encoder.Encode(OnlineMapper.Write(message)), WebSocketMessageType.Binary, true, token);
        }
        finally { _sendLock.Release(); }
    }

    /// <summary>Issue #1718: writes what this connection sends. A new connection starts a new one, because the server remembers nothing of the last.</summary>
    private OnlineEncoder _encoder = new(0);
    private volatile bool _answered, _sameCatalogue; // a server that answers a hello knows every word this game does; whether it has the same cards, it says

    private async Task Receive(WebSocket socket, CancellationToken token)
    {
        var decoder = new OnlineDecoder(MaximumTable);
        var buffer = new byte[16384];
        try
        {
            while (socket.State == WebSocketState.Open && !token.IsCancellationRequested)
            {
                using var message = new MemoryStream();
                WebSocketReceiveResult part;
                do
                {
                    part = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                    if (part.MessageType == WebSocketMessageType.Close) throw new WebSocketException("Closed by server.");
                    message.Write(buffer, 0, part.Count); BytesReceived += part.Count;
                    if (message.Length > MaximumTable) throw new InvalidOperationException("Server snapshot exceeds the supported size.");
                } while (!part.EndOfMessage);
                if (token.IsCancellationRequested || !ReferenceEquals(_socket, socket)) return;
                var body = decoder.Decode(message.ToArray());
                (_answered, _sameCatalogue) = (true, decoder.SameCatalogue);
                T Read<T>(string name) => OnlineMapper.Read<T>(body[name] ?? throw new InvalidDataException($"The server left out {name}."), strict: false);
                switch ((body["type"] as WireText)?.Text)
                {
                    case "deal":
                        await FollowDeal(OnlineMapper.Read<DealProgress>(body, strict: false), socket, token);
                        break;
                    case "state":
                        if (CardsNotAsSealed(body) is { } wrong)
                        {
                            Disconnect(); // first, so whoever hears the notice finds the match already left
                            Notice?.Invoke($"The cards are not the ones the server sealed ({wrong}), so the game left the match. Do not continue it.");
                            Changed?.Invoke();
                            return;
                        }
                        var view = Read<MatchView>("view");
                        // Issue #1394 (E1): after the first state, the server sends only the events after those this connection already holds; a gap means something was lost,
                        // so the connection is treated as interrupted and a reconnect brings the whole log again.
                        var eventsFrom = Read<int>("eventsFrom");
                        if (eventsFrom > 0)
                        {
                            if (eventsFrom != _onlineEvents.Length) throw new InvalidOperationException($"The server sent events from {eventsFrom}, but this table holds {_onlineEvents.Length}.");
                            view = view with { Events = [.. _onlineEvents, .. view.Events] };
                        }
                        _onlineEvents = view.Events;
                        // A rematch: another match at the same table, so whatever was remembered about the last one ends here.
                        if (Seat is { } playing && playing.Game != _shownGame) { _shownGame = playing.Game; Generation++; MatchKey = _seatServer + FairDeal.MatchName(playing.RoomCode, playing.Game); }
                        var actions = Read<ActionOption[]>("actions");
                        actions = Bind(actions, view);
                        Snapshot = new(NamedView(view), actions, "Private room", Read<string>("roomCode"), Read<bool[]>("playersConnected"));
                        Busy = false;
                        Changed?.Invoke();
                        break;
                    case "room":
                        Room = OnlineMapper.Read<RoomStatus>(body, strict: false);
                        if (Snapshot is { } shown) Snapshot = shown with { View = NamedView(shown.View) };
                        RoomChanged?.Invoke(Room);
                        Changed?.Invoke();
                        break;
                    case "commandResult":
                        // An accepted acknowledgment precedes its state; keep controls locked until that state arrives.
                        Busy = Read<bool>("accepted");
                        if (body["error"] is WireObject refusal) Notice?.Invoke((refusal["message"] as WireText)?.Text ?? "Action rejected.");
                        Changed?.Invoke();
                        break;
                    case "error":
                        Busy = false;
                        var (code, words) = ((body["error"]?["code"] as WireText)?.Text, (body["error"]?["message"] as WireText)?.Text);
                        if (OnlineVersion.FromCode(code) is { } fit)
                        {
                            Disconnect(); // first: the server closes the connection next, and that must not read as an interruption
                            Notice?.Invoke(Refused(fit).Message);
                            return;
                        }
                        if (code == "deck_not_ready") { _deck = null; DeckNeeded = true; }
                        Notice?.Invoke(words ?? "The server rejected the request.");
                        Changed?.Invoke();
                        break;
                }
            }
        }
        catch (OperationCanceledException) { }
        // Issue #1394 (C9): any failure reading a message (not only the three expected kinds: a field missing from a message throws KeyNotFoundException) ends this connection visibly;
        // before, the loop ended silently and the session went on reporting itself connected while nothing more could ever arrive.
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            if (!token.IsCancellationRequested && ReferenceEquals(_socket, socket))
            {
                // An unexpected kind is reported for the crash report, and the socket is aborted so the session no longer claims a connection nothing can arrive on; it stays a
                // private table (Online), exactly as after a dropped connection, with Reconnect offered.
                if (e is not (WebSocketException or IOException or InvalidDataException or InvalidOperationException)) { Failure?.Invoke("online message", e); socket.Abort(); }
                Notice?.Invoke("Connection interrupted. Your seat is saved; use Reconnect to resume.");
            }
        }
        finally
        {
            if (!token.IsCancellationRequested && ReferenceEquals(_socket, socket))
            {
                Busy = false;
                Changed?.Invoke();
            }
        }
    }

    private SealedTable? _sealedTable; private string? _sealedSeat;

    /// <summary>Issue #1717: checks every card the server shows against the decks it sealed. What it sealed is remembered over a reconnect, so it cannot start over with other decks.</summary>
    private string? CardsNotAsSealed(WireNode state)
    {
        if (Seat is not { } seat) return null;
        if (state["seals"] is not WireList seals) return seat.DeviceKey is null ? null : "no seals"; // only a seat on this computer may play a match without them
        if ((state["game"] as WireNumber)?.Value != seat.Game) return "another game";
        var match = FairDeal.MatchName(seat.RoomCode, seat.Game);
        if (_sealedTable is null || _sealedSeat != match + "/" + seat.PlayerId) { _sealedTable = new(match, seat.PlayerId); _sealedSeat = match + "/" + seat.PlayerId; }
        return _sealedTable.Problem(OnlineMapper.Read<DeckSeal[]>(seals, strict: false), state["openings"] is { } openings ? OnlineMapper.Read<CardOpening[]>(openings, strict: false) : null, state["view"] ?? WireObject.Empty);
    }

    internal sealed record DealProgress(string RefereeCommitment, string?[] Commitments, byte[]?[]? Values, int Game = 1, string?[]? DeckCommitments = null, byte[]? DeckSalt = null);

    /// <summary>Issue #1717: this player's part of the shared deal. The game reveals its value only when it has all three commitments, and stops if one of them ever changes: a changed
    /// commitment would let somebody pick their value after seeing ours. The two decks are fixed the same way before any value is revealed (issue #1759).</summary>
    private async Task FollowDeal(DealProgress deal, WebSocket socket, CancellationToken token)
    {
        if (Seat is not { DeviceKey: { } deviceKey } seat) throw new InvalidOperationException("This seat takes no part in a deal.");
        // The next game may begin only when the last one shown here is over; after a reconnection this game cannot know, and follows the server.
        var follows = deal.Game == seat.Game || (deal.Game > seat.Game && (Snapshot is null || Snapshot.View.WinnerId is not null));
        if (follows && deal.Game != seat.Game) { Seat = seat = seat with { Game = deal.Game, Commitments = null }; _onlineEvents = []; }
        var match = FairDeal.MatchName(seat.RoomCode, seat.Game);
        var value = FairDeal.PlayerValue(deviceKey, match, seat.PlayerId);
        var ownDeck = deal.DeckCommitments?[seat.PlayerId];
        DeckNeeded = follows && deal.DeckCommitments is not null && ownDeck is null && !(_deck is not null && _deckGame == deal.Game);
        if (follows && (deal.Commitments is not [{ } _, { } _] || deal.DeckCommitments?.Any(d => d is null) == true))
        {
            if (deal.Commitments[seat.PlayerId] is null) await Send(new Outgoing.Commit("commit", seat.Game, FairDeal.Commitment(match, seat.PlayerId, value)), socket, token);
            if (deal.DeckCommitments is not null && ownDeck is null && !DeckNeeded) await Send(new Outgoing.DeckChoice("deck", seat.Game, _deck), socket, token);
            Busy = false; // waiting for the other player to join or to choose a deck
            Changed?.Invoke();
            return;
        }
        var commitments = string.Join('|', [deal.RefereeCommitment, .. deal.Commitments, .. deal.DeckCommitments ?? []]);
        if (!follows || !FairDeal.IsCommitment(deal.RefereeCommitment) || !FairDeal.Opens(deal.Commitments[seat.PlayerId], match, seat.PlayerId, value)
            || (ownDeck is not null && _deck is not null && !(deal.DeckSalt is { Length: FairDeal.ValueBytes } salt && ownDeck == FairDeal.DeckCommitment(match, seat.PlayerId, _deck, salt)))
            || (seat.Commitments is { } known && known != commitments)
            || (deal.Values is { } values && !(values.Length == 2 && FairDeal.Opens(deal.Commitments[0], match, 0, values[0]) && FairDeal.Opens(deal.Commitments[1], match, 1, values[1]))))
        {
            Disconnect(); // first, so whoever hears the notice finds the match already left
            Notice?.Invoke("The server changed how this match was dealt, so the game left it. Do not continue this match.");
            Changed?.Invoke();
            return;
        }
        if (seat.Commitments is null) { Seat = seat with { Commitments = commitments }; SeatCreated?.Invoke(Seat, _seatServer); } // saved before our value leaves
        if (deal.Values is null) await Send(new Outgoing.Reveal("reveal", seat.Game, value), socket, token);
    }

    public void Disconnect()
    {
        BattleValuesReview = false; _tutorial = null; _attempts++;
        _connection?.Cancel();
        _socket?.Dispose();
        _connection?.Dispose();
        _socket = null;
        _connection = null;
        Busy = false;
    }

    // Pending asynchronous sends may still release this managed semaphore after Disconnect.
    public void Dispose() { FlushAutosave(); Disconnect(); }
}
