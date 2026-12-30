using System.Text;

namespace L5R.Core;

/// <summary>One value of an online message (issue #1718): null, true, false, a whole number, text, bytes, a list or an object with named fields. Never changed after it is made, so messages can
/// share parts.</summary>
public abstract class WireNode
{
    /// <summary>The same on every computer; equal values have equal hashes. It finds mistakes and is no protection against anybody.</summary>
    public ulong Hash { get; protected init; }
    /// <summary>Roughly the bytes this takes written out in full, parts that are pointed at counted every time: what a small message may unfold to.</summary>
    public long Size { get; protected init; }
    /// <summary>How many lists and objects lie inside each other here.</summary>
    internal int Depth { get; private protected init; }
    /// <summary>Some text in it may name a card of the match ("card-0001").</summary>
    internal bool NamesCards { get; private protected init; }
    internal virtual bool Composite => false;

    private protected static ulong Mix(ulong hash, ulong value) { hash = (hash ^ value) * 0x9E3779B97F4A7C15; return hash ^ (hash >> 29); }
    private protected static ulong Of(string text) { var hash = 0xCBF29CE484222325; foreach (var c in text) hash = (hash ^ c) * 0x100000001B3; return Mix(hash, (ulong)text.Length); }

    /// <summary>A field of an object; null when there is none, or this is no object.</summary>
    public WireNode? this[string name] => this is WireObject o && Array.IndexOf(o.Names, name) is >= 0 and var at ? o.Values[at] : null;

    public static bool Same(WireNode? a, WireNode? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null || a.Hash != b.Hash) return false;
        switch (a, b)
        {
            case (WireText x, WireText y): return x.Text == y.Text;
            case (WireNumber x, WireNumber y): return x.Value == y.Value;
            case (WireBytes x, WireBytes y): return x.Value.AsSpan().SequenceEqual(y.Value);
            case (WireList x, WireList y): return SameValues(x.Items, y.Items);
            case (WireObject x, WireObject y): return (ReferenceEquals(x.Names, y.Names) || x.Names.AsSpan().SequenceEqual(y.Names)) && SameValues(x.Values, y.Values);
            default: return false;
        }
    }

    private static bool SameValues(WireNode[] a, WireNode[] b)
    {
        if (a.Length != b.Length) return false;
        for (var i = 0; i < a.Length; i++) if (!Same(a[i], b[i])) return false;
        return true;
    }

    /// <summary>The same value with every text that may name a card changed. Parts without one are shared, not copied.</summary>
    /// <param name="done">The objects changed already, when several messages of one position share parts.</param>
    public WireNode WithNames(Func<string, string> change, Dictionary<WireNode, WireNode>? done = null)
    {
        if (!NamesCards) return this;
        switch (this)
        {
            case WireText text: return new WireText(change(text.Text));
            case WireList list: return new WireList([.. list.Items.Select(i => i.WithNames(change, done))]);
            case WireObject o:
                if (done?.GetValueOrDefault(o) is { } ready) return ready;
                var changed = new WireObject(o.Names, [.. o.Values.Select(v => v.WithNames(change, done))]);
                if (done is not null) done[o] = changed;
                return changed;
            default: return this;
        }
    }
}

/// <summary>null, true or false.</summary>
public sealed class WireFixed : WireNode
{
    public static readonly WireFixed Null = new(1), True = new(2), False = new(3);
    private WireFixed(ulong kind) { Hash = Mix(5, kind); Size = 1; }
}

public sealed class WireNumber : WireNode
{
    private static readonly WireNumber[] Small = [.. Enumerable.Range(0, 1024).Select(n => new WireNumber(n))];
    public long Value { get; }
    private WireNumber(long value) { Value = value; Hash = Mix(13, (ulong)value); Size = 4; }
    public static WireNumber Of(long value) => value is >= 0 and < 1024 ? Small[value] : new(value);
}

public sealed class WireText : WireNode
{
    public string Text { get; }
    public WireText(string text)
    {
        Text = text; Hash = Mix(3, Of(text)); Size = text.Length + 2;
        NamesCards = text.Contains("card-", StringComparison.Ordinal) || text.Contains("created-", StringComparison.Ordinal) || text.Contains("deal-", StringComparison.Ordinal);
    }
}

public sealed class WireBytes : WireNode
{
    public byte[] Value { get; }
    public WireBytes(byte[] value)
    {
        Value = value; Size = value.Length + 2;
        var hash = 17UL; foreach (var part in value) hash = (hash ^ part) * 0x100000001B3;
        Hash = Mix(hash, (ulong)value.Length);
    }
}

public sealed class WireList : WireNode
{
    public static readonly WireList Empty = new([]);
    public WireNode[] Items { get; }
    internal override bool Composite => Items.Length > 0;
    public WireList(WireNode[] items)
    {
        Items = items;
        var hash = 7UL; var size = 2L; var names = false; var depth = 0;
        foreach (var item in items) { hash = Mix(hash, item.Hash); size += item.Size + 1; names |= item.NamesCards; depth = Math.Max(depth, item.Depth); }
        (Hash, Size, NamesCards, Depth) = (hash, size, names, depth + 1);
    }
}

public sealed class WireObject : WireNode
{
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<string[], object> NameHashes = [];
    public static readonly WireObject Empty = new([], []); // after the line above, which it needs
    public string[] Names { get; }
    public WireNode[] Values { get; }
    internal override bool Composite => Names.Length > 0;
    public WireObject(string[] names, WireNode[] values)
    {
        (Names, Values) = (names, values);
        var hash = (ulong)NameHashes.GetValue(names, static list => { var h = 11UL; foreach (var name in list) h = Mix(h, Of(name)); return h; }); var size = 2L; var cards = false; var depth = 0;
        for (var i = 0; i < names.Length; i++) { hash = Mix(hash, values[i].Hash); size += names[i].Length + 4 + values[i].Size; cards |= values[i].NamesCards; depth = Math.Max(depth, values[i].Depth); }
        (Hash, Size, NamesCards, Depth) = (hash, size, cards, depth + 1);
    }
}
