using Godot;
using L5R.Core;

namespace L5R.Client;

public partial class Main
{
    // Exactly the engine's methods and token ids. The client never invents a method from a card's printed production: a quote with no
    // Sources (an older payload) offers none, so no id the engine did not name can be selected, and a published alternative such as
    // Jade Mine's "#alt" is selectable only because the engine listed it.
    private static readonly PaymentSource[] NoPaymentMethods = [];
    private static PaymentSource[] PaymentMethods(GoldQuote quote) => quote.Sources ?? NoPaymentMethods;

    // "reduce" (issue #667, Profits: "reduce the total Gold produced by 1") is the one method that produces less than zero.
    private static bool PaymentMethodUnderstood(PaymentSource method) =>
        (method.Produced > 0 || method.Discards is { Length: > 0 } /* issue #1505: Keigo, once a hand card is picked */ || method.Kind == "reduce" && method.Produced < 0) && method.Kind is "bow" or "produce" or "reaction" or "destroy" or "discount" or "reduce";

    // Hovering (or focusing) a payment method highlights the card it belongs to, so each Profits in play names its own card.
    private string? _hoveredPaymentCardId;
    private void HoverPaymentCard(string? cardId)
    {
        if (_hoveredPaymentCardId == cardId) return;
        _hoveredPaymentCardId = cardId; Highlight();
    }

    // Holdings the player has chosen to bow for the payment in progress: drawn bowed on the table before anything is committed.
    private HashSet<string> _previewBows = [];
    private string? _previewBowFlip;

    private HashSet<string> PreviewBowedCards() => _chosen is { } chosen && QuoteFor(chosen) is { } quote
        ? PaymentMethods(quote).Where(m => m.Kind == "bow" && _sources.Contains(m.Id)).Select(m => m.CardId).ToHashSet() : [];

    // Gold chosen sources contribute: producers and reactions add, a "reduce" source subtracts; cost reductions are not Gold.
    private int PaidGold(GoldQuote quote) => PaymentMethods(quote).Where(m => _sources.Contains(m.Id) && m.Kind != "discount").Sum(MethodGold);

    // Issue #1505: a source whose Gold is the Focus Value of a discarded hand card (Asahina Keigo) gives what the engine lists for the card picked for it, and nothing until one is.
    private readonly Dictionary<string, string> _paymentDiscards = new(StringComparer.Ordinal);
    private string? _discardPickFor;
    private PaymentDiscardOption? PickedDiscard(PaymentSource method) =>
        method.Discards is { } options && _paymentDiscards.TryGetValue(method.Id, out var cardId) ? options.FirstOrDefault(o => o.CardId == cardId) : null;
    private int MethodGold(PaymentSource method) => method.Discards is null ? method.Produced : PickedDiscard(method)?.Produced ?? 0;
    private bool DiscardMissing(PaymentSource method) => method.Discards is not null && PickedDiscard(method) is null;
    private PaymentDiscardOption[] DiscardChoices(PaymentSource method) =>
        (method.Discards ?? []).Where(o => o.CardId != (_chosen?.CardId ?? _chosen?.Command?.CardId)).ToArray(); // never the card being paid for

    // The hand card clicked while a Focus-Value source waits for its discard.
    private bool PickPaymentDiscard(CardView card)
    {
        if (_discardPickFor is not { } sourceId || !_sources.Contains(sourceId) || card.Zone != Zone.Hand || card.OwnerId != View.ViewerId || _chosen is null || QuoteFor(_chosen) is not { } quote) return false;
        if (PaymentMethods(quote).FirstOrDefault(m => m.Id == sourceId) is not { } method || !DiscardChoices(method).Any(o => o.CardId == card.Id)) return false;
        ChoosePaymentDiscard(method, card.Id);
        return true;
    }

    private void ChoosePaymentDiscard(PaymentSource method, string cardId)
    {
        _paymentDiscards[method.Id] = cardId; _sources.Add(method.Id); _discardPickFor = null;
        var name = FindCard(cardId)?.Definition?.Name ?? "that card";
        SetNotice($"{FindCard(method.CardId)?.Definition?.Name ?? "The source"} discards {name} for {MethodGold(method)} Gold when you confirm.");
        _previewBowFlip = method.CardId; RefreshPaymentSelection();
    }

    // The engine's payment methods behind a click on this card (empty when the card is not a payment source for the open cost). Bowing a holding was once the only one; produce, reaction, destroy, discount and
    // reduce are clicked the same way (issue #971). A card in hand that has its own flow keeps that click.
    private PaymentSource[] ClickablePaymentMethods(CardView card) => _chosen is { } chosen && QuoteFor(chosen) is { } quote &&
        (quote.Kind == GoldCostKind.Variable || chosen.Type == "chooseOpponentPayment" || AmountFor(chosen, quote) > 0) && !(card.Zone == Zone.Hand && OwnFlowAction(card) is not null)
        ? PaymentMethods(quote).Where(m => m.CardId == card.Id && PaymentMethodUnderstood(m)).ToArray() : [];

