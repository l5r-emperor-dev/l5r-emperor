using Godot;
using L5R.Core;

namespace L5R.Client;

/// <summary>Issue #1800 (Mendon's choice of the mockups): the Second-Battle status is his banner ON the card, over the artwork just below the Force and as wide as the Force box. It turns with the card.
/// Hover explains it in the engine's words; a click selects the card. Every other status stays beside the card (CardTokenRail).</summary>
public partial class SecondBattleToken : Button
{
    // On the 750 x 1050 scan: the disc's left, top and diameter.
    private const float Left = 22 / 750f, Top = 134 / 1050f, Across = 128 / 750f;
    private const float MinimumReach = 9; // half the smallest hover area, in pixels at 1080p: the disc itself is about nine pixels wide on the table
    private static Texture2D? _banner;
    private float _reach = .5f;
    public required CardTile CardAnchor { get; init; }

    public static CardRestrictionView? StatusOf(CardView card) => RestrictionRail.HasEffects(card) ? card.Restrictions!.FirstOrDefault(r => r.Kind == SecondBattle.StatusKind) : null;

    public override void _Ready()
    {
        Flat = true; TextureFilter = TextureFilterEnum.LinearWithMipmaps; MouseFilter = MouseFilterEnum.Stop; FocusMode = FocusModeEnum.All; MouseDefaultCursorShape = CursorShape.PointingHand;
        foreach (var state in new[] { "normal", "hover", "pressed", "focus" }) AddThemeStyleboxOverride(state, new StyleBoxEmpty());
        TooltipText = CardAnchor.Card.Definition?.Name + "\n" + RestrictionRail.Describe([StatusOf(CardAnchor.Card)!]) + "\n\nClick to select this card.";
        SetMeta("flat_tooltip", TooltipText); AccessibilityName = TooltipText;
        Pressed += () => CardAnchor.EmitSignal(BaseButton.SignalName.Pressed);
        MouseEntered += QueueRedraw; MouseExited += QueueRedraw; FocusEntered += QueueRedraw; FocusExited += QueueRedraw;
        PositionOnCard();
    }
    public override void _Process(double delta) => PositionOnCard();
    private void PositionOnCard()
    {
        var face = CardAnchor.FaceTransform(out var size);
        Size = Vector2.One * size.X * Across;
        Position = face * new Vector2(size.X * Left, size.Y * Top); Rotation = face.Rotation; Scale = face.Scale;
        // Small on the table, so the pointer may be a little off the disc.
        var (center, edge) = (OnViewport(Size / 2), OnViewport(Size / 2 + new Vector2(Size.X / 2, 0)));
        _reach = .5f * Math.Clamp(MinimumReach * GetTree().Root.GetVisibleRect().Size.Y / 1080f / Math.Max(.5f, center.DistanceTo(edge)), 1f, 2f);
    }
    public override bool _HasPoint(Vector2 point) => ((point - Size / 2) / Size).Length() <= _reach;
    public override Control _MakeCustomTooltip(string text) => CardAnchor.ProjectToScreen is null ? ReadingTooltip.Create(this, text) : null!;
    public override void _Draw()
    {
        var center = Size / 2; var r = Size.X / 2;
        for (var spread = 4; spread >= 1; spread--) DrawCircle(center + new Vector2(.02f, .05f) * r, r * (1 + spread * .04f), new Color(0, 0, 0, .13f));
        DrawCircle(center, r * 1.045f, new Color("14100c"), true, -1, true);
        DrawTextureRect(_banner ??= Banner(), new Rect2(Vector2.Zero, Size), false);
        if (IsHovered() || HasFocus()) DrawArc(center, r * 1.04f, 0, Mathf.Tau, 40, Palette.Gold, Math.Max(1.2f, r * .09f), true);
    }
    // Drawn small from detailed art: mipmaps, made here because the import settings are each machine's own.
    private static Texture2D Banner()
    {
        using var image = GD.Load<Texture2D>("res://Art/Restrictions/second-battle-banner.png").GetImage();
        image.GenerateMipmaps(); return ImageTexture.CreateFromImage(image);
    }
    private Vector2 OnViewport(Vector2 local) { var point = GetGlobalTransform() * local; return CardAnchor.ProjectToScreen?.Invoke(point) ?? point; }
    public Vector2 CenterOnViewport() => OnViewport(Size / 2);
    public Vector2[] CornersOnViewport() => [OnViewport(Vector2.Zero), OnViewport(new(Size.X, 0)), OnViewport(Size), OnViewport(new(0, Size.Y))];
}
