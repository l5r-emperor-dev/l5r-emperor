using System.Collections;
using System.Reflection;

namespace L5R.AI;

public sealed partial class BotContext
{
    private static readonly FieldInfo[] ForkedFields = typeof(BotContext).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

    /// <summary>Issue #1847: a copy of this memory for one decision. The decision writes only to the copy, so one that is never played leaves nothing behind, and it is stopped on its own
    /// (<see cref="Abandoned"/>). Every collection is copied; what they hold is never changed in place, except the sets of seen card ids, which are copied too.</summary>
    public BotContext Fork()
    {
        var fork = (BotContext)MemberwiseClone();
        foreach (var field in ForkedFields)
            if (field.GetValue(this) is { } held && (held is ICollection || held is HashSet<string>))
                field.SetValue(fork, held switch
                {
                    Dictionary<string, HashSet<string>> sets => sets.ToDictionary(s => s.Key, s => new HashSet<string>(s.Value, s.Value.Comparer), sets.Comparer),
                    Array array => array.Clone(),
                    _ => Activator.CreateInstance(held.GetType(), held)
                });
        return fork;
    }

    /// <summary>Drops what is kept for one version of the match: the turn plan and the Read's answers. Needed when a decision is played at another version than the one it was made at.</summary>
    public void ForgetPosition()
    {
        ForgetPlan(); ReadAnswersCache = null; ReadDefencePlan = null; ReadFightPlan = null; ReadGuardPlan = null; ReadForkPlan = null; ReadPurchasePlan = null;
    }
}
