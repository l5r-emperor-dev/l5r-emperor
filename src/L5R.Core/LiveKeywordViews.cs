namespace L5R.Core;

// Issue #1364: Keyword() answers some keywords live, from rules no stored grant records (keyword rules, static rules, attached Items, Celestials, Unmei's mirror,
// Ochiai's Bravery, Tamahime's Tactician). Without this the client cannot mark them. Each source names a short, fixed set of keywords, so only those are asked.
public sealed partial class MatchEngine
{
    // Keywords the non-catalogue live sources can give: StaticKeywordGranted (Courtier, Magistrate), PromoItemsKeywordGranted (Imperial, Magistrate, Maho),
    // PromoEmperorNaval, WlItemsMiscKeywordGranted and WlPersTornGrantsKeyword (Elite), PromoGrantsKeyword (Tactician), OchiaiGrantsDuelist (Duelist).
    private static readonly string[] LiveSourceKeywords = ["Courtier", "Magistrate", "Imperial", "Maho", "Naval", "Elite", "Tactician", "Duelist"];

    // The candidates every card shares; rebuilt only when the keyword rule catalogue changes (a test registering fixture rules).
    private sealed record LiveCandidateCache(IReadOnlyList<KeywordRule> Rules, string[] Keywords);
    private static LiveCandidateCache? _liveCandidates;
    private static string[] LiveCandidates()
    {
        var rules = KeywordRuleCatalog.All;
        if (Volatile.Read(ref _liveCandidates) is { } cached && ReferenceEquals(cached.Rules, rules)) return cached.Keywords;
        var set = new HashSet<string>(LiveSourceKeywords, StringComparer.Ordinal);
        set.UnionWith(UnmeiMirroredKeywords);
        set.UnionWith(ElementKeywordList);
        foreach (var rule in rules)
            if (rule.Effect == KeywordRuleEffect.Grant) set.UnionWith(rule.Keywords);
        var keywords = set.Order(StringComparer.Ordinal).ToArray();
        Volatile.Write(ref _liveCandidates, new LiveCandidateCache(rules, keywords));
        return keywords;
    }

    private string[]? LiveKeywordsView(CardInstance card, CardDefinition def)
    {
        // Personalities and Followers are the cards a keyword grant is ever asked of in play; Maho on a Spell (the Onyx Mantle) is the one exception, named below.
        if (!card.FaceUp || !InPlay(card)) return null;
        List<string>? live = null;
        void Ask(string keyword)
        {
            if (PrintedKeyword(card, keyword) || HasGrantedKeyword(card, keyword) || !Keyword(card, keyword)) return;
            if (live?.Contains(keyword) != true) (live ??= []).Add(keyword);
        }
        if (def.Type == CardType.Spell) { Ask("Maho"); return live?.ToArray(); }
        if (def.Type is not (CardType.Personality or CardType.Follower)) return null;
        foreach (var keyword in LiveCandidates()) Ask(keyword);
        foreach (var clan in ClanAlignments(card).Concat(ControllerClans(card.OwnerId)).Append("Imperial")) Ask(clan + " Clan");
        return live?.Order(StringComparer.Ordinal).ToArray();
    }
}
