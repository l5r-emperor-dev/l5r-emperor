using Godot;
using L5R.Core;
namespace L5R.Client;

/// <summary>Public restriction/status rows supplied by Core, presented as separate icons outside the card (#1314). Every sentence is supplied by Core.</summary>
public static class RestrictionRail
{
    private static Texture2D? _sprites, _clans, _banner;
    private static readonly Rect2 CraneMon = new(574, 220, 225, 223);
    public static bool HasEffects(CardView card) => card.FaceUp && card.Definition is not null && card.Zone is Zone.Home or Zone.Battlefield or Zone.Attached or Zone.Stronghold or Zone.Region && card.Restrictions is { Length: > 0 };
    public static string Describe(CardView card) => Describe(card.Restrictions ?? []);
    public static string Describe(IEnumerable<CardRestrictionView> rows) => string.Join("\n\n", rows.Select(r => r.Label + "\n" + r.Duration + (r.SourceName is null ? "" : "\nSource: " + r.SourceName)));
    // One icon per kind of effect; protective effects share the protection mark.
    public static IGrouping<(string Kind, bool Protective), CardRestrictionView>[] Groups(CardView card) =>
        !HasEffects(card) ? [] : card.Restrictions!.GroupBy(r => (r.Kind, r.Protective)).ToArray();
    // Alfredo's approved art: move/straighten/protection sprites, the dishonor fan for a lasting Honor loss; every other restriction uses the action-lock seal.
    public static void DrawIcon(CanvasItem canvas, (string Kind, bool Protective) key, Rect2 rect)
    {
        // Issue #1341: a game-long Honor loss (Scars of War) wears the red broken fan of a dishonorable Personality.
        if (key.Kind == "honorLoss") { FallenArt.Medallion(canvas, rect.GetCenter(), rect.Size.X, true); return; }
        // Issue #1483 (Mendon): the next action that targets this card may be answered (Grappling the Snake) -- a green X on a dark lacquer disc.
        if (key.Kind == "targetWatch") { TargetWatchMark(canvas, rect); return; }
        // Issue #1597 (Mendon): Twin Forks City's shield on a duel winner wears the deck builder's Crane Clan mon (CatalogueArt.Clan's region of clan-reference.png).
        if (key.Kind == "twinForks") { _clans ??= GD.Load<Texture2D>("res://Art/clan-reference.png"); canvas.DrawTextureRectRegion(_clans, rect, CraneMon); return; }
        // Issue #1796 (Mendon's artwork): a unit that attacked in a battle that resolved goes to no other battle this Attack Phase.
        if (key.Kind == SecondBattle.StatusKind) { canvas.DrawTextureRect(_banner ??= Banner(), rect, false); return; }
        _sprites ??= GD.Load<Texture2D>("res://Art/Restrictions/restriction-sprites.png");
        if (!key.Protective && key.Kind is not ("move" or "straighten")) { canvas.DrawTextureRect(ActionLockStatus.Seal, rect, false); return; }
        var source = key.Protective ? new Rect2(1550, 118, 468, 476) : key.Kind == "straighten" ? new Rect2(842, 117, 472, 478) : new Rect2(143, 115, 468, 480);
        canvas.DrawTextureRectRegion(_sprites, rect, source);
    }
    // Drawn small from detailed art: mipmaps, made here because the import settings are each machine's own.
    private static Texture2D Banner()
    {
        using var image = GD.Load<Texture2D>("res://Art/Restrictions/second-battle-banner.png").GetImage();
        image.GenerateMipmaps(); return ImageTexture.CreateFromImage(image);
    }
    public static readonly Color TargetWatchGreen = new("5fb86a");
    private static void TargetWatchMark(CanvasItem canvas, Rect2 rect)
    {
        var center = rect.GetCenter(); var r = Math.Min(rect.Size.X, rect.Size.Y) / 2;
        canvas.DrawCircle(center, r * .96f, Palette.Ink);
        canvas.DrawArc(center, r * .9f, 0, Mathf.Tau, 48, Palette.Gold, Math.Max(1f, r * .1f), true);
        var arm = r * .42f; var width = Math.Max(1.5f, r * .2f);
        canvas.DrawLine(center + new Vector2(-arm, -arm), center + new Vector2(arm, arm), TargetWatchGreen, width, true);
        canvas.DrawLine(center + new Vector2(arm, -arm), center + new Vector2(-arm, arm), TargetWatchGreen, width, true);
    }
}
