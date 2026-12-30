using L5R.Core;

namespace L5R.AI;

// Issue #1774: Border Keep as Mendon uses it, from 161 of his games. Off unless named.
//   hlBorder  the first ability (own first turn) digs for Holdings: with two or more Personalities showing it throws them, the face-down cards and the Holdings the bot cannot pay for. The second (once a
//             game) waits. On turn 1 it is used only when one Holding at most shows once the first is spent; later, when no Personality in the row can be bought and there is the Gold for one: it
//             throws what is not a Personality, and the Personalities beyond the bot's whole production. Mendon, 2026-12-30: "It burned through its border keep second ability on the first turn, not
//             leaving it in reserve for a later turn when it might have been more useful."
public static partial class TrainingOpponent
{
    /// <summary>hlBorder: the Province cards this use throws back; empty when the ability is not used now.</summary>
    private static string[] BorderCards(Ctx x, string ability, string[] offered)
    {
        var row = x.Self.Provinces.Where(p => !p.Destroyed && p.Card is not null && offered.Contains(p.Card.Id)).Select(p => p.Card!).ToArray();
        static bool Is(CardView c, CardType type) => c.FaceUp && c.Definition?.Type == type;
        static bool Hidden(CardView c) => !c.FaceUp || c.Definition is null;
        var ready = Ready(x); var people = row.Count(c => Is(c, CardType.Personality));
        if (ability == "border-first") return people < 2 ? [] : Ids(c => Is(c, CardType.Personality) || Hidden(c) || EffectiveCost(x, c) > ready);
        if (x.Self.TurnsTaken <= 1)
            return row.Count(c => Is(c, CardType.Holding)) > 1 || x.Actions.Any(a => a.Enabled && a.Command?.AbilityId == "border-first") && people >= 2 ? [] : Ids(c => !Is(c, CardType.Holding));
        var price = OwnBodies(x).Select(c => (double)EffectiveCost(x, c)).DefaultIfEmpty(5).Average();
        return ready < price || row.Any(c => Is(c, CardType.Personality) && EffectiveCost(x, c) <= ready) ? [] : Ids(c => !Is(c, CardType.Personality) || EffectiveCost(x, c) > Capacity(x));
        string[] Ids(Func<CardView, bool> thrown) => [.. row.Where(thrown).Select(c => c.Id)];
    }
}
