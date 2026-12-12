using Godot;
using L5R.Core;

namespace L5R.Client;

// Issue #1520 (Mendon): "Choose one or two of your provinces" (Consecration, Asahina Shigemitsu - exp) and Hidden Falls Dojo's "one or two of the Defender's provinces". Core offers one option per
// set of provinces (each single province and each pair, in GameCommand.Provinces, with no TargetPlayerId); the client read them as variants of one play, so bowing Consecration confirmed the first
// set (province 1) without asking. Now the draft asks: the provinces are lit on the table and listed in the sidebar, a click chooses or unchooses one (up to the most a set may hold), and the
// action's button confirms the option whose set is exactly the one chosen. With only one province left there is one option, chosen without asking.
public partial class Main
{
    private readonly List<int> _provinceSet = [];
    private string? _provinceSetKey; // the play the chosen provinces belong to: a new play starts with none chosen

    private static bool IsProvinceSet(ActionOption o) =>
        o is { Type: "useAbility", Provinces.Length: > 0, Movement: null, Attack: null, Command: { TargetPlayerId: null, TargetId: null, AbilityId: not null, Provinces.Length: > 0 } };

    private ActionOption[] ProvinceSetSiblings(ActionOption o) => Actions.Where(a => a.Enabled && IsProvinceSet(a) && a.CardId == o.CardId && a.Command!.AbilityId == o.Command!.AbilityId
        && a.Command.PerformerId == o.Command.PerformerId && a.Command.CostOption == o.Command.CostOption).ToArray();

    private bool NeedsProvinceSetPick(ActionOption o) => IsProvinceSet(o) && ProvinceSetSiblings(o).Length > 1;

    private bool ProvinceSetActive => _chosen is { } chosen && NeedsProvinceSetPick(chosen);

    // Whose provinces: the Defender's for Hidden Falls Dojo, otherwise the acting player's own.
    private int ProvinceSetOwner(ActionOption o) =>
        AbilityCatalog.All.TryGetValue(o.Command!.AbilityId!, out var ability) && ability.Target == EmperorStrongholdBatch1Abilities.HiddenFallsTarget ? 1 - View.ActivePlayerId : o.Command.PlayerId;

    private string ProvinceSetKey(ActionOption o) => $"{o.CardId}/{o.Command!.AbilityId}/{o.Command.PerformerId}/{o.Command.CostOption}";

    private List<int> ChosenProvinceSet()
    {
        if (_chosen is { } chosen && ProvinceSetKey(chosen) != _provinceSetKey) { _provinceSet.Clear(); _provinceSetKey = ProvinceSetKey(chosen); }
        return _provinceSet;
    }

    private int ProvinceSetMax(ActionOption o) => ProvinceSetSiblings(o).Max(s => s.Provinces!.Length);

    private bool ProvinceSetLegal(int owner, int province) =>
        ProvinceSetActive && owner == ProvinceSetOwner(_chosen!) && ProvinceSetSiblings(_chosen!).Any(s => s.Provinces!.Contains(province));

    private bool ProvinceSetChosen(int owner, int province) => ProvinceSetActive && owner == ProvinceSetOwner(_chosen!) && ChosenProvinceSet().Contains(province);

    // The option whose set is exactly the provinces chosen, or null.
    private ActionOption? ProvinceSetMatch(ActionOption o)
    {
        var chosen = ChosenProvinceSet();
        return chosen.Count == 0 ? null : ProvinceSetSiblings(o).FirstOrDefault(s => s.Provinces!.Length == chosen.Count && s.Provinces.All(chosen.Contains));
    }

    /// <summary>A click on a province (on the table or in the list) while provinces are being chosen. Returns false when none are.</summary>
    private bool ToggleProvinceSet(int owner, int province)
    {
        if (!ProvinceSetActive) return false;
        if (!ProvinceSetLegal(owner, province)) { SetNotice("Choose one of the highlighted provinces."); return true; }
        var chosen = ChosenProvinceSet();
        if (!chosen.Remove(province))
        {
            if (chosen.Count >= ProvinceSetMax(_chosen!)) { SetNotice($"At most {ProvinceSetMax(_chosen!)} provinces. Click a chosen one to unchoose it."); return true; }
            chosen.Add(province);
        }
        if (ProvinceSetMatch(_chosen!) is { } match) _chosen = match with { Command = match.Command! with { SourceIds = _chosen!.Command!.SourceIds } };
        RenderInspector(); Highlight();
        return true;
    }

    private void RenderProvinceSetPicker(ActionOption action)
    {
        var owner = ProvinceSetOwner(action);
        var max = ProvinceSetMax(action);
        var whose = owner == View.ViewerId ? "your" : "the Defender's";
        var name = action.CardId is { } cardId && FindCard(cardId)?.Definition?.Name is { } cardName ? cardName : "This action";
        var heading = Palette.Wrapped($"{name}: choose {(max >= 2 ? "one or two" : "one")} of {whose} provinces.", 20, Palette.Gold);
        heading.Name = "ProvinceSetPrompt"; _inspector.AddChild(heading);
        _inspector.AddChild(Palette.Wrapped("Click the provinces on the table or below. Click a chosen province again to unchoose it, then confirm.", 14, Palette.PaperDim));
        var chosen = ChosenProvinceSet();
        foreach (var index in ProvinceSetSiblings(action).SelectMany(s => s.Provinces!).Distinct().Order())
        {
            var provinceIndex = index;
            var on = chosen.Contains(index);
            var row = SidebarSkin.Button((on ? "✓  " : "○  ") + ProvinceLabel(owner, index), () => ToggleProvinceSet(owner, provinceIndex));
            row.Alignment = HorizontalAlignment.Left; row.AutowrapMode = TextServer.AutowrapMode.WordSmart; row.ClipText = true; row.Disabled = !DecisionCanSubmit;
            row.SetMeta("province_set_row", index);
            if (on) row.AddThemeStyleboxOverride("normal", SidebarSkin.Surface(true, tint: new Color(1.35f, 1.2f, .9f)));
            row.MouseEntered += () => HoverProvinceTarget(owner, provinceIndex, true);
            row.MouseExited += () => HoverProvinceTarget(owner, provinceIndex, false);
            row.TreeExiting += () => HoverProvinceTarget(owner, provinceIndex, false);
            _inspector.AddChild(row);
        }
        var match = ProvinceSetMatch(action);
        _inspector.AddChild(Palette.Wrapped(match is null ? $"Choose {(max >= 2 ? "one or two provinces" : "a province")} to continue."
            : $"Chosen: province{(chosen.Count == 1 ? "" : "s")} {string.Join(" and ", chosen.Order().Select(p => p + 1))}.", 14, match is null ? Palette.Error : Palette.Gold));
        var (required, ready) = RenderGoldPanel(action);
        AddConfirm(CommitButtonLabel(action), required, ready, () => (match ?? action).Command! with { SourceIds = required > 0 ? _sources.ToArray() : (match ?? action).Command!.SourceIds }, "Cancel action", match is not null && action.Enabled);
    }
}
