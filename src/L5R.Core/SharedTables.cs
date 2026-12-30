namespace L5R.Core;

// The server builds both players' tables after every move. A card both of them see is the same for both (ViewCard is not told who is looking), so inside one ShareTables scope it is worked
// out once, written once and has its names changed once. Which cards a player is shown is still decided for each player alone, in GetView.
public sealed partial class MatchEngine
{
    private sealed class TableParts
    {
        public Dictionary<(CardInstance Card, bool Visible), CardView> Cards { get; } = [];
        public Dictionary<CardView, WireNode> Written { get; } = new(ReferenceEqualityComparer.Instance);
        public Dictionary<WireNode, WireNode> Renamed { get; } = new(ReferenceEqualityComparer.Instance);
    }

    private sealed class TableScope(MatchEngine engine) : IDisposable { public void Dispose() => engine._tableParts = null; }

    private TableParts? _tableParts;

    /// <summary>Until this is disposed, the tables built for the two players share the cards both of them see. The match must not be used by anything else meanwhile, and a command ends the
    /// sharing. The views may hold the catalogue's own cards, so they are only for writing messages: never change them or keep them.</summary>
    public IDisposable ShareTables()
    {
        _tableParts = new();
        return new TableScope(this);
    }

    private CardView ViewCard(CardInstance card, bool visible = true)
    {
        if (_tableParts is not { } parts) return BuildCardView(card, visible);
        if (!parts.Cards.TryGetValue((card, visible), out var view)) parts.Cards[(card, visible)] = view = BuildCardView(card, visible);
        return view;
    }

    /// <summary>The catalogue's own card is written from its ready-made form; a card with printed values of its own belongs to the match and is always copied.</summary>
    private CardDefinition ViewedDefinition(CardInstance card, CardDefinition definition) => _tableParts is not null && card.Printed is null ? definition : Copy(definition);

    /// <summary>A message as it goes to a player, with every card under its outside name.</summary>
    public WireNode WriteOutside<T>(T message) =>
        _tableParts is { } parts ? NamesOutside(OnlineMapper.Write(message, parts.Written), parts.Renamed) : NamesOutside(OnlineMapper.Write(message));

    private WireNode NamesOutside(WireNode message, Dictionary<WireNode, WireNode> renamed) => _sealed is null ? message : message.WithNames(text => NamesOutside(text), renamed);

    /// <summary>A second engine at the same position, for trying one command. It shares the position instead of copying it: a command works on a copy of its own and never changes the
    /// position it starts from, so whichever of the two plays on, the other stays where it was.</summary>
    public MatchEngine Fork() => Duplicate(_state);
}
