using Godot;
using L5R.Core;
namespace L5R.Client;

// Issue #1857 (Mendon, 2027-01-01): what an online player sees while the other one is not there, and whose turn it is to act or pass. MatchSession.OtherPlayer knows where the other player is;
// "No Other Player" is small text in a corner of whatever is on screen. Arriving and dealing usually take milliseconds and are then not mentioned; when they last, they are named beside a
// turning circle. The private match window says the same in its own status line.
public partial class Main
{
    private const string NoOtherPlayer = "No Other Player";
    /// <summary>How long the other player's arrival and the deal may take before they are mentioned, in seconds.</summary>
    private const double WaitingMentioned = .3;
    private double _otherArrived;
    private CanvasLayer? _otherPlayerLayer;
    private Label _otherPlayerText = null!;
    private TurningCircle _otherPlayerCircle = null!;

    /// <summary>What is happening with the other player who has arrived, once it has lasted long enough to be worth saying; null otherwise.</summary>
    private string? WaitingText => _otherArrived < WaitingMentioned ? null : _session.OtherPlayer switch
    {
        OtherPlayer.Connecting => $"{_session.OpponentName} is connecting…",
        OtherPlayer.ChoosingDeck => $"{_session.OpponentName} is choosing a deck…",
        OtherPlayer.Starting => "The game is starting…",
        _ => null
    };

    private void ShowOtherPlayer(double delta)
    {
        var other = _session.OtherPlayer;
        _otherArrived = other is OtherPlayer.None or OtherPlayer.Missing ? 0 : _otherArrived + delta;
        var window = _onlineDialog is not null && IsInstanceValid(_onlineDialog) && _onlineDialog.Visible;
        var text = window ? null : other == OtherPlayer.Missing ? NoOtherPlayer : WaitingText;
        if (_otherPlayerLayer is null)
        {
            if (text is null) return;
            _otherPlayerLayer = new CanvasLayer { Layer = 59 }; AddChild(_otherPlayerLayer);
            var row = new HBoxContainer { Name = "OtherPlayer", MouseFilter = Control.MouseFilterEnum.Ignore, Size = new Vector2(0, 26) };
            row.AddThemeConstantOverride("separation", 8); _otherPlayerLayer.AddChild(row);
            row.AddChild(_otherPlayerCircle = new TurningCircle(() => _reducedMotion));
            _otherPlayerText = Palette.Text("", 17, Palette.Gold); _otherPlayerText.MouseFilter = Control.MouseFilterEnum.Ignore; _otherPlayerText.VerticalAlignment = VerticalAlignment.Center;
            _otherPlayerText.AddThemeConstantOverride("outline_size", 6); _otherPlayerText.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, .85f)); row.AddChild(_otherPlayerText);
        }
        _otherPlayerLayer.Visible = text is not null;
        if (text is null) return;
        // Under the other player's panels at the table; above the build's name on the menu and the screens over it.
        var place = MenuVisible || PracticeVisible ? _titleMenu!.Canvas.GetGlobalTransformWithCanvas() * new Transform2D(0, new Vector2(22, 876)) : _root.GetGlobalTransformWithCanvas() * new Transform2D(0, new Vector2(22, 200));
        _otherPlayerLayer.Transform = place;
        _otherPlayerText.Text = text; _otherPlayerCircle.Visible = other != OtherPlayer.Missing;
    }

    /// <summary>In online play the button that passes stands in a pulsing, glowing box while it can be pressed. Everywhere else it is the button alone.</summary>
    private Control GlowingPass(Button button) => _session.Online && !button.Disabled ? new PassGlow(button, () => _reducedMotion) : button;
}

/// <summary>A small circle that turns while something is under way. With reduced motion it is not drawn and takes no room.</summary>
public partial class TurningCircle(Func<bool> still) : Control
{
    private float _turn;
    public override void _Ready() { MouseFilter = MouseFilterEnum.Ignore; CustomMinimumSize = new Vector2(still() ? 0 : 24, 24); }
    public override void _Process(double delta)
    {
        if (!IsVisibleInTree()) return;
        CustomMinimumSize = new Vector2(still() ? 0 : 24, 24);
        _turn = Mathf.PosMod(_turn + (float)delta * Mathf.Tau * .8f, Mathf.Tau); QueueRedraw();
    }
    public override void _Draw()
    {
        if (still()) return;
        var centre = Size / 2;
        DrawArc(centre, 9, 0, Mathf.Tau, 40, Palette.Gold with { A = .22f }, 3, true);
        DrawArc(centre, 9, _turn, _turn + Mathf.Tau * .3f, 20, Palette.Gold, 3, true);
    }
}

/// <summary>A glowing box that swells and fades around the button it holds. The button gives up the room for it, so the panel keeps its height. Nothing is drawn with reduced motion.</summary>
public partial class PassGlow : MarginContainer
{
    private const int Room = 10;
    private readonly Func<bool> _still;
    private double _age;
    public static bool Marks(ActionOption option) => option.Type is "pass" or "declineReaction" or "declineAdditionalAction" or "endDynasty";
    public bool Glowing => IsVisibleInTree() && !_still();
    public PassGlow(Button button, Func<bool> still)
    {
        _still = still; Name = "PassGlow"; MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsHorizontal = button.SizeFlagsHorizontal | SizeFlags.Fill;
        foreach (var side in new[] { "left", "top", "right", "bottom" }) AddThemeConstantOverride("margin_" + side, Room);
        button.CustomMinimumSize = button.CustomMinimumSize with { Y = Math.Max(0, button.CustomMinimumSize.Y - 2 * Room) };
        AddChild(button);
    }
    public override void _Process(double delta) { if (!IsVisibleInTree()) return; _age += delta; QueueRedraw(); }
    public override void _Draw()
    {
        if (_still()) return;
        var strength = .5f + .5f * Mathf.Sin((float)_age * Mathf.Tau / 1.6f); // 0 to 1 and back
        const float line = 5; // the box, half way between the button and the edge of its room
        for (var ring = 0; ring < Room; ring++)
        {
            var near = 1 - Math.Abs(ring - line) / (line + 1);
            DrawRect(new Rect2(Vector2.One * (ring + .5f), Size - Vector2.One * (2 * ring + 1)), new Color(1f, .86f, .50f, near * near * (.25f + .75f * strength)), false, 1.5f);
        }
        DrawRect(new Rect2(Vector2.One * (line + .5f), Size - Vector2.One * (2 * line + 1)), new Color(1f, .97f, .82f, .35f + .65f * strength), false, 2);
    }
}
