using Godot;
using L5R.Core;

namespace L5R.Client;

/// <summary>A temporary, read-only card fitting. A persistent overlay allows it to retract
/// even when the action panel/cards are rebuilt. It never intercepts card input.</summary>
public partial class AttackSourceTab : Control
{
    public Action? Observe { get; set; }
    public Func<AttackCueView, Rect2?>? Placement { get; set; }
    public Action<AttackCueView?, Rect2, float>? Arrange { get; set; }
    public bool ReducedMotion { get; set; }
    /// <summary>Issue #1666: the tab sits against the Attack's target (a Strategy's Attack with no performer), so it slides out of the target's edge on its right side.</summary>
    public bool Inbound { get; set; }
    public AttackCueView? Desired { get; set; }
    public AttackCueView? Current { get; private set; }
    public float Progress { get; private set; }
    public float ClearanceProgress { get; private set; }
    private const float ClearanceSeconds = .16f, TabSeconds = .18f;
    private float _timeline;
    private static Texture2D? _atlas, _ranged, _melee, _destroyed;
    private TextureRect _sprite = null!;
    // Issue #1507: the destruction symbol beside the Attack symbol. The tab's own art is split at a plain blue column left of the symbol and widened there with that column's pixels,
    // so the box keeps its gold border and arrow point; the province destruction katana sits in the widened part, at the Attack symbol's height.
    private Control _widened = null!;
    private TextureRect _left = null!, _middle = null!, _right = null!, _katana = null!;
    /// <summary>The widened part, as a share of the tab's height: room for the katana at the symbol's size.</summary>
    public const float DestroyGap = .78f;
    private const float AtlasTop = 305, AtlasHeight = 396;
    private static readonly Dictionary<float, (Texture2D Left, Texture2D Middle, Texture2D Right)> Pieces = [];
    private static readonly (float X, float Width, float Cut) RangedBox = (191, 562, 243), MeleeBox = (858, 564, 899);
    /// <summary>True when the cue's chosen target would be destroyed by the Attack if no Reaction changes it (the engine's DestroysTargets).</summary>
    public static bool Destroys(AttackCueView? cue) => cue is { TargetId: { } target, DestroysTargets: { } destroyed } && destroyed.Contains(target);
    public bool ShowsDestruction => _widened.Visible && Visible;
    private Rect2 _lastBody;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore; ClipContents = true;
        TextureFilter = TextureFilterEnum.LinearWithMipmaps;
        _atlas ??= GD.Load<Texture2D>("res://Art/AttackTargets/source-tabs-atlas.png");
        _ranged ??= new AtlasTexture { Atlas = _atlas, Region = new Rect2(191, 305, 562, 396), FilterClip = true };
        _melee ??= new AtlasTexture { Atlas = _atlas, Region = new Rect2(858, 305, 564, 396), FilterClip = true };
        _sprite = new TextureRect
        {
            MouseFilter = MouseFilterEnum.Ignore,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale
        };
        AddChild(_sprite);
        _destroyed ??= GD.Load<Texture2D>("res://Art/BattleValues/province-destroyed.png");
        _widened = new Control { MouseFilter = MouseFilterEnum.Ignore, Visible = false, Name = "AttackDestroyed" };
        TextureRect Piece() => new() { MouseFilter = MouseFilterEnum.Ignore, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.Scale };
        _left = Piece(); _middle = Piece(); _right = Piece();
        _katana = new TextureRect { MouseFilter = MouseFilterEnum.Ignore, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, Texture = _destroyed, TooltipText = "" };
        foreach (var piece in new[] { _left, _middle, _right, _katana }) _widened.AddChild(piece);
        AddChild(_widened); Hide();
    }

    public void Cancel()
    {
        Desired = Current = null; _timeline = Progress = ClearanceProgress = 0;
        Arrange?.Invoke(null, default, 0); Hide();
    }

    public override void _Process(double delta)
    {
        Observe?.Invoke();
        if (ReducedMotion)
        { Current = Desired; _timeline = Current is null ? 0 : ClearanceSeconds + TabSeconds; }
        else
        {
            if (Current is null) Current = Desired;
            // Issue #1507: the same Attack with a different target (or destruction) is the same tab; it updates in place.
            var showing = Current is not null && Desired is not null && Current.Kind == Desired.Kind && Current.SourceId == Desired.SourceId;
            if (showing) Current = Desired;
            // A different kind from the same card can reuse the reserved slot.
            var swapInPlace = Current is not null && Desired is not null && Current.SourceId == Desired.SourceId;
            var destination = showing ? ClearanceSeconds + TabSeconds : swapInPlace ? ClearanceSeconds : 0;
            _timeline = Mathf.MoveToward(_timeline, destination, (float)delta);
            if (!showing && _timeline == destination) Current = Desired;
        }
        ClearanceProgress = Mathf.Clamp(_timeline / ClearanceSeconds, 0, 1);
        Progress = Mathf.Clamp((_timeline - ClearanceSeconds) / TabSeconds, 0, 1);
        if (Current is null)
        { Arrange?.Invoke(null, default, 0); Hide(); return; }
        // Follow the physical card during camera movement/bowing. Keep the last mount only
        // for the short exit when a resolved attack removes its source from the board.
        if (Placement?.Invoke(Current) is { } body) _lastBody = body;
        else if (Desired is not null) { Arrange?.Invoke(null, default, 0); Hide(); return; }
        if (_lastBody.Size == Vector2.Zero) { Hide(); return; }
        Arrange?.Invoke(Current, _lastBody, Ease(ClearanceProgress));
        if (Progress <= 0) { Hide(); return; }
        Position = _lastBody.Position; Size = _lastBody.Size;
        var eased = Ease(Progress);
        var destroys = Destroys(Current);
        _sprite.Visible = !destroys; _widened.Visible = destroys;
        if (destroys)
        {
            LayoutWidened(Current.Kind == "Ranged" ? RangedBox : MeleeBox);
            _widened.Position = new Vector2((Inbound ? Size.X : -Size.X) * (1 - eased), 0);
        }
        else
        {
            _sprite.Texture = Current.Kind == "Ranged" ? _ranged : _melee;
            _sprite.Size = Size;
            _sprite.Position = new Vector2((Inbound ? Size.X : -Size.X) * (1 - eased), 0);
        }
        Show();
    }
    private static float Ease(float value) => value * value * (3 - 2 * value);

    // The box in three pieces of its own art -- left of the cut, a plain column stretched over the gap, the rest -- and the katana centred in the gap.
    private void LayoutWidened((float X, float Width, float Cut) box)
    {
        var scale = Size.Y / AtlasHeight;
        var gap = Size.Y * DestroyGap;
        var leftWidth = (box.Cut - box.X) * scale;
        _widened.Size = Size;
        if (!Pieces.TryGetValue(box.X, out var pieces))
            Pieces[box.X] = pieces = (new AtlasTexture { Atlas = _atlas, Region = new Rect2(box.X, AtlasTop, box.Cut - box.X, AtlasHeight), FilterClip = true },
                new AtlasTexture { Atlas = _atlas, Region = new Rect2(box.Cut - 3, AtlasTop, 6, AtlasHeight), FilterClip = true },
                new AtlasTexture { Atlas = _atlas, Region = new Rect2(box.Cut, AtlasTop, box.X + box.Width - box.Cut, AtlasHeight), FilterClip = true });
        (_left.Texture, _middle.Texture, _right.Texture) = pieces;
        _left.Position = Vector2.Zero; _left.Size = new Vector2(leftWidth, Size.Y);
        _middle.Position = new Vector2(leftWidth - 1, 0); _middle.Size = new Vector2(gap + 2, Size.Y);
        _right.Position = new Vector2(leftWidth + gap, 0); _right.Size = new Vector2((box.X + box.Width - box.Cut) * scale, Size.Y);
        var side = Size.Y * .72f; // the bow's and katana's height in the tab
        _katana.Size = new Vector2(side, side);
        _katana.Position = new Vector2(leftWidth + gap / 2 - side / 2 + Size.Y * .04f, (Size.Y - side) / 2);
    }
}
