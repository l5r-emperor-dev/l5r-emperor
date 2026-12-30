using System.Text.Json;
using System.Text.Json.Serialization;
using L5R.Core;

namespace L5R.Server;

public static class Protocol
{
    // The one constant both ends advertise (MatchEngine.ProtocolVersion): a peer that does not know the
    // current command/state members rejects them (UnmappedMemberHandling.Disallow), so a schema change is a
    // new protocol and the handshake refuses the older one rather than failing every command.
    public const int Version = MatchEngine.ProtocolVersion;
    public const string ContentVersion = MatchEngine.ContentVersion;
    public const int MaximumMessageBytes = 32 * 1024;

    public static JsonSerializerOptions Json { get; } = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };
}

/// <summary>Issue #1764: the versions a server speaks. Only the tests run one with other numbers than this build's.</summary>
public sealed record ServerVersions(int Protocol, int OldestProtocol, string Content)
{
    public static ServerVersions Current { get; } = new(L5R.Server.Protocol.Version, OnlineVersion.OldestAccepted, L5R.Server.Protocol.ContentVersion);
    public VersionFit Judge(int game, string? content) => OnlineVersion.Judge(game, content, Protocol, Content, OldestProtocol);
}

/// <summary>What /health answers. A game from before a field was added ignores it, and a game must do without any but the first three.</summary>
/// <param name="OldestProtocolVersion">The oldest game that may play here (issue #1764).</param>
/// <param name="RefereeId">Public. The game trusts it from here only when the server is on the same computer.</param>
/// <param name="Commit">Which build runs here; null when the build could not tell.</param>
public sealed record HealthReport(string Status, int ProtocolVersion, string ContentVersion, int OldestProtocolVersion, string RefereeId, string? Commit, bool? LocalChanges, DateOnly? BuildDate);

public sealed record SeatReservation(string RoomCode, int PlayerId, string SeatToken,
    int ProtocolVersion = Protocol.Version, string ContentVersion = Protocol.ContentVersion);

/// <param name="EventDeltas">Issue #1394 (E1): the client keeps the event log itself, so each state after the first carries only the events it has not been sent
/// (<see cref="StateMessage.EventsFrom"/>). A client that does not ask gets the whole log in every state, as before.</param>
public sealed record ClientHello(string Type, int ProtocolVersion, string ContentVersion, bool EventDeltas = false, string? PlayerName = null);

/// <summary>Issue #1717: a player's commitment to their part of this game's deal. Every message about a deal or a rematch names its game, so one that arrives late cannot touch the next game.</summary>
public sealed record ClientCommit(string Type, int Game, string Commitment);
/// <summary>Issue #1759: the deck a player brings to this game.</summary>
public sealed record ClientDeck(string Type, int Game, Deck Deck);
/// <summary>Issue #1717: a player opens their commitment, once they have seen all three.</summary>
public sealed record ClientReveal(string Type, int Game, byte[] Value);
/// <summary>Issue #1759: what a player wants after a finished game.</summary>
/// <param name="Choice"><see cref="Rematch.Same"/>, <see cref="Rematch.NewDeck"/> or <see cref="Rematch.Decline"/>. Accepting the opponent's offer is making the same one.</param>
/// <param name="Declines">The offer being declined, so that a newer one the player has not seen is not declined with it.</param>
public sealed record ClientRematch(string Type, int Game, string Choice, string? Declines = null);
/// <summary>A player leaves the room for good.</summary>
public sealed record ClientLeave(string Type);
public static class Rematch { public const string Same = "same", NewDeck = "newDeck", Decline = "decline"; }
/// <summary>Issue #1759: who is in the room and what they offer after a game. DeclinedBy is set only in the message that tells of it.</summary>
public sealed record RoomMessage(string Type, string RoomCode, int Game, string?[] Names, bool[] Connected, bool[] Left, string?[] Offers, int? DeclinedBy = null);
/// <summary>Issue #1717: where the shared deal stands. Values stays null until both players have revealed, so neither can see the other's first. The referee's own is never in it.</summary>
/// <param name="DeckCommitments">Issue #1759: null for a match with fixed decks; otherwise each player's, null until they have chosen.</param>
/// <param name="DeckSalt">The receiver's own (<see cref="FairDeal.DeckSalt"/>), with which they check that their deck is the one they sent.</param>
public sealed record DealMessage(string Type, string RoomCode, string Scenario, string RefereeCommitment, string?[] Commitments, byte[]?[]? Values, int Game = 1, string?[]? DeckCommitments = null, byte[]? DeckSalt = null);

