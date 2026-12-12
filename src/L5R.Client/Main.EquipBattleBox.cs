using Godot;
using L5R.Core;

namespace L5R.Client;

/// <summary>One way to attach one card to the selected Personality as a Battle action: the engine's option, drafted with him and the card already chosen.</summary>
internal sealed record EquipBattleRoute(ActionOption Option, string CardId, string Kind);

// Issue #1517 (Mendon): a Personality that may be equipped as a Battle action shows, when clicked, a box in the sidebar: "Equip (Battle): Attach an X, Y, or Z to them as an action.",
// naming the kinds of card (Item, Weapon, Armor, Follower, Spell) that may be attached to him now, from the hand or another legal source (a discard pile, under a Stronghold).
// Legality is Core's: every route is an enabled engine option of the Battle phase that attaches a card to him, and the kinds are those of the cards it offers:
//   * Equip (Battle) (the rulebook's Spell or Reserve card), with him as the performing Shugenja: each offered card;
//   * an Equip a card's grant allows in a battle (type "equip"), with him among its wielders: the card it equips;
//   * an attach ability (AbilityDefinition.Attach) whose wielder is its performer, or its own source, and that is him: each offered card, or its own source card.
// The box sits at the top of the sidebar, above his details. Clicking it lists those cards; choosing one drafts that option with him and the card chosen, and the usual payment and confirm follow.
public partial class Main
{
    private const string EquipBattleId = "equip-battle";
    private static readonly string[] EquipBattleKindOrder = ["Item", "Weapon", "Armor", "Follower", "Spell"];
    private string? _equipBattleFor; // the Personality whose box was clicked: its cards are listed

    private CardView? EquipBattleCard(string id) => FindCard(id) ?? View.Players.SelectMany(p => p.Underneath ?? []).FirstOrDefault(c => c.Id == id);

    // The kind a card is named by in the box: a Weapon or Armor Item by that keyword, otherwise its type.
    private static string? EquipBattleKind(CardView? card) => card?.Definition switch
    {
        { Type: CardType.Spell } => "Spell",
        { Type: CardType.Follower } => "Follower",
        { Type: CardType.Item } def => (def.Keywords ?? []).Contains("Weapon") ? "Weapon" : (def.Keywords ?? []).Contains("Armor") ? "Armor" : "Item",
        _ => null
    };

    internal EquipBattleRoute[] EquipBattleRoutes(CardView personality)
    {
        if (View.Phase != Phase.Battle || personality.Definition?.Type != CardType.Personality || personality.OwnerId != View.ViewerId) return [];
        var routes = new List<EquipBattleRoute>();
        void Add(ActionOption option, string cardId)
        {
            if (EquipBattleKind(EquipBattleCard(cardId)) is { } kind && !routes.Any(r => r.CardId == cardId)) routes.Add(new(option, cardId, kind));
        }
        foreach (var option in Actions.Where(a => a.Enabled && a.Command is not null))
        {
            var command = option.Command!;
            if (option.Type == "equip" && option.CardId is { } equipped && option.TargetIds?.Contains(personality.Id) == true)
            { Add(option with { Command = command with { TargetId = personality.Id } }, equipped); continue; }
            if (option.Type != "useAbility" || command.AbilityId is not { } id || !AbilityCatalog.All.TryGetValue(id, out var ability) || !ability.Timing.Contains("Battle", StringComparison.Ordinal)) continue;
            var wielder = id == EquipBattleId ? command.PerformerId
                : ability.Attach?.Wielder == AttachWielder.Performer ? command.PerformerId
                : ability.Attach?.Wielder == AttachWielder.Source ? option.CardId : null;
            if (wielder != personality.Id) continue;
            if (id != EquipBattleId && ability.Attach?.Card == AttachSource.Self) { if (option.CardId is { } self) Add(option, self); continue; }
            foreach (var target in option.TargetIds ?? []) Add(option with { Command = command with { TargetId = target } }, target);
        }
        return [.. routes];
    }

    // "Equip (Battle): Attach an Item, Weapon, or Spell to them as an action." The article agrees with the first kind named.
    internal static string EquipBattleText(IEnumerable<string> kinds)
    {
        var named = EquipBattleKindOrder.Where(kinds.Contains).ToArray();
        var list = named.Length switch { 1 => named[0], 2 => $"{named[0]} or {named[1]}", _ => string.Join(", ", named[..^1]) + ", or " + named[^1] };
        return $"Equip (Battle): Attach {("AEIOU".Contains(named[0][0]) ? "an" : "a")} {list} to them as an action.";
    }

    private static string EquipBattleSource(CardView card) => card.Zone switch
    {
        Zone.Hand => "in your hand",
        Zone.FateDiscard or Zone.DynastyDiscard => "in your discard pile",
        Zone.Underneath => "under your Stronghold",
        _ => ""
    };

    /// <summary>The box, or (once it is clicked) the cards it may attach. Returns true when the cards are listed, which then fill the sidebar's action area.</summary>
    private bool AddEquipBattleBox(VBoxContainer container, CardView personality)
    {
        if (_equipBattleFor is { } listed && listed != personality.Id) _equipBattleFor = null;
        if (_chosen is not null || View.PendingChoice is not null || View.PriorityPlayerId != View.ViewerId) { _equipBattleFor = null; return false; }
        var routes = EquipBattleRoutes(personality);
        if (routes.Length == 0) { _equipBattleFor = null; return false; }
        var at = 0; void Put(Control control) { container.AddChild(control); container.MoveChild(control, at++); } // at the top of the sidebar, above the card's details, so it is seen without scrolling
        if (_equipBattleFor != personality.Id)
        {
            var box = SidebarSkin.Button(EquipBattleText(routes.Select(r => r.Kind)), () => { _equipBattleFor = personality.Id; RenderInspector(); Highlight(); });
            box.Name = "EquipBattleBox"; box.AutowrapMode = TextServer.AutowrapMode.WordSmart; box.Disabled = !DecisionCanSubmit;
            box.TooltipText = "Choose the card to attach to " + personality.Definition!.Name + ":\n" + string.Join("\n", routes.Select(r => EquipBattleCard(r.CardId) is { } c ? $"{c.Definition!.Name} ({r.Kind}, {EquipBattleSource(c)})" : r.Kind));
            LinkToTable(box, routes.Select(r => (string?)r.CardId));
            Put(box);
            return false;
        }
        Put(Palette.Wrapped($"Equip (Battle): choose the card to attach to {personality.Definition!.Name}.", 18, Palette.Gold));
        foreach (var route in routes.OrderBy(r => Array.IndexOf(EquipBattleKindOrder, r.Kind)))
        {
            var card = EquipBattleCard(route.CardId)!;
            var button = SidebarSkin.Button($"{card.Definition!.Name} · {route.Kind} · {EquipBattleSource(card)}", () => { _equipBattleFor = null; _performerPicked = true; Choose(route.Option, keepTarget: true); });
            button.Name = "EquipBattleCard"; button.SetMeta("equip_card", route.CardId); button.AutowrapMode = TextServer.AutowrapMode.WordSmart; button.Disabled = !DecisionCanSubmit;
            LinkToTable(button, route.CardId);
            Put(button);
        }
        Put(SidebarSkin.Button("Cancel", () => { _equipBattleFor = null; RenderInspector(); Highlight(); }));
        return true;
    }
}
