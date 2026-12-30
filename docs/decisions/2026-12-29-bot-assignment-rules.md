# Assignment rules: told in advance, obeyed by every bot (#1739)

**Asked by Mendon, 2026-12-29:** every bot follows the rules for Hunger, Star-Crossed Lovers and two Personalities who may not share a battlefield.

**What was wrong.** The engine enforced all three, for players and bots alike. It never said so in advance, so a bot learned of a rule only from the refusal and sent much the same army again. 17 of 2,711 arena games ended that way.

**What changed**

- Every "attack" and "assignDefense" option carries `Assignment` (`AssignmentRules.cs`) while a rule applies: who must be assigned, which battlefields are closed to whom, and who may not go together. It holds public facts only and is null otherwise.
- The offered "assign everyone" command no longer names a pair the engine would refuse. Both may still be chosen, for different battlefields.
- Every bot decision passes through `WithinAssignmentRules` last, whatever plan, rule or search made it. Those who must go are placed first; of two who may not meet, the one with more Force keeps the plan's place and the other goes to another battlefield of the plan or stays home.

**Reading of "if possible" (mine, not a ruling).** Hunger ("assign this Personality to attack if possible") and Spiritual Manipulation ("if legal") no longer demand a Personality who may not be assigned to attack (a Shieldman in the unit, for example), or one whose every battlefield is closed to him by a card already there or by another Personality who must go. Before, a player in that position had no legal choice at all. A Personality who may go is still demanded, even when that keeps another, uncompelled one home.

**A Cavalry unit may wait (R-124, Mendon, 2026-12-29; #1743).** A Cavalry Personality with Hunger may stay home in the Infantry Maneuvers Segment and go in the Cavalry one. He is still demanded at once when nobody may be assigned in the Cavalry segment (Incredible Tragedy), and in the additional Infantry segment after it (Hidden Falls Dojo).

Readings that go with it (mine, not rulings): the same holds for the target of Spiritual Manipulation, whose text also says only "assign". "If possible" is judged when the Cavalry segment comes, so a Personality held back who can no longer go by then (his Star-Crossed Lover took the only battlefield, or an additional Attack Phase already assigned its one Personality) is not demanded.