public sealed record CommandEnvelope(string Type, string CommandId, long ExpectedVersion, WireGameCommand Command);

// Actor and expected version deliberately do not exist inside the command payload.
// Every other GameCommand field must be listed here AND in MatchSession's outgoing mapping, or it is silently
// dropped online (DeckPosition and TargetPlayerId were, until issue #303 added GoldAmount and a test that
// compares this record against GameCommand by reflection).
public sealed record WireGameCommand(string Type, string? CardId = null, string[]? SourceIds = null,
    int? Province = null, bool ClanDiscount = false, bool ClanAllegiance = false,
    Dictionary<string, int>? Assignments = null, string[]? CardIds = null, string? TargetId = null, string? AbilityId = null, string? PerformerId = null, string? Choice = null,
    string? DeckPosition = null, int? TargetPlayerId = null, int? GoldAmount = null, string? CostOption = null, SlotSelection[]? Selections = null, string? CreatedCard = null,
    Dictionary<string, string>? PaymentDiscards = null, int[]? Provinces = null)
{
    public GameCommand BindToSeat(int playerId, long expectedVersion) => new(
        Type, playerId, expectedVersion, CardId, SourceIds, Province,
        ClanDiscount, ClanAllegiance, Assignments, CardIds, TargetId, AbilityId, PerformerId, Choice,
        DeckPosition, TargetPlayerId, GoldAmount, CostOption, Selections, CreatedCard, PaymentDiscards, Provinces);

    public static WireGameCommand FromCore(GameCommand command) => new(command.Type,
        command.CardId, command.SourceIds, command.Province, command.ClanDiscount,
        command.ClanAllegiance, command.Assignments, command.CardIds, command.TargetId, command.AbilityId, command.PerformerId, command.Choice,
        command.DeckPosition, command.TargetPlayerId, command.GoldAmount, command.CostOption, command.Selections, command.CreatedCard, command.PaymentDiscards, command.Provinces);
}

// Gold/TargetGold (issue #303): the engine's Gold quotes for the option, so an online client renders the same
// payment panel from the server's authoritative numbers and never derives a cost.
public sealed record AvailableAction(string Type, string Label, bool Enabled, string? Reason,
    WireGameCommand? Command, string? CardId, string[]? TargetIds, int[]? Provinces, PurchaseQuote? Quote,
    GoldQuote? Gold = null, Dictionary<string, GoldQuote>? TargetGold = null, TargetSlotOption[]? Slots = null, bool NoTarget = false,
    AlternativeCostView? AlternativeCost = null, MoveDestinationView? Movement = null, AttackCueView? Attack = null, string[]? DecisionCandidateIds = null, string? DecisionLabel = null,
    int? ProvinceOwner = null, // issue #1672: whose province a pending answer names, for a click on the table
                               // Issue #1764: what an option says beyond its command. Online tables did without these until the contract test (OnlineContract.cs) found that the game reads them.
    string? MoveTo = null, string? ChoiceLabel = null, WireReactionFocus? Focus = null, bool Default = false, bool NewTarget = false,
    Dictionary<string, string>? ControlRefusals = null, AssignmentRules? Assignment = null)
{
    public static AvailableAction FromCore(ActionOption action) => new(action.Type, action.Label,
        action.Enabled, action.Reason, action.Command is null ? null : WireGameCommand.FromCore(action.Command),
        action.CardId, action.TargetIds, action.Provinces, action.Quote, action.Gold, action.TargetGold, action.Slots, action.NoTarget, action.AlternativeCost, action.Movement, action.Attack, action.DecisionCandidateIds, action.DecisionLabel, action.ProvinceOwner,
        action.MoveTo, action.ChoiceLabel, action.Focus is { } focus ? new(focus.Prompt, focus.Role, focus.CardType, [.. focus.Choices.Select(c => new WireReactionFocusChoice(c.CardId, c.Affected, WireGameCommand.FromCore(c.Command)))]) : null,
        action.Default, action.NewTarget, action.ControlRefusals, action.Assignment);
}