    // Issue #1505: the steps a card's clicks walk through. A card with a payment Reaction (Seaside Bazaar, Luxurious Silk) offers the Reaction's Gold first, then the Reaction with its other
    // methods (bowing it), then each other method alone; any other card offers its methods one by one, as before. Two methods the engine marks as conflicting are never paired.
    private static List<PaymentSource[]> PaymentClickSteps(PaymentSource[] methods)
    {
        static bool Conflict(PaymentSource a, PaymentSource b) => a.ConflictingSourceIds?.Contains(b.Id) == true || b.ConflictingSourceIds?.Contains(a.Id) == true;
        var reactions = methods.Where(m => m.Kind == "reaction").ToArray();
        var others = methods.Where(m => m.Kind != "reaction").ToArray();
        var steps = reactions.Select(r => new[] { r }).ToList();
        foreach (var r in reactions) steps.AddRange(others.Where(o => !Conflict(r, o)).Select(o => new[] { r, o }));
        steps.AddRange(others.Select(o => new[] { o }));
        return steps;
    }

    // Each click moves the card to its next step, and the click after the last one clears it.
    private void CycleCardPayment(CardView card)
    {
        if (!DecisionCanSubmit) return;
        var methods = ClickablePaymentMethods(card);
        var steps = PaymentClickSteps(methods);
        var selected = methods.Where(m => _sources.Contains(m.Id)).Select(m => m.Id).ToHashSet();
        var current = selected.Count == 0 ? -1 : steps.FindIndex(s => selected.SetEquals(s.Select(m => m.Id)));
        foreach (var method in methods) { _sources.Remove(method.Id); _paymentDiscards.Remove(method.Id); }
        if (_discardPickFor is not null && methods.Any(m => m.Id == _discardPickFor)) _discardPickFor = null;
        var next = selected.Count > 0 && current < 0 ? null : current + 1 < steps.Count ? steps[current + 1] : null;
        foreach (var method in next ?? [])
        {
            _sources.Add(method.Id);
            if (method.Discards is not null)
            {
                _discardPickFor = method.Id;
                SetNotice($"Click a card in your hand for {card.Definition?.Name ?? "this card"} to discard: it produces Gold equal to that card's Focus Value.");
            }
        }
        _previewBowFlip = card.Id; RefreshPaymentSelection();
    }

    // The player chooses the holdings to bow, so a costed action opens with nothing pre-selected (the engine's suggestion stays one click away).
    private static bool PlayerPicksPayment(ActionOption option) => QuoteFor(option) is { } quote && (quote.Kind == GoldCostKind.Variable || quote.Cost > 0);

    // A cost the player chooses is exactly the Gold they contribute (within the engine's range).
    private void SyncPaymentAmount()
    {
        if (_chosen is not { Command: { } command } chosen || chosen.Type == "chooseOpponentPayment" || QuoteFor(chosen) is not { Kind: GoldCostKind.Variable } quote) return;
        var amount = Math.Clamp(PaidGold(quote), quote.MinAmount ?? 0, quote.MaxAmount ?? quote.MinAmount ?? 0);
        if (command.GoldAmount != amount) _chosen = chosen with { Command = command with { GoldAmount = amount } };
    }

    private void RefreshPaymentSelection()
    {
        SyncPaymentAmount();
        _previewBows = PreviewBowedCards();
        RenderBoard(); RenderInspector(); Highlight();
    }

    private void UpdateGoldMeter(int paid, int? cost) => _goldMeter.Present(paid, cost);

    private bool PaymentSelectionReady(int required, GoldQuote quote)
    {
        var methods = PaymentMethods(quote);
        // Coverage is presentation only; the server validates and commits the whole command.
        return _sources.All(id => methods.Any(m => m.Id == id && PaymentMethodUnderstood(m))) &&
            !methods.Where(m => _sources.Contains(m.Id)).Any(m => m.ConflictingSourceIds?.Any(_sources.Contains) == true || DiscardMissing(m)) &&
            methods.Where(m => _sources.Contains(m.Id)).Sum(MethodGold) >= required;
    }

