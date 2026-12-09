using Godot;

namespace L5R.Client;

public partial class DuelScreen
{
    // Issue #1485 (Mendon): the card that started the duel stays to hand as a small face under the menu, to refer to while the outcomes play out.
    // Clicking it opens the full inspection; its Close returns it to this small size.
    private void PlaceChallengeCard()
    {
        if (Snapshot?.View.LastDuel?.Challenge?.Source is not { Definition: { } definition } source) return;
        var height = 190 * _scale; var width = height * .72f;
        var button = new Button
        {
            Name = "Challenge card",
            Flat = true,
            Position = _offset + new Vector2(30, 128) * _scale,
            Size = new Vector2(width, height),
            FocusMode = FocusModeEnum.All,
            MouseDefaultCursorShape = CursorShape.PointingHand,
            TooltipText = $"{definition.Name}\nThe card that started this duel. Click to inspect it."
        };
        foreach (var state in new[] { "normal", "hover", "pressed", "focus" }) button.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
        button.AccessibilityName = button.TooltipText;
        var face = CardPreview.Face(source, height, width); face.MouseFilter = MouseFilterEnum.Ignore; face.Size = new Vector2(width, height); button.AddChild(face);
        button.Pressed += () => Inspect(source);
        _hud.AddChild(button);
    }
    public Button? ChallengeCardButton => _hud?.GetNodeOrNull<Button>("Challenge card");
}
