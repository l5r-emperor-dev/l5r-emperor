using L5R.AI;
using L5R.Core;

// #1633. The five Section 4 measurements use the same observer for the original
// recordings and fresh games. This is a test instrument. No bot receives it.
internal sealed class ProxyMeasures
{
    internal sealed class Seat
    {
        public int Passes { get; set; }
        public int Ahead { get; set; }
        public int Cards { get; set; }
        public int NoResult { get; set; }
        public int? Hand { get; set; }
        public int? Personalities { get; set; }
        public int UnitsLost { get; set; }
    }

    private readonly Seat[] _seats = [new(), new()];
    private readonly int[] _inBattle = new int[2];
    private int? _province;
    private int _attacker, _lastTurn = -1;
    private bool _fell;

    private void CloseBattle()
    {
        int unsuccessful = _fell ? 1 - _attacker : _attacker;
        _seats[unsuccessful].NoResult += _inBattle[unsuccessful];
        Array.Clear(_inBattle);
        _province = null;
        _fell = false;
    }

    public Seat[] Finish()
    {
        CloseBattle();
        return _seats;
    }

    // Use the pre-command acting seat's view. The hand size is public for both seats.
    // Count only accepted actions and the events for this command.
    public bool Accepted(MatchView view, GameCommand command, int enabled, GameEvent[] events)
    {
        if (view.TurnNumber != _lastTurn)
        {
            _lastTurn = view.TurnNumber;
            foreach (var p in view.Players)
            {
                if (_lastTurn == 10) _seats[p.Id].Hand = p.HandCount;
                if (_lastTurn == 8) _seats[p.Id].Personalities = p.Home.Concat(p.Army)
                    .Count(c => c.Definition?.Type == CardType.Personality);
            }
        }
        bool ahead = view.Phase == Phase.Battle && view.PendingDuel is null && enabled > 1
            && HighlanderDecisions.BattleActionTypes.Contains(command.Type) && BattlePolicy.Assess(view) is { Satisfied: true };
        if (ahead)
        {
            var acting = _seats[command.PlayerId];
            acting.Ahead++;
            if (HighlanderDecisions.IsPass(command)) acting.Passes++;
        }
        foreach (var e in events)
        {
            if (e.Type == "battleStarted") CloseBattle();
            if (e.PlayerId is not int seat) continue;
            if (e.Type == "unitDestroyed") _seats[seat].UnitsLost++;
            if (view.Phase == Phase.Battle && e.Type == "cardResolving")
            {
                // A card at an additional battlefield or after a destruction has no standing Province to affect.
                if (view.CurrentBattleProvince is not int at || !view.Players[1 - view.ActivePlayerId].Provinces
                    .Any(q => q.Index == at && !q.Destroyed)) continue;
                _province = at;
                _attacker = view.ActivePlayerId;
                _seats[seat].Cards++;
                _inBattle[seat]++;
            }
            if (e.Type == "provinceDestroyed" && seat != _attacker && _province is int p &&
                e.Message.EndsWith($"province {p + 1} was destroyed.", StringComparison.Ordinal)) _fell = true;
        }
        return ahead;
    }
}
