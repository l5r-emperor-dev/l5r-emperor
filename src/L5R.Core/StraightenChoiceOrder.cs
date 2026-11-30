using System.Text.Json.Serialization;

namespace L5R.Core;

// The Straighten Phase's optional straightening (declineStraighten), one card at a time (Mendon, 2026-11-30). A player with several cards that may remain bowed
// (Bayushi Rentatsu, P'an Ku, a choose-straighten card) answers each of them in turn: the pending choice names the first unanswered card in alphabetical order
// (PendingChoice.CardId, which the client selects so its choice shows at once), and each card is offered "Straighten" or "Leave bowed". A card may be answered out
// of order; the choice then names the first unanswered card again, and so on until every card is answered, when the phase straightens everything else.
// The earlier one-command answer (CardIds: the cards to leave bowed, every other card straightened) is still accepted, so replays, bots and older clients keep working.
public sealed partial class MatchState
{
    /// <summary>The optional-straighten cards answered so far in this Straighten Phase; null outside one. Omitted from a saved state until used.</summary>
    [JsonPropertyOrder(23700)]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? StraightenAnswered { get; set; }

    /// <summary>Of those, the cards to be left bowed.</summary>
    [JsonPropertyOrder(23701)]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? StraightenKept { get; set; }
}

public sealed partial class MatchEngine
{
    internal const string StraightenKeep = "keep";
    internal const string StraightenNow = "straighten";

    /// <summary>The cards whose straightening this Straighten Phase still asks about, alphabetically by name (then by id).</summary>
    private string[] UnansweredOptionalStraighten(int playerId) => EligibleForOptionalStraighten(playerId)
        .Where(id => _state.StraightenAnswered?.Contains(id) != true)
        .OrderBy(id => Definition(Card(id)).Name, StringComparer.OrdinalIgnoreCase).ThenBy(id => id, StringComparer.Ordinal).ToArray();

    private static string StraightenPrompt(int left) =>
        left > 1 ? $"This card may remain bowed instead of straightening. {left} remain-bowed choices are left." : "This card may remain bowed instead of straightening.";

    /// <summary>Opens the choice at the first card, or returns false when no card asks.</summary>
    private bool BeginOptionalStraighten(PlayerState player)
    {
        _state.StraightenAnswered = null; _state.StraightenKept = null;
        var order = UnansweredOptionalStraighten(player.Id);
        if (order.Length == 0) return false;
        _state.PendingChoice = new("declineStraighten", player.Id, order[0], StraightenPrompt(order.Length));
        return true;
    }

    /// <summary>One card answered: the choice moves to the first card still unanswered, or the phase straightens once none is left.</summary>
    private void AnswerOptionalStraighten(PendingChoice pending, GameCommand command, HashSet<string> eligible)
    {
        var id = command.CardId;
        Require(id is not null && eligible.Contains(id) && _state.StraightenAnswered?.Contains(id) != true, "That card's straightening is not being asked about.");
        (_state.StraightenAnswered ??= []).Add(id!);
        if (command.Choice == StraightenKeep) (_state.StraightenKept ??= []).Add(id!);
        var left = UnansweredOptionalStraighten(pending.PlayerId);
        if (left.Length > 0) { _state.PendingChoice = pending with { CardId = left[0], Prompt = StraightenPrompt(left.Length) }; return; }
        var kept = _state.StraightenKept?.ToArray() ?? [];
        _state.StraightenAnswered = null; _state.StraightenKept = null; _state.PendingChoice = null;
        FinishStraightening(Player(pending.PlayerId), kept);
    }

    /// <summary>The options: every unanswered card, first the one the choice names, each with "Straighten" before "Leave bowed" (so a player or bot that takes the
    /// first option each time straightens everything, as the old "Straighten all eligible cards" did).</summary>
    private IEnumerable<ActionOption> OptionalStraightenActions(int playerId)
    {
        if (_state.PendingChoice is not { Type: "declineStraighten" } pending || pending.PlayerId != playerId) yield break;
        var order = UnansweredOptionalStraighten(playerId);
        foreach (var id in order.OrderBy(id => id == pending.CardId ? 0 : 1))
        {
            var name = Definition(Card(id)).Name;
            yield return new("declineStraighten", $"Straighten {name}", true, null, new("declineStraighten", playerId, _state.Version, CardId: id, Choice: StraightenNow), CardId: id, TargetIds: order);
            yield return new("declineStraighten", $"Leave {name} bowed", true, null, new("declineStraighten", playerId, _state.Version, CardId: id, Choice: StraightenKeep), CardId: id, TargetIds: order);
        }
    }
}
