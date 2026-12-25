using Godot;
using L5R.Core;

namespace L5R.Client;

/// <summary>Softly illuminated brass rail. Presentation never advances game state.</summary>
public partial class PhaseTrack : Control
{
    private readonly string[] _names = ["STRAIGHTEN", "EVENTS", "ACTION", "ATTACK", "DYNASTY", "END"];
    private readonly float[] _weights = new float[6];
    private int _active = -1;
    // Issue #667 (the phase-order marker): a turn may run its Dynasty Phase before its Attack Phase. The medallions are fixed positions ("slots") on the rail; the engine's order (MatchView.PhaseOrder,
    // null for the usual one) says which phase is in which slot, and the phase names slide between slots when it changes -- and slide back when the engine puts the usual order back.
    private readonly int[] _slotPhase = [0, 1, 2, 3, 4, 5]; // slot -> phase (an index of _names)
    private readonly float[] _labelPos = [0, 1, 2, 3, 4, 5]; // phase -> where its name is now, in (fractional) slots
    private readonly float[] _labelFrom = [0, 1, 2, 3, 4, 5];
    private int _activeSlot = -1;
    private bool _orderPresented;
    private const float LabelSlotsPerSecond = 2.2f;
    public bool LabelsSettled => Enumerable.Range(0, 6).All(p => Mathf.IsEqualApprox(_labelPos[p], SlotOf(p)));
    public string PhaseAtSlot(int slot) => _names[_slotPhase[slot]];
    public int ActiveSlot => _activeSlot;
    public float LabelPosition(int phase) => _labelPos[phase];
    private int SlotOf(int phase) => Array.IndexOf(_slotPhase, phase);
    private float _time;
    public Label PriorityLabel { get; private set; } = null!;
    private Color _priorityColor = Palette.Crane;
    public void PresentActions(MatchView view, ActionOption[] actions, bool available)
    {
        var pass = actions.FirstOrDefault(a => a.Enabled && a.Command is not null && a.Type is "pass" or "declineReaction");
        var actor = view.Players.Single(p => p.Id == view.PriorityPlayerId);
        var own = view.PriorityPlayerId == view.ViewerId;
        PriorityLabel.Text = view.WinnerId is not null ? "Match complete" : view.ReactionPresentation is { } response
            ? own ? response.DeclineLabel.Length == 0 ? "Your choice" : "Your response" : $"{actor.Name} · Responding"
            : own ? (pass is null ? "Your decision" : "You may act or pass") : $"{actor.Name} · Opponent may act";
        _opponentCue = own || view.WinnerId is not null ? null : PriorityLabel.Text; _thinkingCue = $"{actor.Name} · Opponent is thinking…";
        PriorityLabel.TooltipText = view.PendingChoice?.Prompt ?? PriorityLabel.Text;
        _priorityColor = own ? new Color("9ceafa") : new Color("efb967");
        PriorityLabel.Modulate = _priorityColor;
        UpdateArt();
    }
    // Issue #1688: a practice opponent that searches can take many seconds. After the first of them the cue says so and breathes, until it moves. It only ever stands in for the opponent's own cue:
    // an event decision's or a battle outcome's text stays.
    private const float ThinkingDelay = 1;
    private string? _opponentCue;
    private string _thinkingCue = "";
    private float _thinkingTime;
    public void PresentThinking(bool thinking, float delta)
    {
        _thinkingTime = thinking ? _thinkingTime + delta : 0;
        var shown = _thinkingTime >= ThinkingDelay;
        if (_opponentCue is null || PriorityLabel.Text != (shown ? _opponentCue : _thinkingCue) && !(shown && PriorityLabel.Text == _thinkingCue)) return;
        PriorityLabel.Text = shown ? _thinkingCue : _opponentCue;
        PriorityLabel.Modulate = shown && !ReducedMotion ? _priorityColor with { A = .8f + .2f * Mathf.Cos((_thinkingTime - ThinkingDelay) * 3) } : _priorityColor;
    }
    private TextureRect _plate = null!;
    public TurnIndicator TurnCue { get; } = new();
    private ShaderMaterial _art = null!;
    private readonly List<Button> _areas = [];
    // Actual medallion positions in the selected bitmap; labels/tooltips follow the artwork.
    private readonly float[] _centers = [190f / 1774, 471f / 1774, 748f / 1774, 1031f / 1774, 1319f / 1774, 1596f / 1774];
    public bool ReducedMotion { get; set; }
    public static int SegmentFor(Phase phase) => phase switch
    {
        Phase.Straighten => 0,
        Phase.Events => 1,
        Phase.Action => 2,
        Phase.AttackDeclaration or Phase.InfantryDeclaration or Phase.DefenseAssignment or Phase.CavalryDeclaration or Phase.CavalryDefense or Phase.BattleSelection or Phase.Battle => 3,
        Phase.Dynasty or Phase.DynastyDiscard => 4,
        Phase.End => 5,
        Phase.Finished => -1,
        _ => -1
    };
    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _art = new ShaderMaterial { Shader = GD.Load<Shader>("res://Art/phase-art.gdshader") };
        _art.SetShaderParameter("blank_lacquer", GD.Load<Texture2D>("res://Art/lacquer-phase-plate.png"));

