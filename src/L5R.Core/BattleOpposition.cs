namespace L5R.Core;

// Issue #1546 (Mendon, 2026-12-14): Ring of Earth -- "After the resolution of a battle that you won, if there were ever any enemy units at that battlefield and none of your Personalities were destroyed
// during the battle" -- and False Ring of Air -- "a battle in which there was ever a unit on the opposing side" -- were read from the armies left at the resolution. A player whose battle actions destroyed
// or sent home every enemy unit before the resolution had won an opposed battle, and was offered neither Ring. From rules revision 9 each player's PlayerState.EnemyUnitsEverAtBattle records it, seen
// before and after every command while a battle is fought; a game recorded earlier replays with the armies at the resolution, as it was played.

public sealed partial class MatchEngine
{
    private bool TracksBattleOpposition => _state.RulesRevision >= 9;

    /// <summary>Apply's head and tail: each player who has an enemy unit (a Personality or Follower of the other player) at the current battlefield now has faced one in this battle.</summary>
    private void NoteBattleOpposition()
    {
        if (!TracksBattleOpposition || _state.Phase != Phase.Battle || _state.CurrentBattleProvince is not int battlefield) return;
        foreach (var player in _state.Players)
            if (!player.EnemyUnitsEverAtBattle && _state.Cards.Values.Any(c => c.OwnerId != player.Id && c.Zone == Zone.Battlefield && c.ProvinceIndex == battlefield
                    && Definition(c).Type is CardType.Personality or CardType.Follower))
                player.EnemyUnitsEverAtBattle = true;
    }

    /// <summary>The Rings' "ever any enemy units at that battlefield": enemies at the resolution, or (from revision 9) at any point of the battle.</summary>
    private bool EverOpposed(int playerId, CardInstance[] enemiesAtResolution) =>
        enemiesAtResolution.Length > 0 || TracksBattleOpposition && Player(playerId).EnemyUnitsEverAtBattle;
}
