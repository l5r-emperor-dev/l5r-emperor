using L5R.Core;

namespace L5R.Client;

// Issue #1651 (Mendon): a Clan Personality whose Proclaim would gain no Honor (0 Personal Honor; Core's PurchaseQuote.ProclaimGainsNothing) is recruited with the Clan discount pre-selected,
// and his full-cost Proclaim option is not offered -- even for the turn's first Personality, whose default is otherwise the full cost with Proclaim. Only while the discount can be taken.
public partial class Main
{
    private static bool PointlessProclaim(ActionOption option) => option.Quote is { ClanDiscount: false, ProclaimEligible: true, ProclaimGainsNothing: true };

    /// <summary>The ways to pay for this recruit the review offers: every variant Core lists, less a Proclaim that gains nothing while a Clan discount variant is enabled.</summary>
    private ActionOption[] OfferedPurchaseVariants(ActionOption choice)
    {
        var variants = Actions.Where(a => a.Type == choice.Type && a.CardId == choice.CardId && a.Quote is not null).ToArray();
        return variants.Any(a => a.Enabled && a.Quote!.ClanDiscount) ? variants.Where(a => !PointlessProclaim(a)).ToArray() : variants;
    }

    /// <summary>A recruit opened on a hidden Proclaim variant opens on the first enabled one offered instead (the Clan discount).</summary>
    private ActionOption PreferredPurchase(ActionOption option)
    {
        if (option.Type is not ("purchase" or "recruitReserve") || !PointlessProclaim(option)) return option;
        return OfferedPurchaseVariants(option).FirstOrDefault(a => a.Enabled) ?? option;
    }
}
