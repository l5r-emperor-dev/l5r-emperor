namespace L5R.Core;

// Issue #1644: one answer to "may this Personality be assigned to an attacking army now?", for the attack units the engine offers and for the bots, which read it from
// CardView.MayNotAttack. Each bar here is one Assign itself enforces on an attacker (MatchEngine.Assign): a "may not attack" restriction, Delayed Arrival, a Shieldman in
// the unit, Hotei's Contentment and the assign movement locks (Too Close to Home, The Khan's Estate, Otomo Suikihime, Fudo's Charging tokens). Star-Crossed Lovers' bar
// depends on where the other units go, so only Assign checks it.
public sealed partial class MatchEngine
{
    private bool MayNotBeAssignedToAttack(CardInstance card) =>
        Definition(card).Type == CardType.Personality
        && (RestrictionBarsAssignment(card, isDefender: false) || DelayedArrivalBarsAttacker(card, attacking: true) || UnitHasShieldman(card) || HoteiLocked(card)
            || MovementLocked(card, MovementKinds.Assign) || MovementLocked(card, MovementKinds.AssignAttack)
            || SuikihimeMovementLocked(card, MovementKinds.Assign) || PromoMovementLocked(card, MovementKinds.Assign));
}
