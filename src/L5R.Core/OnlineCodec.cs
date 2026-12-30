using System.Buffers.Binary;
using System.Text;

namespace L5R.Core;

// Issue #1718: the compact form of every online message, every saved match on the server and every replay. It carries any message the mapper (OnlineMapper) can write, so a new kind of
// message or field is compact without code of its own. Three things make it small: names and common texts are numbers (OnlineWords), a card's printed definition is its place in the catalogue, and everything the
// other end already holds, from the last message of the same kind or from this one, is pointed at instead of sent again.
//
// It runs inside the sealed connection and encrypts nothing itself. It is given each player's own message after hidden information has been taken out, and it remembers only what that
// connection was sent, so what it points at is never something the player has not seen. General compression is not used: its sizes follow the content too closely. Sizes are rounded up
// (Padded), so most moves look the same length from outside.

internal sealed class WireNodeEquality : IEqualityComparer<WireNode>
{
    public static readonly WireNodeEquality Instance = new();
    public bool Equals(WireNode? a, WireNode? b) => WireNode.Same(a, b);
    public int GetHashCode(WireNode node) => (int)node.Hash;
}

/// <summary>What both ends of one direction of one connection remember. Each end changes it in exactly the same way for every message, so a number means the same to both.</summary>
internal sealed class WireMemory
{
    /// <summary>The last message of each kind (its "type").</summary>
    public List<(string Kind, WireNode Message, WireNode[] Parts)> Kinds { get; } = [];
    /// <summary>The field names of the objects seen so far, and the last whole object that had them (null while the first one is still being sent).</summary>
    public List<(string[] Names, WireObject? Last)> Shapes { get; } = [];
    private readonly Dictionary<string[], int> _shapes = new(NamesEquality.Instance);
    public int ShapeOf(string[] names) => _shapes.GetValueOrDefault(names, -1);
    public int AddShape(string[] names) { _shapes.Add(names, Shapes.Count); Shapes.Add((names, null)); return Shapes.Count - 1; }

    private sealed class NamesEquality : IEqualityComparer<string[]>
    {
        public static readonly NamesEquality Instance = new();
        public bool Equals(string[]? a, string[]? b) => ReferenceEquals(a, b) || a.AsSpan().SequenceEqual(b);
        public int GetHashCode(string[] names) => HashCode.Combine(names.Length, names[0], names[^1]);
    }

    /// <summary>Every list and object in a message once, in the order they stand.</summary>
    public static WireNode[] PartsOf(WireNode message)
    {
        var parts = new List<WireNode>(); var seen = new HashSet<WireNode>(WireNodeEquality.Instance);
        void Visit(WireNode node)
        {
            if (!node.Composite || !seen.Add(node)) return;
            parts.Add(node);
            foreach (var child in node is WireList list ? list.Items : ((WireObject)node).Values) Visit(child);
        }
        Visit(message);
        return [.. parts];
    }

    public void Remember(string kind, WireNode message)
    {
        var at = Kinds.FindIndex(k => k.Kind == kind);
        if (at < 0) Kinds.Add((kind, message, PartsOf(message))); else Kinds[at] = (kind, message, PartsOf(message));
    }
}

public static class OnlineCodec
{
    internal const int MaximumDepth = 64, MaximumShapes = 4096, MaximumKinds = 32;
    // The first byte of a value. From Small on, the byte is itself a small number; from Word on, one of the first words.
    internal const byte Null = 0, False = 1, True = 2, Number = 3, Bytes = 4, Text = 5, WordText = 6, Hex = 7, EmptyList = 9, EmptyObject = 10,
        AsBefore = 11, Part = 12, ChangedHere = 13, ChangedPart = 14, ChangedShape = 15, NewShape = 16, List = 17, Card = 18, Small = 64, Word = 128;

    /// <summary>One value on its own, for a file, a row in storage or an answer over HTTP: nothing before it is pointed at, and no list that a later build may not have is used.</summary>
    /// <param name="words">How many words the reader knows; all of them for something this build or a later one reads.</param>
    public static byte[] Pack(WireNode value, int words = int.MaxValue) => new OnlineEncoder(words).Encode(value, pad: false);
    public static byte[] Pack<T>(T value, int words = int.MaxValue) => Pack(OnlineMapper.Write(value), words);
    public static WireNode Unpack(byte[] bytes, int maximumSize = 64 << 20) => new OnlineDecoder(maximumSize).Decode(bytes);
    public static T Unpack<T>(byte[] bytes, bool strict = true, int maximumSize = 64 << 20) => OnlineMapper.Read<T>(Unpack(bytes, maximumSize), strict);

