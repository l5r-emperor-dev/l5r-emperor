using Godot;
using L5R.Core;

namespace L5R.Client;

// Issue #1672 (Mendon: "Koan's Whisper should be able to select a province by clicking on it. So should any other ability that allows a player to select a province."): every choice of a
// province takes a click on that province on the table -- its Dynasty card or Region, its province button, its placard -- as well as the sidebar list. Core offers the legal provinces
// and validates the answer; the client only maps the click to the engine's own option.
//   * a province target slot (Koan's Whisper, Benediction, Grasp of Earth): the slot that offers the province takes it, whichever group is open (SelectMultiCard, SelectProvince);
//   * "an enemy province" (Two Fronts): the province picker every "target a province" ability uses (IsProvinceTarget, ProvinceOwnerOf);
//   * a target that is put into one of your provinces (Scavenging Party, The Forgotten Temple, Overpower, Passing, Minori): the destination, once the target is chosen;
//   * a pending answer naming a province (Tested Land, Your Clan Needs You, a deck-searched Region's province, Asset Denial's discard, A Moving Battle's and Aroru's battlefield):
//     the option whose ProvinceOwner and Provinces name the clicked province.
public partial class Main
{
    /// <summary>Whose province a province-target option chooses: the option's player for "any province", the enemy for "an enemy province", or null for any other option.</summary>
    private static int? ProvinceOwnerOf(ActionOption o) => o.Command?.TargetPlayerId
        ?? (o.Command is { AbilityId: { } id } command && AbilityCatalog.All.TryGetValue(id, out var ability) && ability.Target == "enemy-province" ? 1 - command.PlayerId : null);

    // ---- a target put into one of your provinces ----
    private static bool ChoosesOwnDestination(ActionOption o) => o is { Type: "useAbility", Provinces.Length: > 1, Command: { AbilityId: { } id } }
        && AbilityCatalog.All.TryGetValue(id, out var ability) && ability.ChoosesOwnProvince;
    private bool OwnDestinationActive => _chosen is { Command.TargetId: not null } draft && ChoosesOwnDestination(draft);
    private bool OwnDestinationLegal(int owner, int province) => OwnDestinationActive && owner == _chosen!.Command!.PlayerId && _chosen.Provinces!.Contains(province);
    private bool OwnDestinationChosen(int owner, int province) => OwnDestinationActive && owner == _chosen!.Command!.PlayerId && _chosen.Command.Province == province;

    private void ChooseOwnDestination(int owner, int province)
    {
        if (!DecisionCanSubmit || !OwnDestinationLegal(owner, province)) return;
        _chosen = _chosen! with { Command = _chosen.Command! with { Province = province } };
        RenderInspector(); Highlight();
    }

    private void RenderOwnDestinationPicker(ActionOption action)
    {
        _inspector.AddChild(Palette.Text("CHOOSE ONE OF YOUR PROVINCES", 11, Palette.Gold));
        _inspector.AddChild(Palette.Wrapped("Click a highlighted province on the table or choose below.", 13, Palette.PaperDim));
        var owner = action.Command!.PlayerId;
        foreach (var index in action.Provinces!.Distinct().Order())
        {
            var provinceIndex = index;
            var chosen = action.Command.Province == provinceIndex;
            var label = ProvinceLabel(owner, provinceIndex);
            var row = SidebarSkin.Button((chosen ? "✓  " : "○  ") + label, () => ChooseOwnDestination(owner, provinceIndex));
            row.Alignment = HorizontalAlignment.Left; row.AutowrapMode = TextServer.AutowrapMode.WordSmart; row.ClipText = true;
            row.SetMeta("province_target_row", $"{owner}:{provinceIndex}"); row.TooltipText = label; row.Disabled = !DecisionCanSubmit;
            if (chosen) row.AddThemeStyleboxOverride("normal", SidebarSkin.Surface(true, tint: new Color(1.35f, 1.2f, .9f)));
            row.MouseEntered += () => HoverProvinceTarget(owner, provinceIndex, true);
            row.MouseExited += () => HoverProvinceTarget(owner, provinceIndex, false);
            row.TreeExiting += () => HoverProvinceTarget(owner, provinceIndex, false);
            _inspector.AddChild(row);
        }
    }

    // ---- a province target slot ----
    /// <summary>The province slot that offers this province: the open one first, else the only other one.</summary>
    private string? MultiProvinceSlotFor(int owner, int province)
    {
        if (!MultiTargetActive) return null;
        bool Offers(TargetSlotOption s) => s.Kind == TargetSlotKinds.Province && s.ProvinceChoices?.Any(c => c.Owner == owner && c.Index == province) == true;
        if (MultiProvinceSlot is { } open && Offers(open)) return open.Slot;
        return MultiUpFront.Where(Offers).Select(s => s.Slot).FirstOrDefault();
    }

    // ---- a pending answer naming a province ----
    private ActionOption[] PendingProvinceOptions(int owner, int province) =>
        Actions.Where(a => a.Enabled && a.Command is not null && a.ProvinceOwner == owner && a.Provinces?.Contains(province) == true).ToArray();

    private bool PendingProvinceLegal(int owner, int province) => View.PendingChoice is not null && _chosen is null && PendingProvinceOptions(owner, province).Length > 0;

    /// <summary>A click on a province while a pending answer names provinces. False when no offered answer names a province, so the click goes on as before.</summary>
    private bool SelectPendingProvince(int owner, int province)
    {
        if (View.PendingChoice is null || !Actions.Any(a => a.Enabled && a.ProvinceOwner is not null)) return false;
        if (_chosen is not null && !(_chosen.ProvinceOwner is not null && Actions.Contains(_chosen))) return false; // another draft is open
        var matches = PendingProvinceOptions(owner, province);
        // A Moving Battle: one answer per Personality and battlefield; the Personality selected first decides which.
        if (matches.Length > 1 && (_decisionSelection ?? _chosen)?.Command?.TargetId is { } picked) matches = matches.Where(m => m.Command!.TargetId == picked).ToArray();
        if (matches.Length == 0) { SetNotice("Choose one of the highlighted provinces."); return true; }
        if (matches.Length > 1) { SetNotice("More than one choice moves to this battlefield. Choose the card first, then the battlefield."); return true; }
        var option = matches[0];
        if (GenericDecisionActive) SelectCandidateOption(option);
        else if (option.Type == "chooseSearchProvince" || option.Gold is not null) Choose(option);
        else if (DecisionCanSubmit) _ = Submit(option.Command!);
        return true;
    }
}
