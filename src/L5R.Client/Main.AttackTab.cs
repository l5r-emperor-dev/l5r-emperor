using Godot;
using L5R.Core;

namespace L5R.Client;

public partial class Main
{
    private AttackSourceTab _attackTab = null!;
    private (string Room, int Viewer)? _attackTabContext;
    private long _attackTabVersion;
    private (string Source, string Unit)? _attackTabUnit;
    private bool _attackStandardsReserved;

    private void ObserveAttackTab()
    {
        _attackTab.ReducedMotion = _reducedMotion;
        if (MenuVisible || _session.Snapshot is null || View.WinnerId is not null ||
            _session.Online && (!_session.Connected || (_session.Snapshot.PlayersConnected?.Any(p => !p) ?? false)))
        { _attackTab.Cancel(); _attackTabContext = null; return; }
        var context = (_session.Snapshot.RoomCode ?? _session.Snapshot.Mode, View.ViewerId);
        if (_attackTabContext != context || View.Version < _attackTabVersion) _attackTab.Cancel();
        _attackTabContext = context; _attackTabVersion = View.Version;
        // Busy may precede the server's reaction view. Keep the selected cue until that
        // authoritative response arrives, rather than flickering at confirmation.
        // Issue #1507: while choosing, the cue names the chosen card so the tab can show whether the Attack would destroy it.
        // Issue #1666: Engulfing Flames' second target names the selected card the same way; a drafted action that ends in an Attack without this flow (Power of Strength's two targets) shows
        // its tab too, and the destruction symbol once the engine knows (its bow choice, Main.SequencedAttack.cs).
        _attackTab.Desired = AttackTargetActive ? _chosen!.Attack is { } choosing ? ForGoldPaid(choosing with { TargetId = _attackChoice == AttackChoice.Card ? _chosen.Command!.TargetId : null }) : null
            : SequencedAttackCue() ?? View.PendingAttack ?? DraftedAttackCue() ?? (_session.Busy ? _attackTab.Desired : null);
    }

    private AttackCueView? DraftedAttackCue() => _chosen is { Attack: { } cue, Command: { } command } && command.PlayerId == View.ViewerId && command.ExpectedVersion == View.Version && View.WinnerId is null
        ? cue with { TargetId = null } : null;

    // Issue #1666 (Mendon: "the katana follows the Gold"): an Attack whose strength is the Gold paid (Deliberations) shows the engine's prediction for the amount being paid now.
    private AttackCueView ForGoldPaid(AttackCueView cue) => cue.DestroysByGold is { } byGold && _chosen is { } chosen && QuoteFor(chosen) is { } quote
        ? cue with { DestroysTargets = byGold.TryGetValue(AmountFor(chosen, quote), out var destroyed) ? destroyed : [] } : cue;

    private Rect2? AttackTabPlacement(AttackCueView cue)
    {
        // The card making the Attack carries the tab on its right edge, pointing away at the targets. Issue #1666 (Mendon: "on the target"): a Strategy's Attack with no performer has no such
        // card on the table, so the tab sits against the chosen target's left edge, its point toward him; with no target chosen yet there is no tab.
        var tile = _tiles.FirstOrDefault(t => t.Card.Id == cue.SourceId && TileVisible(t) && OnTable(t.Card));
        var inbound = tile is null;
        tile ??= cue.TargetId is { } target ? _tiles.FirstOrDefault(t => t.Card.Id == target && TileVisible(t) && OnTable(t.Card)) : null;
        if (tile is null) return null;
        _attackTab.Inbound = inbound;
        var inverse = _root.GetGlobalTransform().AffineInverse();
        var face = tile.FaceCornersOnViewport().Select(p => inverse * p).ToArray();
        var edge = inbound ? Enumerable.Range(0, 4).MinBy(i => (face[i].X + face[(i + 1) % 4].X) / 2) : Enumerable.Range(0, 4).MaxBy(i => (face[i].X + face[(i + 1) % 4].X) / 2);
        var ends = new[] { face[edge], face[(edge + 1) % 4] }.OrderBy(p => p.Y).ToArray();
        var width = Mathf.Clamp((face.Max(p => p.X) - face.Min(p => p.X)) * .24f, 32, 52);
        var height = width * 396 / 562;
        if (AttackSourceTab.Destroys(cue)) width += height * AttackSourceTab.DestroyGap; // issue #1507: the box widens to hold the destruction symbol
        var mount = ends[0].Lerp(ends[1], .07f);
        var body = new Rect2(inbound ? mount - new Vector2(width, 0) : mount, new Vector2(width, height));
        var clip = _tableSurface.GetGlobalRect();
        var globalBody = new Rect2(_root.GetGlobalTransform() * body.Position, body.Size * _root.Scale);
        return clip.Encloses(globalBody) ? body : null;
    }

    // A card the tab may sit on: one on the table, not in a hand, deck or discard pile.
    private static bool OnTable(CardView card) => card.Zone is not (Zone.Hand or Zone.DynastyDeck or Zone.FateDeck or Zone.DynastyDiscard or Zone.FateDiscard or Zone.Dead or Zone.RemovedFromGame or Zone.Resolving);

    private void ArrangeAttackTab(AttackCueView? cue, Rect2 body, float clearance)
    {
        if (cue is null && !_attackStandardsReserved) return;
        var source = cue is null ? null : _tiles.FirstOrDefault(t => t.Card.Id == cue.SourceId && TileVisible(t));
        var standards = Standards(_root).ToArray();
        if (cue is null || _attackTabUnit?.Source != cue.SourceId) _attackTabUnit = null;
        if (source is not null && standards.FirstOrDefault(b => b.CardAnchor == source || b.Companions.Contains(source)) is { } host)
            _attackTabUnit = (cue!.SourceId, host.Card.Id);
        var slot = new Rect2(_root.GetGlobalTransform() * body.Position,
            (body.Size + new Vector2(0, 5)) * _root.Scale);
        // Standards live inside each projected card stack, not in the screen-space
        // Force/Chi token layer. Keep the host's whole ribbon clear for attachments too.
        foreach (var standard in standards)
        {
            var sameUnit = _attackTabUnit?.Unit == standard.Card.Id;
            standard.ReserveAttackSpace(sameUnit ? slot : null, sameUnit ? clearance : 0);
        }
        _attackStandardsReserved = cue is not null;
    }
}