    private void RenderPaymentMethods(int required, GoldQuote quote)
    {
        var methods = PaymentMethods(quote);
        _inspector.AddChild(Palette.Text("PAYMENT SOURCES", 18, Palette.Gold));
        foreach (var group in methods.GroupBy(m => m.CardId))
        {
            var card = FindCard(group.Key);
            var selected = group.Any(m => _sources.Contains(m.Id));
            var panel = new PanelContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            var style = SidebarSkin.Inset(); style.ModulateColor = selected ? new Color(1.12f, 1.06f, .94f) : Colors.White;
            panel.AddThemeStyleboxOverride("panel", style); _inspector.AddChild(panel);
            var row = new HBoxContainer(); row.AddThemeConstantOverride("separation", 10); panel.AddChild(row);
            if (card?.Definition is not null)
            {
                var face = new DecisionSourceFace(card, 112, context: "Payment source"); row.AddChild(face);
                face.Pressed += () => { var (_, content) = Dialog(card.Definition.Name, 720, 720); content.AddChild(CardPreview.Face(card, 510)); };
            }
            var body = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            body.AddThemeConstantOverride("separation", 6); row.AddChild(body);
            body.AddChild(Palette.Wrapped(card?.Definition?.Name ?? "Payment source", 18, Palette.Paper));
            foreach (var method in group)
            {
                var check = new CheckBox
                {
                    Text = PaymentMethodUnderstood(method) ? method.Label : "Additional payment choice unavailable",
                    ButtonPressed = _sources.Contains(method.Id),
                    Disabled = !DecisionCanSubmit || !PaymentMethodUnderstood(method),
                    CustomMinimumSize = new(0, 40),
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                    TooltipText = PaymentMethodUnderstood(method) ? method.Label : "Additional payment choice unavailable",
                    AccessibilityName = method.Label
                };
                check.SetMeta("payment_source_id", method.Id);
                check.AddThemeFontOverride("font", GD.Load<FontFile>("res://Art/Fonts/Caudex-Regular.ttf"));
                check.AddThemeFontSizeOverride("font_size", 16);
                check.Toggled += on =>
                {
                    if (!DecisionCanSubmit || !PaymentMethodUnderstood(method) || _chosen is null || QuoteFor(_chosen) != quote) return;
                    if (on) _sources.Add(method.Id); else { _sources.Remove(method.Id); _paymentDiscards.Remove(method.Id); }
                    _discardPickFor = on && method.Discards is not null ? method.Id : _discardPickFor == method.Id ? null : _discardPickFor;
                    _previewBowFlip = method.Kind == "bow" ? method.CardId : null; RefreshPaymentSelection();
                    _inspector.FindChildren("*", "CheckBox", true, false).OfType<CheckBox>()
                        .FirstOrDefault(c => c.GetMeta("payment_source_id", "").AsString() == method.Id)?.CallDeferred(Control.MethodName.GrabFocus);
                };
                check.MouseEntered += () => HoverPaymentCard(method.CardId); check.MouseExited += () => HoverPaymentCard(null);
                check.FocusEntered += () => HoverPaymentCard(method.CardId); check.FocusExited += () => HoverPaymentCard(null);
                body.AddChild(check);
                if (method.Discards is not null && _sources.Contains(method.Id)) RenderDiscardChoices(body, method);
            }
        }
        var picked = methods.Where(m => _sources.Contains(m.Id)).ToArray();
        var gold = picked.Where(m => m.Kind != "discount").Sum(MethodGold);
        var reduction = picked.Where(m => m.Kind == "discount").Sum(m => m.Produced);
        var receipt = new PanelContainer(); receipt.AddThemeStyleboxOverride("panel", SidebarSkin.Inset()); _inspector.AddChild(receipt);
        var lines = new VBoxContainer(); lines.AddThemeConstantOverride("separation", 6); receipt.AddChild(lines);
        lines.AddChild(Palette.Text("PAYMENT SUMMARY", 18, Palette.Gold));
        lines.AddChild(Palette.Wrapped($"Gold contributed   {gold}\nCost reduction   {reduction}\nAdjusted Gold cost   {Math.Max(0, required - reduction)}", 17));
        var ready = PaymentSelectionReady(required, quote);
        lines.AddChild(Palette.Wrapped(ready ? gold == Math.Max(0, required - reduction) ? "Exact payment" : "Cost covered · excess reviewed by the engine" :
            picked.Any(m => m.ConflictingSourceIds?.Any(_sources.Contains) == true) ? "Choose one of the conflicting methods" :
            picked.Any(DiscardMissing) ? "Choose the card to discard" : "Choose more payment sources", 16, ready ? Palette.Gold : Palette.Error));
        foreach (var method in picked.Where(m => m.Kind is "destroy" or "discount" or "produce" or "reaction" or "reduce"))
            lines.AddChild(Palette.Wrapped(method.Label, 15, Palette.PaperDim));
        lines.AddChild(Palette.Wrapped("Sources are committed only when you confirm.", 14, Palette.PaperDim));
    }

    // Issue #1505: the hand cards a Focus-Value source may discard, each with its Gold; the card can also be clicked in the hand.
    private void RenderDiscardChoices(VBoxContainer body, PaymentSource method)
    {
        var picked = PickedDiscard(method);
        body.AddChild(Palette.Wrapped(picked is null ? "Choose a card in your hand to discard (click it in your hand, or here):" : "Discarding:", 14, picked is null ? Palette.Error : Palette.PaperDim));
        foreach (var option in DiscardChoices(method))
        {
            var name = FindCard(option.CardId)?.Definition?.Name ?? "Hand card";
            var button = SidebarSkin.Button($"{(picked?.CardId == option.CardId ? "✓ " : "")}{name} · {option.Produced} Gold", () => { if (DecisionCanSubmit) ChoosePaymentDiscard(method, option.CardId); });
            button.SetMeta("payment_discard", option.CardId); button.Disabled = !DecisionCanSubmit;
            body.AddChild(button);
        }
    }
}
