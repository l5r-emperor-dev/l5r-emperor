using L5R.AI;
using L5R.Core;

// Issue #1816 (Mendon): no bot takes an ability or Strategy that would change nothing. Found in his game: Hard played The Power of One ("Choose your performing Commander: Straighten his unit") in the Open
// phase with its only Personality already straight, a move its rules had ruled out and its look-ahead then chose.
internal static class UselessActionTests
{
    public static readonly (string Name, Action Test)[] Tests =
    [
        ("no bot straightens a unit that is already straight, on any of several deals; with him bowed the card is still weighed", PowerOfOne),
        ("the engine's answer: what an action spends is not an effect; a straightening, a draw, a decision or a Reaction that alters the outcome is", ChangesNothing),
        ("a Reaction is weighed while the action it answers creates a card", ReactionToACreation),
        ("Ikoma Tsukasa, who may target either player's cards, bows the enemy's and straightens the bot's own", Tsukasa),
        ("Isawa Kaname: every level shoots only what the shot destroys, her Reaction counted, and passes otherwise (issue #1837)", KanameShots),
        ("Isawa Kaname out of Koshin Keep: every level destroys the whole army but a Shieldman's unit, which is never shot at, then passes (issue #1837)", KanameAtKoshinKeep),
    ];

    private const string PowerOfOneCard = "oracle-l5r-8265", Commander = "oracle-l5r-1765";
    private static void Check(bool ok, string message) { if (!ok) throw new Exception(message); }

    private static (MatchEngine Game, int Seat, CardInstance Card, CardInstance Hero) Position(bool bowed, int version = 0)
    {
        // As in his game: the other player's Action Phase, and that player has just passed, so a pass ends the phase.
        var s = MatchEngine.CreateStarterMatch().State; var seat = 1 - s.ActivePlayerId;
        s.Phase = Phase.Action; s.PriorityPlayerId = seat; s.PendingChoice = null; s.ConsecutivePasses = 1; s.Version += version;
        foreach (var id in s.Players[seat].Hand) s.Cards.Remove(id);
        s.Players[seat].Hand.Clear();
        var hero = new CardInstance { Id = "fx-hero", DefinitionId = Commander, OwnerId = seat, Zone = Zone.Home, FaceUp = true, Bowed = bowed }; s.Cards.Add(hero.Id, hero);
        var card = new CardInstance { Id = "fx-one", DefinitionId = PowerOfOneCard, OwnerId = seat, Zone = Zone.Hand }; s.Cards.Add(card.Id, card); s.Players[seat].Hand.Add(card.Id);
        return (MatchEngine.FromTestState(s), seat, card, hero);
    }

    private static (GameCommand? Command, string Searched) Choice(BotLevel level, bool bowed, int version = 0)
    {
        var (game, seat, _, _) = Position(bowed, version);
        var bot = level.NewMemory(); bot.Sampler = seed => game.Sample(seat, seed);
        var command = TrainingOpponent.Choose(game.GetView(seat), game.QueryActions(seat), bot).Command;
        return (command, string.Join("\n", bot.LookLog));
    }

    private static void PowerOfOne()
    {
        foreach (var level in Enum.GetValues<BotLevel>())
        {
            for (var version = 0; version < (level == BotLevel.Hard ? 4 : 1); version++)
            {
                var (command, searched) = Choice(level, bowed: false, version);
                Check(command is not null && command.CardId != "fx-one", $"{level.Label()}, deal {version}: played on a straight unit");
                Check(!searched.Contains("power-one"), $"{level.Label()}, deal {version}: the look-ahead weighed it: {searched}");
            }
            // The control: with him bowed it is played, or (Hard, which may prefer to let the phase end) weighed by the look-ahead.
            var (straightened, weighed) = Choice(level, bowed: true);
            Check(straightened?.CardId == "fx-one" || weighed.Contains("power-one"), $"{level.Label()}: a bowed Commander is not straightened");
        }
    }

    private const string Kaname = "oracle-l5r-3844", KoshinKeep = "oracle-l5r-4541", Shieldman = "oracle-l5r-9873";

