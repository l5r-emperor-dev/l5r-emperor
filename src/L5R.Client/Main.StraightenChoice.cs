using L5R.Core;

namespace L5R.Client;

// The Straighten Phase's remain-bowed choices (declineStraighten), one card at a time (Mendon, 2026-11-30). The engine names the first unanswered card in alphabetical
// order (PendingChoice.CardId); the sidebar shows that card and only its two options (Straighten, Leave bowed) as soon as the phase asks, so the player need not
// find it. Clicking another highlighted remain-bowed card answers that one first instead; after any answer the choice returns to the engine's first unanswered card.
public partial class Main
{
    private string? _straightenFocus;

    /// <summary>The remain-bowed cards this player is still asked about (each has its own options).</summary>
    private HashSet<string> StraightenChoiceCardIds() => View.PendingChoice is { Type: "declineStraighten" } pending && pending.PlayerId == View.ViewerId
        ? Actions.Where(a => a.Type == "declineStraighten" && a.CardId is not null).Select(a => a.CardId!).ToHashSet(StringComparer.Ordinal) : [];

    /// <summary>The card whose choice the sidebar shows: the one the player clicked, else the engine's first unanswered card. Null outside the choice.</summary>
    private string? StraightenFocusId
    {
        get
        {
            var cards = StraightenChoiceCardIds();
            if (cards.Count == 0) return null;
            if (_straightenFocus is { } picked && cards.Contains(picked)) return picked;
            return View.PendingChoice?.CardId is { } named && cards.Contains(named) ? named : cards.Order(StringComparer.Ordinal).First();
        }
    }

    /// <summary>A click on a remain-bowed card still to answer: its choice goes to the sidebar. False for any other card.</summary>
    private bool FocusStraightenChoice(CardView card)
    {
        if (!StraightenChoiceCardIds().Contains(card.Id)) return false;
        if (StraightenFocusId != card.Id) { _straightenFocus = card.Id; _decisionSelection = null; }
        RenderInspector(); Highlight();
        return true;
    }
}