        _plate = new TextureRect
        {
            Texture = GD.Load<Texture2D>("res://Art/six-phase-reference.png"),
            Material = _art,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            MouseFilter = MouseFilterEnum.Ignore,
            ShowBehindParent = true
        };
        AddChild(_plate);
        PriorityLabel = Palette.Text("", 19, Palette.Paper); PriorityLabel.HorizontalAlignment = HorizontalAlignment.Center;
        PriorityLabel.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; PriorityLabel.MouseFilter = MouseFilterEnum.Stop; AddChild(PriorityLabel);
        AddChild(TurnCue); TurnCue.Hide(); // Turn information is presented in the player plaques.
        CreateHelp();
        Resized += FitArtwork;
        FitArtwork();
    }
    // The approved raster has an outer mounting tab; align the lacquer frame itself.
    private const float FrameRight = 1748f / 1774f;
    public static float WidthForFrame(float width) => width / FrameRight + 34;
    public Rect2 PlateBounds { get { var bounds = _plate.GetGlobalRect(); return new(bounds.Position, new(bounds.Size.X * FrameRight, bounds.Size.Y)); } }
    private void FitArtwork()
    {
        var width = Math.Max(0, Size.X - 34);
        _plate.Position = new Vector2((Size.X - width - 34) / 2, 0);
        _plate.Size = new Vector2(width, Math.Min(82, width * 154 / 1774));
        _art.SetShaderParameter("plate_size", _plate.Size);
        for (var i = 0; i < _areas.Count; i++)
        {
            var left = i == 0 ? 0 : (_centers[i - 1] + _centers[i]) / 2;
            var right = i == 5 ? 1 : (_centers[i] + _centers[i + 1]) / 2;
            _areas[i].Position = _plate.Position + new Vector2(left * width, 0);
            _areas[i].Size = new Vector2((right - left) * width, Math.Min(_plate.Size.Y, 94));
        }
        PriorityLabel.Position = new Vector2(_plate.Position.X + 20, _plate.Size.Y + 3);
        PriorityLabel.Size = new Vector2(Math.Max(100, width - 40), 32);
        TurnCue.Position = new Vector2(320, 94);
        TurnCue.Size = new Vector2(Math.Max(360, Size.X - 320), 40);
        HelpButton.Position = new Vector2(_plate.Position.X + width + 3, Math.Max(0, _plate.Size.Y / 2 - 14));
        HelpButton.Size = new Vector2(28, 28);
        PlaceHelp();
        QueueRedraw();
    }
    public void Present(MatchView view)
    {
        TurnCue.Present(view);
        TurnCue.ReducedMotion = ReducedMotion;
        _battleWithinAction = view.WinnerId is null && view.Phase != Phase.Finished && view.ActionPhaseTurnPlayerId is not null;
        ApplyOrder(view.PhaseOrder);
        var next = SegmentFor(_battleWithinAction ? Phase.Action : view.Phase);
        var nextSlot = next < 0 ? -1 : SlotOf(next);
        if (_activeSlot < 0 && nextSlot >= 0) _weights[nextSlot] = 1;
        _active = next; _activeSlot = nextSlot;
        HelpButton.Disabled = next < 0;
        _turnContext = $"Turn {view.TurnNumber} · {view.Players.Single(p => p.Id == (view.ActionPhaseTurnPlayerId ?? view.ActivePlayerId)).Clan}";
        if (_areas.Count == 0)
            for (var i = 0; i < _names.Length; i++)
            {
                var index = i;
                var area = new Button { Flat = true, MouseFilter = MouseFilterEnum.Stop, FocusMode = FocusModeEnum.All, AccessibilityName = _names[i] + " phase help", AccessibilityDescription = SegmentHelp(i) };
                foreach (var state in new[] { "normal", "hover", "pressed", "focus" }) area.AddThemeStyleboxOverride(state, new StyleBoxEmpty());
                area.MouseEntered += () => { _hoverIndex = index; _hoverTime = 0; };
                area.MouseExited += () => { if (_hoverIndex == index) _hoverIndex = -1; if (!area.HasFocus()) HideHelp(); };
                area.FocusEntered += () => ShowHelp(index);
                area.FocusExited += HideHelp;
                area.Pressed += () => ShowHelp(index);
                area.GuiInput += e => HelpInput(e, index, area);
                AddChild(area); _areas.Add(area);
            }
        for (var slot = 0; slot < _areas.Count; slot++) { _areas[slot].AccessibilityName = _names[_slotPhase[slot]] + " phase help"; _areas[slot].AccessibilityDescription = SegmentHelp(_slotPhase[slot]); }
        if (_help.Visible) ShowHelp(_helpIndex);
        FitArtwork();
        UpdateArt();
    }
    // The order the engine says this turn runs in: unknown or malformed orders are the usual one. The first presentation, and any presentation in reduced motion, puts the names in place at once.
    private void ApplyOrder(string[]? order)
    {
        var phases = order is { Length: 6 } ? order.Select(name => Array.IndexOf(_names, name.ToUpperInvariant())).ToArray() : null;
        if (phases is null || phases.Distinct().Count() != 6 || phases.Any(p => p < 0)) phases = [0, 1, 2, 3, 4, 5];
        if (!phases.SequenceEqual(_slotPhase))
        {
            for (var p = 0; p < 6; p++) _labelFrom[p] = _labelPos[p];
            Array.Copy(phases, _slotPhase, 6);
            ReorderedThisTurn = order is not null;
        }
        if (!_orderPresented || ReducedMotion) SnapLabels();
        _orderPresented = true;
    }
    private void SnapLabels() { for (var p = 0; p < 6; p++) { _labelPos[p] = SlotOf(p); _labelFrom[p] = _labelPos[p]; } }
    public bool ReorderedThisTurn { get; private set; }
    private float CenterAt(float slot)
    {
        var low = Mathf.Clamp(Mathf.FloorToInt(slot), 0, 5); var high = Math.Min(5, low + 1);
        return Mathf.Lerp(_centers[low], _centers[high], Mathf.Clamp(slot - low, 0, 1));
    }
    public override void _Process(double delta)
    {
        TurnCue.ReducedMotion = ReducedMotion;
        if (_hoverIndex >= 0) { _hoverTime += (float)delta; if (_hoverTime >= .25f && !_help.Visible) ShowHelp(_hoverIndex); }
        PlaceHelp();
        if (ReducedMotion && !LabelsSettled) { SnapLabels(); QueueRedraw(); }
        if (ReducedMotion && _weights.Select((weight, i) => weight == (i == _activeSlot ? 1 : 0)).All(settled => settled)) return;
        _time += (float)delta;
        // Issue #875: the glow pulse is a shader parameter; the plate's labels are only redrawn when a weight, a label position or the focused phase changes.
        var moved = false;
        for (var i = 0; i < 6; i++)
        {
            var weight = ReducedMotion ? (i == _activeSlot ? 1 : 0) : Mathf.MoveToward(_weights[i], i == _activeSlot ? 1 : 0, (float)delta / .45f);
            moved |= weight != _weights[i]; _weights[i] = weight;
        }
        for (var p = 0; p < 6; p++)
        {
            var position = Mathf.MoveToward(_labelPos[p], SlotOf(p), (float)delta * LabelSlotsPerSecond);
            moved |= position != _labelPos[p]; _labelPos[p] = position;
        }
        var focused = _areas.FindIndex(a => a.HasFocus());
        UpdateArt(moved || focused != _drawnFocus);
        _drawnFocus = focused;
    }
    private int _drawnFocus = -1;
    public void PresentLight(float time, bool animate)
    {
        _time = time;
        ReducedMotion = !animate;
        TurnCue.ReducedMotion = ReducedMotion;
        PlaceHelp();
        if (ReducedMotion) { for (var i = 0; i < 6; i++) _weights[i] = i == _activeSlot ? 1 : 0; SnapLabels(); }
        UpdateArt();
    }
    private void UpdateArt(bool redraw = true)
    {
        if (_art is null) return;

        _art.SetShaderParameter("phase_weights", new Vector4(
            Mathf.SmoothStep(0, 1, _weights[0]), Mathf.SmoothStep(0, 1, _weights[1]),
            Mathf.SmoothStep(0, 1, _weights[2]), Mathf.SmoothStep(0, 1, _weights[3])));
        _art.SetShaderParameter("phase_tail", new Vector2(Mathf.SmoothStep(0, 1, _weights[4]), Mathf.SmoothStep(0, 1, _weights[5])));
        _art.SetShaderParameter("glow_energy", ReducedMotion ? 1 : 1 + .045f * Mathf.Sin(_time * Mathf.Tau / 5.8f));
        if (redraw) QueueRedraw();
    }
    public int ActiveSegment => _active;
    public IReadOnlyList<Button> HelpRegions => _areas;
    public bool HelpVisible => _help.Visible;
    public string HelpText => _helpBody.Text;
    public override void _Draw()
    {
        if (_plate is null) return;
        foreach (var area in _areas.Where(a => a.HasFocus())) DrawRect(new Rect2(area.Position + Vector2.One * 3, area.Size - Vector2.One * 6), Palette.Gold with { A = .6f }, false, 1);
        var fontSize = Math.Clamp((int)(_plate.Size.X / 57), 12, 22);
        while (fontSize > 8 && _names.Any(n => Palette.Title.GetStringSize(n, fontSize: fontSize).X > _plate.Size.X * .14f)) fontSize--;
        var baseline = _plate.Size.Y * .48f;
        for (var i = 0; i < 6; i++)
        {
            // Phase i's name: lit with its slot, drawn where it is now (sliding between slots when the order changes; the two names that swap pass over and under each other).
            var color = new Color("bca477").Lerp(new Color("f6dbad"), Mathf.SmoothStep(0, 1, _weights[SlotOf(i)]));
            var labelWidth = _plate.Size.X * .15f;
            var travel = Mathf.Abs(SlotOf(i) - _labelFrom[i]);
            var lift = travel < .001f || ReducedMotion ? 0 : Mathf.Sin(Mathf.Pi * Mathf.Clamp(1 - Mathf.Abs(SlotOf(i) - _labelPos[i]) / travel, 0, 1)) * _plate.Size.Y * .17f * (SlotOf(i) > _labelFrom[i] ? -1 : 1);
            var position = new Vector2(_plate.Position.X + CenterAt(_labelPos[i]) * _plate.Size.X - labelWidth / 2, baseline + lift);
            DrawString(Palette.Title, position + new Vector2(0, 2), _names[i], HorizontalAlignment.Center, labelWidth, fontSize, new Color(0, 0, 0, .8f));
            DrawString(Palette.Title, position, _names[i], HorizontalAlignment.Center, labelWidth, fontSize, color);
        }
    }
}