    /// <summary>Kaname attacks alone; the other player only passes. The battle is played to its resolution, from the Engage window (so the bot itself decides whether to use Koshin Keep).</summary>
    /// <param name="army">The defending units: the Personality's Force, then its Followers'; a negative number is a Shieldman (Melee and Ranged Attacks targeting cards in his unit have -3 strength).</param>
    /// <returns>Her shots in order, what is left of the army when the bot stops, and its other actions.</returns>
    private static (string[] Shots, string[] Left, string[] Log) KanameFights(BotLevel level, bool koshin, int[][] army, int seed = 0)
    {
        var s = MatchEngine.CreateEconomyScenario().State;
        s.Phase = Phase.BattleSelection; s.ActivePlayerId = 0; s.PriorityPlayerId = 0; s.CurrentBattleProvince = null; s.UnresolvedBattlefields = [0]; s.Version += seed;
        foreach (var player in s.Players) { foreach (var id in player.Hand.ToArray()) s.Cards.Remove(id); player.Hand.Clear(); }
        CardInstance Add(string id, string definition, int owner, Zone zone, int? force = null, string? on = null)
        {
            var card = new CardInstance { Id = id, DefinitionId = definition, OwnerId = owner, Zone = zone, FaceUp = true, ProvinceIndex = 0, AttachedTo = on };
            if (force is { } to) card.Modifiers.Add(new("fx", "fx", "Force", to - CardCatalog.Get(definition).Force));
            s.Cards.Add(id, card); return card;
        }
        if (koshin) s.Cards[s.Players[0].StrongholdId].DefinitionId = KoshinKeep;
        Add("kaname", Kaname, 0, Zone.Battlefield);
        for (var u = 0; u < army.Length; u++)
        {
            var leader = Add($"unit{u}", "training-lion-samurai", 1, Zone.Battlefield, army[u][0]);
            for (var f = 1; f < army[u].Length; f++) Add($"unit{u}-{(army[u][f] < 0 ? "shieldman" : "follower" + f)}", army[u][f] < 0 ? Shieldman : "training-follower", 1, Zone.Attached, army[u][f] < 0 ? null : army[u][f], leader.Id);
        }
        var game = MatchEngine.FromTestState(s); var ours = s.Cards.Values.Where(c => c.Id.StartsWith("unit", StringComparison.Ordinal)).Select(c => c.Id).ToArray();
        Check(game.Execute(new("selectBattle", 0, game.Version, Province: 0)).Accepted, "the battle begins");
        var bot = level.NewMemory(); var shots = new List<string>(); var log = new List<string>(); string[] left = [];
        for (var step = 0; game.State.Phase is Phase.BattleSelection or Phase.Battle && game.State.CurrentBattleProvince is not null; step++)
        {
            Check(step < 400, $"{level}: the battle does not end: {string.Join(" ", shots.TakeLast(6))}");
            var seat = game.State.PriorityPlayerId; left = ours.Where(id => game.State.Cards[id].Zone is Zone.Battlefield or Zone.Attached).ToArray();
            if (seat == 1) { Check(game.Execute(new("pass", 1, game.Version)).Accepted, "the other player passes"); continue; }
            var at = game; bot.Sampler = deal => at.Sample(0, deal);
            var command = TrainingOpponent.Choose(game.GetView(0), game.QueryActions(0), bot).Command ?? throw new Exception($"{level}: no choice");
            if (command.AbilityId == "kaname-ranged-attack") shots.Add(command.TargetId ?? "province"); else log.Add(command.AbilityId ?? command.Type);
            var result = game.Execute(command); Check(result.Accepted, $"{level}: {command.Type} {command.AbilityId}: {result.Error}");
        }
        return ([.. shots], left, [.. log]);
    }

    private static void KanameShots()
    {
        foreach (var level in Enum.GetValues<BotLevel>())
        {
            // Nothing she can destroy: 9 Force, alone or behind three 6 Force Followers. Not one shot.
            foreach (var army in new int[][] { [9], [9, 6, 6, 6] })
                for (var seed = 0; seed < 2; seed++)
                {
                    var (shots, _, _) = KanameFights(level, koshin: false, [army], seed);
                    Check(shots.Length == 0, $"{level}: shot at {string.Join(" ", shots)}");
                }
            // Her Reaction makes the shot 3: a 3 Force Personality is destroyed by the first one.
            var (once, none, log) = KanameFights(level, koshin: false, [[3]]);
            Check(once is ["unit0"] && none.Length == 0 && log.Contains("kaname-attack-boost"), $"{level}: 3 Force: {string.Join(" ", once)} left {string.Join(" ", none)}");
            // Without Koshin Keep only the 2 Force Follower can be destroyed; nothing is spent on the rest, a 1 Force card behind a Shieldman included.
            var (few, left, _) = KanameFights(level, koshin: false, Mixed);
            Check(few is ["unit0-follower1"] && left.Length == 6, $"{level}: mixed army: {string.Join(" ", few)} left {string.Join(" ", left)}");
        }
    }

    private static readonly int[][] Mixed = [[5, 2, 4], [8], [4, -1, 1]];