    /// <summary>Sizes are rounded up so that they say little about the content: to 64 bytes for small messages, to 256 for larger ones.</summary>
    public static int Padded(int length) { var step = length <= 2048 ? 64 : 256; return (length + step - 1) / step * step; }
}

/// <summary>Writes one direction of a connection. Messages must be sent in the order they were written, all of them; after an exception the connection must be closed.</summary>
public sealed class OnlineEncoder(int words)
{
    private readonly WireMemory _memory = new();
    private MemoryStream _out = new();
    private Dictionary<WireNode, int> _parts = [];
    private WireNode[] _before = [];
    private Dictionary<string, int> _named = [];
    private List<WireNode> _written = [];

    private int _words = Math.Clamp(words, 0, OnlineWords.Count);
    /// <summary>How many of the words the other end knows.</summary>
    public int Words { get => _words; set => _words = Math.Clamp(value, 0, OnlineWords.Count); }
    /// <summary>Both ends have the same cards and abilities (<see cref="OnlineWords.CatalogueId"/>), so those may be sent as numbers too.</summary>
    public bool SameCatalogue { get; set; }
    /// <summary>For the traffic check: told of every piece of text that had to be spelled out.</summary>
    internal Action<string>? Spelled { get; set; }

    public byte[] Encode(WireNode message, bool pad = true)
    {
        var kind = message is WireObject o && o["type"] is WireText type ? type.Text : "";
        _out = new(); _written = [];
        Byte((byte)(SameCatalogue ? 1 : 0));
        var at = _memory.Kinds.FindIndex(k => k.Kind == kind);
        Varint(at < 0 ? _memory.Kinds.Count : at);
        _before = at < 0 ? [] : _memory.Kinds[at].Parts;
        _parts = new(_before.Length, WireNodeEquality.Instance); _named = new(StringComparer.Ordinal);
        for (var i = 0; i < _before.Length; i++) { _parts.TryAdd(_before[i], i); if (NameOf(_before[i]) is { } name) _named.TryAdd(name, i); }
        Value(message, at < 0 ? null : _memory.Kinds[at].Message);
        Span<byte> check = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(check, (uint)message.Hash);
        _out.Write(check);
        _memory.Remember(kind, message);
        var bytes = _out.ToArray();
        if (pad) Array.Resize(ref bytes, OnlineCodec.Padded(bytes.Length));
        return bytes;
    }

    /// <summary>What an object is about, to find its earlier form when it has moved: a card's id, or an action's kind and card.</summary>
    private static string? NameOf(WireNode node) => node is not WireObject o ? null
        : o["id"] is WireText id ? "#" + id.Text + "/" + o.Names.Length
        : o["type"] is WireText type ? type.Text + "/" + (o["cardId"] as WireText)?.Text + "/" + ((o["command"] as WireObject)?["abilityId"] as WireText)?.Text + "/" + (o["label"] as WireText)?.Text
        : null;

    private void Value(WireNode node, WireNode? before)
    {
        switch (node)
        {
            case WireFixed fixedValue: Byte(fixedValue == WireFixed.Null ? OnlineCodec.Null : fixedValue == WireFixed.True ? OnlineCodec.True : OnlineCodec.False); return;
            case WireNumber { Value: >= 0 and < 64 and var small }: Byte((byte)(OnlineCodec.Small + small)); return;
            case WireNumber { Value: var number }: Byte(OnlineCodec.Number); Varint((ulong)((number << 1) ^ (number >> 63))); return;
            case WireText text: Text(text.Text); return;
            case WireBytes data: Byte(OnlineCodec.Bytes); Bytes(data.Value); return;
        }
        if (!node.Composite) { Byte(node is WireList ? OnlineCodec.EmptyList : OnlineCodec.EmptyObject); return; }
        if (WireNode.Same(node, before)) { Byte(OnlineCodec.AsBefore); return; }
        if (_parts.TryGetValue(node, out var part)) { Byte(OnlineCodec.Part); Varint(part); return; }
        if (node is WireObject o) Object(o, before); else Items((WireList)node, before as WireList);
        _parts.TryAdd(node, _before.Length + _written.Count); _written.Add(node);
    }

