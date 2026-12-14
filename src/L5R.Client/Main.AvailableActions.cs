using Godot;
using L5R.Core;

namespace L5R.Client;

// Issue #1549 (design trial, Mendon's revision 2026-12-14): a "Show available actions" toggle at the top of the sidebar replaces the sidebar with the Action menu, every action
// the player may take now in any phase and window, grouped by where the card is (battlefield, hand, home, provinces, dead pile, discard piles), then the sidebar's own pass and
// phase buttons. "Return to sidebar" brings the usual sidebar back. It reads only the engine's enabled ActionOptions (Core decides what is legal); clicking a line begins that
// action as its card's own button would, and the draft (targets, payment, Play) continues in the sidebar.
public partial class Main
{
    private bool _availableOpen;
    private Button _availableToggle = null!;
    private VBoxContainer _sidebarNormal = null!, _availableList = null!;
    private ScrollContainer _availableMenu = null!;
    private ActionOption? _availableDraftAtOpen;
    private readonly Dictionary<int, ActionOption> _availableOptions = []; // each menu line's option, by the key its control carries (the replay check reads it)

    // The toggle, then two columns in the same place: the usual sidebar (returned, for the rest of the build to fill) and the Action menu, one shown at a time.
    private VBoxContainer BuildAvailableActions(VBoxContainer side)
    {
        _availableToggle = SidebarSkin.Button("Show available actions", () => SetAvailableOpen(!_availableOpen));
        _availableToggle.CustomMinimumSize = new Vector2(0, 44);
        side.AddChild(_availableToggle);
        _availableMenu = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill, Visible = false };
        _availableList = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; _availableList.AddThemeConstantOverride("separation", 8);
        _availableMenu.AddChild(_availableList); side.AddChild(_availableMenu);
        _sidebarNormal = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill }; _sidebarNormal.AddThemeConstantOverride("separation", 10);
        side.AddChild(_sidebarNormal);
        return _sidebarNormal;
    }

    private void SetAvailableOpen(bool open)
    {
        _availableOpen = open; _availableDraftAtOpen = _chosen;
        RenderAvailableActions();
    }

    private sealed record AvailableRow(string Group, int Order, string Title, string Detail, string? Cost, ActionOption Option, int Variants);

    private static readonly string[] TurnTypes = ["pass", "passAllBattles", "endDynasty", "proclaim", "declineReaction", "declineAdditionalAction", "chooseShinden", "declareAttack"];

    private (string Group, int Order) AvailableGroup(ActionOption option)
    {
        if (option.CardId is null || TurnTypes.Contains(option.Type)) return ("Turn", 9);
        var card = FindCard(option.CardId);
        if (option.Type is "purchase") return ("In your provinces", 3);
        return card?.Zone switch
        {
            Zone.Hand => ("In your hand", 1),
            Zone.Battlefield => ("At the battlefield", 0),
            Zone.Home or Zone.Attached or Zone.Region or Zone.Celestial or Zone.EventInPlay or Zone.Stronghold => ("In play at home", 2),
            Zone.Province => ("In your provinces", 3),
            Zone.Dead => ("Your dead pile", 4),
            Zone.FateDiscard or Zone.DynastyDiscard => ("Your discard piles", 5),
            Zone.RemovedFromGame => ("Removed from the game", 6),
            _ => ("Other", 8)
        };
    }

    private AvailableRow[] AvailableRows()
    {
        if (_session.Snapshot is null || View.WinnerId is not null) return [];
        var rows = new List<AvailableRow>();
        foreach (var same in Actions.Where(a => a.Enabled && a.Command is not null && a.Type != "concede" && !TurnTypes.Contains(a.Type))
                     .GroupBy(a => (a.CardId, a.Type, Ability: a.Command!.AbilityId ?? a.AlternativeCost?.AbilityId)))
        {
            var option = same.First();
            var (group, order) = AvailableGroup(option);
            var name = option.CardId is { } id ? FindCard(id)?.Definition?.Name : null;
            var label = option.Label;
            if (name is not null && label.StartsWith(name, StringComparison.Ordinal)) label = label[name.Length..].TrimStart(' ', ':', '·', '-');
            if (name is not null && option.Type is "purchase" or "equip" or "discardProvince" || name is not null && label.EndsWith(" " + name, StringComparison.Ordinal)) label = label.Replace(" " + name, "");
            var cost = option.Quote?.Cost is { } q ? q : option.Gold?.Cost;
            if (cost is > 0) label = System.Text.RegularExpressions.Regex.Replace(label, @"\s*·\s*(full cost\s*)?(\d+ Gold|full cost)\b", "", System.Text.RegularExpressions.RegexOptions.IgnoreCase).Trim();
            rows.Add(new(group, order, name ?? label, name is null ? "" : label, cost is > 0 ? $"{cost} Gold" : null, option, same.Count()));
        }
        return rows.OrderBy(r => r.Order).ThenBy(r => r.Title).ToArray();
    }

    private void RenderAvailableActions()
    {
        if (_availableMenu is null) return;
        // A lesson's coach points at the usual sidebar; the menu is not part of the tutorials.
        _availableToggle.Visible = _session.Tutorial is null;
        if (_session.Tutorial is not null) _availableOpen = false;
        // An action begun from the menu (or from the table) continues in the usual sidebar: its targets, payment and confirmation are there.
        if (_availableOpen && _chosen is not null && !ReferenceEquals(_chosen, _availableDraftAtOpen)) _availableOpen = false;
        var rows = AvailableRows();
        // One block per card; two copies of a card offering the same actions are one block ("×2"), whose lines begin the first copy's.
        var blocks = rows.GroupBy(r => (r.Group, r.Order, CardId: r.Option.CardId)).Select(g => g.ToArray())
            .GroupBy(b => (b[0].Group, b[0].Title, Lines: string.Join("|", b.Select(r => r.Detail + r.Cost)))).Select(g => (Rows: g.First(), Copies: g.Count())).ToArray();
        _availableToggle.Text = _availableOpen ? "Return to sidebar" : rows.Length > 0 ? $"Show available actions ({rows.Length})" : "Show available actions";
        _availableMenu.Visible = _availableOpen; _sidebarNormal.Visible = !_availableOpen;
        if (!_availableOpen) return;
        Palette.Clear(_availableList); _availableOptions.Clear();
        _availableList.AddChild(Palette.Text("AVAILABLE ACTIONS", 12, Palette.Gold));
        var when = View.PendingChoice is not null ? View.ReactionPresentation?.Title ?? "Reaction window" : HumanPhase(View.Phase) + (BattleTracker.InBattle(View.Phase) && View.CurrentBattleProvince is int p ? $" · Province {p + 1}" : "");
        var title = Palette.Wrapped(when, 24); title.AddThemeFontOverride("font", SidebarSkin.Bold); _availableList.AddChild(title);
        if (View.PriorityPlayerId != View.ViewerId && rows.Length == 0)
        {
            _availableList.AddChild(Palette.Wrapped($"{View.Players[View.PriorityPlayerId].Clan} is deciding. Your actions are listed here when you next have an opportunity.", 17, Palette.PaperDim));
            return;
        }
        _availableList.AddChild(Palette.Wrapped(rows.Length == 0 ? "No card actions are available now." : $"{rows.Length} action{(rows.Length == 1 ? "" : "s")} you may take now. Click one to begin it.", 16, Palette.PaperDim));
        foreach (var group in blocks.GroupBy(b => b.Rows[0].Group))
        {
            _availableList.AddChild(new HSeparator());
            _availableList.AddChild(Palette.Text(group.Key.ToUpperInvariant(), 12, Palette.Gold));
            foreach (var (cardRows, copies) in group) _availableList.AddChild(AvailableCardBlock(cardRows, copies));
        }
        // Passing, ending the phase, declaring an attack: the sidebar's own buttons, so the menu holds every action.
        var turn = Actions.Where(a => TurnTypes.Contains(a.Type)).ToArray();
        if (turn.Length > 0)
        {
            _availableList.AddChild(new HSeparator());
            _availableList.AddChild(Palette.Text("OR", 12, Palette.Gold));
            foreach (var option in turn) AddAction(_availableList, option);
        }
    }

    private Control AvailableCardBlock(AvailableRow[] rows, int copies)
    {
        var block = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        block.AddThemeStyleboxOverride("panel", SidebarSkin.Inset());
        var body = new VBoxContainer(); body.AddThemeConstantOverride("separation", 4); block.AddChild(body);
        var name = Palette.Wrapped(rows[0].Title + (copies > 1 ? $"  ×{copies}" : ""), 19); name.AddThemeFontOverride("font", SidebarSkin.Bold); body.AddChild(name);
        foreach (var row in rows) body.AddChild(AvailableLine(row));
        return block;
    }

    // One action of the card: its words, its Gold, and a hover that marks it as clickable.
    private Control AvailableLine(AvailableRow row)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop, MouseDefaultCursorShape = Control.CursorShape.PointingHand, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, TooltipText = row.Option.Label };
        var normal = new StyleBoxFlat { BgColor = new Color(1, 1, 1, .035f), ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 6, ContentMarginBottom = 6, BorderWidthLeft = 3, BorderColor = Palette.Gold with { A = .55f } };
        var hover = (StyleBoxFlat)normal.Duplicate(); hover.BgColor = Palette.Gold with { A = .16f }; hover.BorderColor = Palette.Gold;
        var key = _availableOptions.Count; _availableOptions[key] = row.Option; panel.SetMeta("available_option", key);
        panel.AddThemeStyleboxOverride("panel", normal);
        panel.MouseEntered += () => panel.AddThemeStyleboxOverride("panel", hover);
        panel.MouseExited += () => panel.AddThemeStyleboxOverride("panel", normal);
        panel.GuiInput += e => { if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left }) StartAvailable(row.Option); };
        var line = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; line.AddThemeConstantOverride("separation", 10); panel.AddChild(line);
        var words = Palette.Wrapped(row.Detail + (row.Variants > 1 && row.Option.Type != "purchase" ? $"  ({row.Variants} choices)" : ""), 16, Palette.Paper);
        words.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; words.MouseFilter = Control.MouseFilterEnum.Ignore; words.MaxLinesVisible = 3; words.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis; line.AddChild(words);
        if (row.Cost is { } cost) { var gold = Palette.Text(cost, 16, Palette.Gold); gold.MouseFilter = Control.MouseFilterEnum.Ignore; gold.SizeFlagsVertical = Control.SizeFlags.ShrinkBegin; line.AddChild(gold); }
        return panel;
    }

    private void StartAvailable(ActionOption option)
    {
        _availableOpen = false; RenderAvailableActions();
        Choose(option); // the same draft as the card's own button: its targets, payment and Play button follow in the sidebar
    }
}