    private static void KanameAtKoshinKeep()
    {
        foreach (var level in Enum.GetValues<BotLevel>())
        {
            var (shots, left, log) = KanameFights(level, koshin: true, Mixed);
            Check(log.Contains("koshin-keep-recon"), $"{level}: the Keep's Reaction is used");
            Check(left.Order(StringComparer.Ordinal).SequenceEqual(["unit2", "unit2-follower2", "unit2-shieldman"]), $"{level}: only the Shieldman's unit is left: {string.Join(" ", left)}");
            Check(!shots.Any(s => s.StartsWith("unit2", StringComparison.Ordinal)), $"{level}: no shot at the Shieldman's unit: {string.Join(" ", shots)}");
            Check(!log.Contains("declineAdditionalAction"), $"{level}: each card is worn down without a pause: {string.Join(" ", log)}");
        }
    }

    private static void ChangesNothing()
    {
        GameCommand Use(MatchEngine e, int seat) => e.QueryActions(seat).First(a => a is { Enabled: true, Command.CardId: "fx-one" }).Command!;
        var (straight, seat, card, _) = Position(bowed: false);
        Check(straight.ChangesNothing(Use(straight, seat)), "nothing to straighten: " + string.Join(", ", straight.ActionChanges(Use(straight, seat))));
        Check(straight.State.Cards[card.Id].Zone == Zone.Hand && straight.State.PriorityPlayerId == seat, "asking plays nothing");
        var (bowed, _, _, hero) = Position(bowed: true);
        Check(bowed.ActionChanges(Use(bowed, seat)).SequenceEqual([$"/Cards/{hero.Id}/Bowed"]), "the straightening is the one change");
        Check(!straight.ChangesNothing(Use(straight, seat) with { PerformerId = "no-such-card" }), "a refused action is not called useless");
    }

    // The arena's crash of 2026-12-31: letting the window go creates the held action's card, which the match asked about does not hold yet.
    private static void ReactionToACreation()
    {
        string Card(string ability) => CardCatalog.Cards.Values.First(c => c.Abilities?.Contains(ability) == true).Id;
        var s = MatchEngine.CreateStarterMatch().State; var seat = s.ActivePlayerId;
        s.Phase = Phase.Action; s.PriorityPlayerId = seat; s.PendingChoice = null;
        void Put(string id, string definition) => s.Cards.Add(id, new() { Id = id, DefinitionId = definition, OwnerId = seat, Zone = Zone.Home, FaceUp = true });
        Put("fx-tselu", Card("proxy677-tselu-create")); Put("fx-kalani", Card("w816-kalani-reduce"));
        var market = CardCatalog.Cards.Values.First(c => c.Type == CardType.Holding && c.GoldProduction >= 2 && c.Abilities is null or []).Id; Put("fx-gold", market);
        var game = MatchEngine.FromTestState(s);
        var use = game.QueryActions(seat).First(a => a is { Enabled: true, Command.AbilityId: "proxy677-tselu-create" }).Command!;
        var result = game.Execute(use with { TargetId = "fx-tselu", SourceIds = ["fx-gold"] }); Check(result.Accepted, "the action is announced: " + result.Error);
        var reaction = Enumerable.Range(0, 2).SelectMany(p => game.QueryActions(p)).First(a => a is { Enabled: true, Command.AbilityId: "w816-kalani-reduce" });
        Check(!game.ChangesNothing(reaction.Command! with { TargetId = "fx-tselu" }), "a Gold Cost changes");
    }

    private static void Tsukasa()
    {
        foreach (var bow in new[] { true, false })
        {
            var s = MatchEngine.CreateStarterMatch().State; var seat = s.ActivePlayerId;
            s.Phase = Phase.Battle; s.CurrentBattleProvince = 0; s.PriorityPlayerId = seat; s.PendingChoice = null; s.ConsecutivePasses = 0;
            foreach (var id in s.Players[seat].Hand) s.Cards.Remove(id);
            s.Players[seat].Hand.Clear();
            void Put(string id, string definition, int owner, bool bowed) => s.Cards.Add(id, new() { Id = id, DefinitionId = definition, OwnerId = owner, Zone = Zone.Battlefield, ProvinceIndex = 0, FaceUp = true, Bowed = bowed });
            Put("fx-tsukasa", "oracle-l5r-3655", seat, false); Put("fx-friend", "training-lion-veteran", seat, !bow); Put("fx-enemy", "training-lion-veteran", 1 - seat, !bow);
            var game = MatchEngine.FromTestState(s);
            foreach (var level in Enum.GetValues<BotLevel>())
            {
                var bot = level.NewMemory(); bot.Sampler = seed => game.Sample(seat, seed);
                var command = TrainingOpponent.Choose(game.GetView(seat), game.QueryActions(seat), bot).Command;
                Check(command?.AbilityId == (bow ? "tsukasa-bow" : "tsukasa-straighten") && command.TargetId == (bow ? "fx-enemy" : "fx-friend"), $"{level.Label()}, {(bow ? "all straight" : "both bowed")}: {command?.Type} {command?.AbilityId} {command?.TargetId}");
            }
        }
    }
}