    private void Object(WireObject o, WireNode? before)
    {
        if (SameCatalogue && OnlineWords.CardAt(o) is { } card) { Byte(OnlineCodec.Card); Varint(card); return; }
        var shape = _memory.ShapeOf(o.Names);
        if (shape < 0)
        {
            if (_memory.Shapes.Count >= OnlineCodec.MaximumShapes) throw new InvalidDataException("Too many kinds of object.");
            Byte(OnlineCodec.NewShape); Varint(o.Names.Length);
            foreach (var name in o.Names) Text(name);
            shape = _memory.AddShape(o.Names);
            var was = before as WireObject;
            for (var i = 0; i < o.Names.Length; i++) Value(o.Values[i], was?[o.Names[i]]);
            _memory.Shapes[shape] = (o.Names, o);
            return;
        }
        // The cheapest of three starting points: what stood here, the same card or action elsewhere, or the last object of this kind.
        var last = _memory.Shapes[shape].Last;
        var (from, tag, number, cost) = (last, OnlineCodec.ChangedShape, shape, last is null ? long.MaxValue : Difference(o, last) + 1);
        if (before is WireObject here && here.Names.AsSpan().SequenceEqual(o.Names) && Difference(o, here) is var a && a <= cost) (from, tag, number, cost) = (here, OnlineCodec.ChangedHere, -1, a);
        if (NameOf(o) is { } named && _named.TryGetValue(named, out var index) && _before[index] is WireObject moved && moved.Names.AsSpan().SequenceEqual(o.Names) && Difference(o, moved) + 2 < cost)
            (from, tag, number) = (moved, OnlineCodec.ChangedPart, index);
        // An object inside the first one of its own kind: nothing to start from, so every field is sent against none.
        from ??= new WireObject(o.Names, [.. o.Names.Select(_ => WireFixed.Null)]);
        Byte(tag);
        if (number >= 0) Varint(number);
        var at = -1;
        for (var i = 0; i < o.Values.Length; i++)
        {
            if (WireNode.Same(o.Values[i], from.Values[i])) continue;
            Varint(i - at); at = i;
            Value(o.Values[i], from.Values[i]);
        }
        Varint(0);
        _memory.Shapes[shape] = (o.Names, o);
    }

    private static long Difference(WireObject a, WireObject b)
    {
        var cost = 0L;
        for (var i = 0; i < a.Values.Length; i++) if (!WireNode.Same(a.Values[i], b.Values[i])) cost += 2 + (a.Values[i].Composite ? Math.Min(a.Values[i].Size / 8, 200) : Math.Min(a.Values[i].Size / 4, 20));
        return cost;
    }

    /// <summary>Runs taken from the list that stood here, with new items between them.</summary>
    private void Items(WireList list, WireList? before)
    {
        Byte(OnlineCodec.List); Varint(list.Items.Length);
        var old = before?.Items ?? [];
        Dictionary<WireNode, int>? places = null;
        if (old.Length > 0) { places = new(old.Length, WireNodeEquality.Instance); for (var i = 0; i < old.Length; i++) places.TryAdd(old[i], i); }
        int Run(int at, out int from)
        {
            from = 0;
            if (places is null) return 0;
            int Length(int start) { var n = 0; while (at + n < list.Items.Length && start + n < old.Length && WireNode.Same(list.Items[at + n], old[start + n])) n++; return n; }
            var same = at < old.Length ? Length(at) : 0;
            if (same > 0) from = at;
            if (places.TryGetValue(list.Items[at], out var place) && Length(place) is var other && other > same) (from, same) = (place, other);
            return same >= 2 || same == 1 && list.Items[at].Composite ? same : 0;
        }
        for (var i = 0; i < list.Items.Length;)
        {
            if (Run(i, out var from) is > 0 and var run) { Varint(run * 2 + 1); Varint(from); i += run; continue; }
            var fresh = 1;
            while (i + fresh < list.Items.Length && Run(i + fresh, out _) == 0) fresh++;
            Varint(fresh * 2);
            for (var end = i + fresh; i < end; i++) Value(list.Items[i], i < old.Length ? old[i] : null);
        }
    }

    private void Text(string text)
    {
        if (OnlineWords.Whole(text, _words, SameCatalogue) is { } word)
        {
            if (word < 128) Byte((byte)(OnlineCodec.Word + word)); else { Byte(OnlineCodec.WordText); Varint(word); }
            return;
        }
        if (text.Length >= 8 && text.Length % 2 == 0 && text.All(char.IsAsciiHexDigitLower)) { Byte(OnlineCodec.Hex); Bytes(Convert.FromHexString(text)); return; }
        Byte(OnlineCodec.Text);
        var literal = new StringBuilder();
        void Spell()
        {
            if (literal.Length == 0) return;
            var bytes = Encoding.UTF8.GetBytes(literal.ToString());
            Varint((ulong)bytes.Length * 4 + 2); _out.Write(bytes); Spelled?.Invoke(literal.ToString()); literal.Clear();
        }
        for (var i = 0; i < text.Length;)
        {
            if (char.IsAsciiDigit(text[i]))
            {
                var end = i; while (end < text.Length && end - i < 9 && char.IsAsciiDigit(text[end])) end++;
                var number = int.Parse(text.AsSpan(i, end - i), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture);
                var zeros = end - i - number.ToString(System.Globalization.CultureInfo.InvariantCulture).Length;
                if (zeros < 8) { Spell(); Varint(((ulong)number * 8 + (ulong)zeros) * 4 + 3); i = end; continue; }
            }
            if (OnlineWords.Longest(text, i, _words, SameCatalogue) is ({ } found, var length)) { Spell(); Varint((ulong)found * 4 + 1); i += length; continue; }
            literal.Append(text[i++]);
        }
        Spell();
        Varint(0);
    }

