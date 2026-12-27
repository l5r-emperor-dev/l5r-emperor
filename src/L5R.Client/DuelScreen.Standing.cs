using Godot;
using L5R.Core;

namespace L5R.Client;

/// <summary>Issue #1699 (Mendon's chosen mock-up): each player's placard above their duelist, and under every focused card an icon and word for where it came from.</summary>
public partial class DuelScreen
{
    private const float PlacardWidth = 296, PlacardTop = 34, UnitTop = 146, NameStrip = 34, LeastCardHeight = 220;
    // Its own layer: the controls fade in at every change of turn, and these must stand still.
    private Control _standing = null!;
    private readonly List<(int Player, Vector2 Point, string Source)> _focusTags = [];
    private readonly Dictionary<int, ClanPlaque> _placards = [];
    private string? _standingKey;
    internal string[] FocusTagsOf(int player) => _standing.GetChildren().OfType<FocusSourceTag>().Where(t => t.PlayerId == player).Select(t => t.Source).ToArray();
    internal ClanPlaque? PlacardOf(int player) => _placards.GetValueOrDefault(player);

    /// <summary>The height of a duelist's card, and how far each attachment stands above the one before it, so that the unit ends below the placard.</summary>
    private (float Height, float Step) UnitFit(int attachments)
    {
        if (_resultArranged) return (350, Math.Min(78, 145f / Math.Max(1, attachments))); // the placards have given way to the verdict
        const float room = 502 - UnitTop;
        var step = attachments == 0 ? 0 : Math.Min(NameStrip, (room - LeastCardHeight) / attachments);
        return (Math.Min(350, room - step * attachments), step);
    }

    private void RenderStanding()
    {
        // The introductions and the verdict use the same space.
        var placards = Snapshot?.View.LastDuel is not null && !CinematicBusy && !_resultArranged;
        var tags = Snapshot is not null && !CinematicBusy;
        var view = Snapshot?.View; var focusing = view?.PendingDuel?.Stage == "Focusing";
        var key = view is null ? "" : $"{Size}:{_scale}:{_offset}:{view.ViewerId}:{view.FavorPlayerId}:{(placards ? string.Join("|", view.Players.Select(p => $"{p.Name}/{p.Clan}/{p.Honor}/{Main.AvailableGold(p)}/{p.HandCount}/{p.HandLimit?.Maximum}/{focusing && view.PriorityPlayerId == p.Id}")) : "")}:{(tags ? string.Join("|", _focusTags) : "")}";
        if (_standingKey == key) return;
        _standingKey = key; _placards.Clear();
        foreach (var child in _standing.GetChildren()) { _standing.RemoveChild(child); child.QueueFree(); }
        if (view is null) return;
        if (placards)
            foreach (var player in view.Players)
            {
                var own = player.Id == view.ViewerId; var acting = focusing && view.PriorityPlayerId == player.Id; var id = player.Id;
                var placard = new ClanPlaque(player.Clan, player.Honor, Main.AvailableGold(player), view.FavorPlayerId == player.Id,
                    () => { if (!InputLocked && !PresentationBusy) ShowPile(id, Zone.Dead); }, own ? "You" : player.Name == player.Clan ? "Opponent" : player.Name,
                    acting ? own ? "YOUR FOCUS" : "FOCUSING" : "", acting, acting, player.HandCount, player.HandLimit)
                { ReducedMotion = ReducedMotion };
                placard.Position = _offset + new Vector2((own ? 515 : 1195) - PlacardWidth / 2, PlacardTop) * _scale;
                placard.Size = new Vector2(PlacardWidth, PlacardWidth * ClanPlaque.DesignHeight / ClanPlaque.DesignWidth) * _scale;
                _standing.AddChild(placard); _placards[player.Id] = placard;
                foreach (var button in placard.FindChildren("*", "Button", true, false).Cast<Button>()) button.FocusMode = FocusModeEnum.None; // Enter commits a focus here
            }
        if (tags)
            foreach (var (player, point, source) in _focusTags)
            {
                var tag = new FocusSourceTag { PlayerId = player, Source = source, Size = new Vector2(112, 34) * _scale };
                tag.Position = _table.ProjectCanvas(PlanePoint(point)) - tag.Size / 2; _standing.AddChild(tag);
            }
    }
}

/// <summary>A fan of cards and HAND, a stack and DECK, or a tossed card and DISCARD, in the duel's brush font and shrunk to fit the card above it.</summary>
public partial class FocusSourceTag : Control
{
    public int PlayerId { get; init; }
    public string Source { get; init; } = FocusSources.Hand;
    public FocusSourceTag() => MouseFilter = MouseFilterEnum.Ignore;
    public override void _Draw()
    {
        var s = Size.Y / 34; var k = .95f * s; var icon = 26 * k; var gap = 5 * s;
        var ink = Source switch { FocusSources.Hand => new Color("f0e2c4"), FocusSources.Deck => new Color("a7d3d5"), _ => new Color("e3a27c") };
        var text = Source.ToUpperInvariant(); var font = DuelUi.Heading; var fontSize = Math.Max(12, (int)(34 * s));
        while (fontSize > 12 && icon + gap + font.GetStringSize(text, fontSize: fontSize).X > Size.X) fontSize--;
        var left = (Size.X - icon - gap - font.GetStringSize(text, fontSize: fontSize).X) / 2; var center = new Vector2(left + icon / 2, Size.Y / 2);
        var baseline = Size.Y / 2 + (font.GetAscent(fontSize) - font.GetDescent(fontSize)) / 2;
        foreach (var shadow in new[] { true, false })
        {
            var offset = shadow ? new Vector2(1.5f, 2) * s : Vector2.Zero; var color = shadow ? new Color(0, 0, 0, .85f) : ink;
            if (Source == FocusSources.Hand) for (var i = -1; i <= 1; i++) Card(center + offset + new Vector2(0, 9 * k), i * .42f, new Rect2(-5 * k, -19 * k, 10 * k, 15 * k), color, shadow);
            else if (Source == FocusSources.Deck) for (var i = 2; i >= 0; i--) Card(center + offset, 0, new Rect2((-8 + i * 2.5f) * k, (-7 - i * 2) * k, 12 * k, 16 * k), color, shadow);
            else { Card(center + offset, 0, new Rect2(-9 * k, -9 * k, 12 * k, 16 * k), color, shadow); Card(center + offset + new Vector2(3, 1) * k, .5f, new Rect2(-6 * k, -8 * k, 12 * k, 16 * k), color, shadow); }
            DrawSetTransform(Vector2.Zero, 0, Vector2.One);
            DrawString(font, new Vector2(left + icon + gap, baseline) + offset, text, HorizontalAlignment.Left, -1, fontSize, color);
        }
        void Card(Vector2 at, float turn, Rect2 face, Color color, bool shadow)
        {
            DrawSetTransform(at, turn, Vector2.One); DrawRect(face, shadow ? color : new Color(.10f, .13f, .19f)); DrawRect(face, color, false, Math.Max(1, 1.5f * k), true);
        }
    }
}