/// <summary><see cref="ReactionFocusView"/>, with its commands as they cross the wire.</summary>
public sealed record WireReactionFocus(string Prompt, string Role, string CardType, WireReactionFocusChoice[] Choices);
public sealed record WireReactionFocusChoice(string CardId, bool Affected, WireGameCommand Command);

public sealed record ServerError(string Code, string Message);

/// <param name="EventsFrom">Issue #1394 (E1): for a client that asked for event deltas, the number of events it already has; View.Events then holds only the events after them.
/// 0: View.Events is the whole log.</param>
/// <param name="Seals">Issue #1717: the deck orders sealed since the last state on this connection (<see cref="SealedTable"/>).</param>
/// <param name="Openings">The proof of each card this state shows for the first time on this connection.</param>
public sealed record StateMessage(string Type, string RoomCode, int PlayerId, long Sequence,
    MatchView View, AvailableAction[] Actions, bool[] PlayersConnected,
    int ProtocolVersion = Protocol.Version, string ContentVersion = Protocol.ContentVersion, int EventsFrom = 0, int Game = 1,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DeckSeal[]? Seals = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CardOpening[]? Openings = null);

/// <summary>A message already written as JSON: a <see cref="StateMessage"/> in which the cards have the numbers players may see (issue #1717).</summary>
public sealed record WrittenMessage(byte[] Json);

public sealed record CommandReply(string Type, string CommandId, bool Accepted, bool Duplicate,
    long Sequence, ServerError? Error = null);

public sealed record ErrorMessage(string Type, ServerError Error,
    int ProtocolVersion = Protocol.Version, string ContentVersion = Protocol.ContentVersion);

/// <param name="DeviceId">Issue #1729: the device key this seat was reserved with (<see cref="SealedConnection.KeyId"/>). A seat that names one is played only over a connection sealed with it.</param>
public sealed record SeatCredential(int PlayerId, string TokenHash, string? DeviceId = null);
public sealed record CommandReceipt(int PlayerId, string CommandId, string PayloadHash, long Version);

// Entirely server-private: contains secret deck order/seed and token hashes.
// MatchKey (issue #1717) deals and shuffles the whole match; a room saved before it has none and keeps its seed.
// Game (issue #1759) counts the matches played in this room; everything else here is about the present one.
// Only DealMessage, StateMessage, RoomMessage, CommandReply and ErrorMessage may cross the wire.
public sealed record PersistedRoom(int StorageVersion, string RoomCode, DateTimeOffset CreatedAt,
    SeatCredential[] Seats, ReplayRecord Replay, CommandReceipt[] Receipts, byte[]? MatchKey = null, SharedDeal? Deal = null, int Game = 1);

/// <summary>Issue #1717: a match whose key both players contribute to. It has no cards until MatchKey is set. Secret is the referee's value, chosen with the room.</summary>
/// <param name="Decks">Issue #1759: the players' own decks until the cards are dealt; after that they are in the replay.</param>
public sealed record SharedDeal(byte[] Secret, string?[] Commitments, byte[]?[] Values, Deck?[]? Decks = null);

public sealed class RoomException(string code, string message, int statusCode = 400) : Exception(message)
{
    public string Code { get; } = code;
    public int StatusCode { get; } = statusCode;
}