    private void Byte(byte value) => _out.WriteByte(value);
    private void Bytes(byte[] value) { Varint(value.Length); _out.Write(value); }
    private void Varint(int value) => Varint((ulong)value);
    private void Varint(ulong value) { while (value >= 128) { _out.WriteByte((byte)(value | 128)); value >>= 7; } _out.WriteByte((byte)value); }
}

/// <summary>Reads what an <see cref="OnlineEncoder"/> at the other end wrote. Anything it cannot read is an <see cref="InvalidDataException"/>, after which the connection must be closed.</summary>
/// <param name="maximumSize">The longest message this end will unfold: a few bytes can point at a large part many times.</param>
public sealed class OnlineDecoder(int maximumSize)
{
    private readonly WireMemory _memory = new();
    private byte[] _in = [];
    private int _at, _depth;
    private List<WireNode> _parts = [];

    /// <summary>The other end has told us, by using it, that it has the same cards and abilities.</summary>
    public bool SameCatalogue { get; private set; }

    public WireNode Decode(byte[] bytes)
    {
        try
        {
            (_in, _at, _depth) = (bytes, 0, 0);
            var flags = Byte();
            if (flags > 1) throw Bad("flags");
            SameCatalogue = flags == 1;
            var kind = Varint();
            if (kind > _memory.Kinds.Count || kind >= OnlineCodec.MaximumKinds) throw Bad("kind");
            var known = kind < _memory.Kinds.Count;
            _parts = known ? [.. _memory.Kinds[kind].Parts] : [];
            var message = Value(known ? _memory.Kinds[kind].Message : null);
            if (_in.Length - _at < 4 || BinaryPrimitives.ReadUInt32LittleEndian(_in.AsSpan(_at)) != (uint)message.Hash) throw Bad("check");
            if (_in.AsSpan(_at + 4).ContainsAnyExcept((byte)0)) throw Bad("end");
            var name = message is WireObject o && o["type"] is WireText type ? type.Text : "";
            if (known ? _memory.Kinds[kind].Kind != name : _memory.Kinds.Exists(k => k.Kind == name)) throw Bad("kind");
            _memory.Remember(name, message);
            return message;
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or OverflowException or FormatException or DecoderFallbackException or InvalidOperationException) { throw new InvalidDataException("An online message could not be read.", e); }
    }

    private static InvalidDataException Bad(string what) => new($"An online message could not be read ({what}).");

    private WireNode Value(WireNode? before)
    {
        if (++_depth > OnlineCodec.MaximumDepth) throw Bad("depth");
        var tag = Byte();
        WireNode node;
        switch (tag)
        {
            case OnlineCodec.Null: node = WireFixed.Null; break;
            case OnlineCodec.False: node = WireFixed.False; break;
            case OnlineCodec.True: node = WireFixed.True; break;
            case OnlineCodec.Number: var zigzag = Long(); node = WireNumber.Of((long)(zigzag >> 1) ^ -(long)(zigzag & 1)); break;
            case OnlineCodec.Bytes: node = new WireBytes(Bytes()); break;
            case OnlineCodec.EmptyList: node = WireList.Empty; break;
            case OnlineCodec.EmptyObject: node = WireObject.Empty; break;
            case OnlineCodec.AsBefore: node = before is { Composite: true } ? before : throw Bad("nothing before"); break;
            case OnlineCodec.Part: node = _parts[Varint()]; break;
            case OnlineCodec.ChangedHere or OnlineCodec.ChangedPart or OnlineCodec.ChangedShape or OnlineCodec.NewShape: _parts.Add(node = Object(tag, before)); break;
            case OnlineCodec.Card: _parts.Add(node = SameCatalogue ? OnlineWords.CardNumber(Varint()) : throw Bad("card")); break;
            case OnlineCodec.List: _parts.Add(node = Items(before as WireList)); break;
            default: node = tag is >= OnlineCodec.Small and < OnlineCodec.Word ? WireNumber.Of(tag - OnlineCodec.Small) : new WireText(Text(tag)); break;
        }
        if (node.Size > maximumSize || node.Depth > OnlineCodec.MaximumDepth) throw Bad("size"); // the depth of what is pointed at counts too, or each message could lie around the last
        _depth--;
        return node;
    }

    private WireObject Object(byte tag, WireNode? before)
    {
        if (tag == OnlineCodec.NewShape)
        {
            var count = Varint();
            if (count is 0 or > 1024 || _memory.Shapes.Count >= OnlineCodec.MaximumShapes) throw Bad("shape");
            var names = new string[count];
            for (var i = 0; i < count; i++) names[i] = Text(Byte());
            if (names.Distinct(StringComparer.Ordinal).Count() != count) throw Bad("names");
            if (_memory.ShapeOf(names) >= 0) throw Bad("names");
            var shape = _memory.AddShape(names);
            var values = new WireNode[count]; var was = before as WireObject;
            for (var i = 0; i < count; i++) values[i] = Value(was?[names[i]]);
            var made = new WireObject(names, values);
            _memory.Shapes[shape] = (names, made);
            return made;
        }
        var number = tag == OnlineCodec.ChangedShape ? Varint() : -1;
        var from = tag == OnlineCodec.ChangedShape ? _memory.Shapes[number].Last ?? new WireObject(_memory.Shapes[number].Names, [.. _memory.Shapes[number].Names.Select(_ => WireFixed.Null)])
            : (tag == OnlineCodec.ChangedPart ? _parts[Varint()] : before) as WireObject;
        if (from is null) throw Bad("nothing to change");
        var changed = (WireNode[])from.Values.Clone();
        for (int at = -1, step; (step = Varint()) != 0;) { at = checked(at + step); changed[at] = Value(from.Values[at]); }
        var result = new WireObject(from.Names, changed);
        if (number < 0) number = _memory.ShapeOf(from.Names);
        if (number >= 0) _memory.Shapes[number] = (from.Names, result);
        return result;
    }

    private WireList Items(WireList? before)
    {
        var count = Varint(); var old = before?.Items ?? [];
        if (count == 0 || count > maximumSize) throw Bad("list");
        var items = new List<WireNode>(Math.Min(count, 1024)); var size = 0L;
        while (items.Count < count)
        {
            var step = Varint(); var length = step >> 1;
            if (length == 0 || length > count - items.Count) throw Bad("list");
            if ((step & 1) == 1)
            {
                var from = Varint();
                if (from > old.Length - length) throw Bad("list");
                for (var i = 0; i < length; i++) { items.Add(old[from + i]); size += old[from + i].Size; }
            }
            else for (var i = 0; i < length; i++) { var item = Value(items.Count < old.Length ? old[items.Count] : null); items.Add(item); size += item.Size; }
            if (size > maximumSize) throw Bad("size");
        }
        return new([.. items]);
    }

    private static readonly UTF8Encoding Strict = new(false, true);
    private string Text(byte tag)
    {
        if (tag >= OnlineCodec.Word) return OnlineWords.At(tag - OnlineCodec.Word, SameCatalogue);
        switch (tag)
        {
            case OnlineCodec.WordText: return OnlineWords.At(Varint(), SameCatalogue);
            case OnlineCodec.Hex: return Convert.ToHexStringLower(Bytes());
            case OnlineCodec.Text:
                var text = new StringBuilder();
                for (ulong piece; (piece = Long()) != 0;)
                {
                    var value = piece >> 2;
                    switch (piece & 3)
                    {
                        case 1: text.Append(OnlineWords.At(checked((int)value), SameCatalogue)); break;
                        case 2: text.Append(Strict.GetString(Take(checked((int)value)))); break;
                        case 3: text.Append('0', (int)(value & 7)).Append(value >> 3); break;
                        default: throw Bad("text");
                    }
                    if (text.Length > maximumSize) throw Bad("size");
                }
                return text.ToString();
            default: throw Bad("tag");
        }
    }

    private byte Byte() => _in[_at++];
    private ReadOnlySpan<byte> Take(int length) { var span = _in.AsSpan(_at, length); _at += length; return span; }
    private byte[] Bytes() => Take(Varint()).ToArray();
    private int Varint() => checked((int)Long());
    private ulong Long()
    {
        var value = 0UL;
        for (var shift = 0; ; shift += 7)
        {
            var part = Byte();
            if (shift == 63 && part > 1) throw Bad("number");
            value |= (ulong)(part & 127) << shift;
            if (part < 128) return value;
        }
    }
}
