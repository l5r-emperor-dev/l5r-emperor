using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace L5R.Core;

/// <summary>Issue #1718: turns the game's records into the values of an online message and back. No text is written in between. Names, left-out fields and required fields are the ones the
/// records already declare (System.Text.Json's description of a type), so one declaration serves messages, replays and the check of their shapes.
/// <para>Enums are their numbers and maps are lists of name, value, name, value.</para></summary>
public static class OnlineMapper
{
    // Only the descriptions of types are used from here; nothing is serialized with it.
    private static readonly JsonSerializerOptions Described = new(JsonSerializerDefaults.Web) { TypeInfoResolver = new DefaultJsonTypeInfoResolver(), RespectRequiredConstructorParameters = true };
    private static readonly ConcurrentDictionary<Type, Shape> Shapes = new();

    public static WireNode Write<T>(T value) => Write(value, typeof(T), null);
    /// <summary>The same, for several messages about one position: a card view written before is not written again.</summary>
    internal static WireNode Write<T>(T value, Dictionary<CardView, WireNode> written) => Write(value, typeof(T), written);
    public static T Read<T>(WireNode node, bool strict) => (T)Read(node, typeof(T), strict, 0)!;

    /// <summary>A card written out, for the list of written cards itself.</summary>
    internal static WireNode WriteNew(CardDefinition card) => Shapes.GetOrAdd(typeof(CardDefinition), Describe).Write(card, null);

    private static WireNode Write(object? value, Type type, Dictionary<CardView, WireNode>? cards)
    {
        switch (value)
        {
            case null: return WireFixed.Null;
            case WireNode ready: return ready;
            case string text: return new WireText(text);
            case bool flag: return flag ? WireFixed.True : WireFixed.False;
            case int number: return WireNumber.Of(number);
            case long number: return WireNumber.Of(number);
            case ulong number: return WireNumber.Of(unchecked((long)number));
            case Enum number: return WireNumber.Of(Convert.ToInt64(number, System.Globalization.CultureInfo.InvariantCulture));
            case byte[] bytes: return new WireBytes(bytes);
            case DateTimeOffset time: return WireNumber.Of(time.UtcTicks);
            case CardView view when cards is not null:
                if (!cards.TryGetValue(view, out var known)) cards[view] = known = Shapes.GetOrAdd(typeof(CardView), Describe).Write(view, cards);
                return known;
            case CardDefinition card when OnlineWords.WrittenCard(card) is { } written: return written;
        }
        var shape = Shapes.GetOrAdd(type == typeof(object) ? value.GetType() : Nullable.GetUnderlyingType(type) ?? type, Describe);
        if (shape.Item is { } item)
        {
            var items = new List<WireNode>((value as ICollection)?.Count ?? 4);
            if (shape.Key is not null) foreach (DictionaryEntry entry in (IDictionary)value) { items.Add(entry.Key is int number ? WireNumber.Of(number) : new WireText((string)entry.Key)); items.Add(Write(entry.Value, item, cards)); }
            else foreach (var one in (IEnumerable)value) items.Add(Write(one, item, cards));
            return items.Count == 0 ? WireList.Empty : new WireList([.. items]);
        }
        return shape.Write(value, cards);
    }

    private static object? Read(WireNode node, Type declared, bool strict, int depth)
    {
        if (depth > OnlineCodec.MaximumDepth) throw Bad(declared);
        var type = Nullable.GetUnderlyingType(declared) ?? declared;
        if (node == WireFixed.Null) return !type.IsValueType || type != declared ? null : throw Bad(declared);
        if (type == typeof(WireNode)) return node;
        if (type == typeof(string)) return node is WireText text ? text.Text : throw Bad(type);
        if (type == typeof(bool)) return node == WireFixed.True || (node == WireFixed.False ? false : throw Bad(type));
        if (type == typeof(byte[])) return node is WireBytes bytes ? bytes.Value : throw Bad(type);
        if (node is WireNumber number)
        {
            if (type == typeof(int)) return number.Value is >= int.MinValue and <= int.MaxValue ? (int)number.Value : throw Bad(type);
            if (type == typeof(long)) return number.Value;
            if (type == typeof(ulong)) return unchecked((ulong)number.Value);
            if (type.IsEnum) return Enum.ToObject(type, number.Value);
            if (type == typeof(DateTimeOffset)) return new DateTimeOffset(Math.Clamp(number.Value, 0, DateTimeOffset.MaxValue.UtcTicks), TimeSpan.Zero);
            throw Bad(type);
        }
        if (type.IsPrimitive || type.IsEnum || type == typeof(DateTimeOffset)) throw Bad(type);
        if (type == typeof(CardDefinition) && OnlineWords.KnownCard(node) is { } card) return card;
        var shape = Shapes.GetOrAdd(type, Describe);
        if (shape.Item is { } item)
        {
            if (node is not WireList list) throw Bad(type);
            if (shape.Key is { } keys)
            {
                var map = (IDictionary)Activator.CreateInstance(typeof(Dictionary<,>).MakeGenericType(keys, item))!;
                if (list.Items.Length % 2 != 0) throw Bad(type);
                for (var i = 0; i < list.Items.Length; i += 2)
                {
                    var key = Read(list.Items[i], keys, strict, depth + 1);
                    if (key is null || map.Contains(key)) throw Bad(type);
                    map.Add(key, Read(list.Items[i + 1], item, strict, depth + 1));
                }
                return map;
            }
            var array = Array.CreateInstance(item, list.Items.Length);
            for (var i = 0; i < list.Items.Length; i++) array.SetValue(Read(list.Items[i], item, strict, depth + 1), i);
            return type.IsArray ? array : type.IsAssignableFrom(array.GetType()) ? array : Activator.CreateInstance(type, array)!;
        }
        return shape.Read(node as WireObject ?? throw Bad(type), strict, depth);
    }

    private static InvalidDataException Bad(Type type) => new($"An online message does not hold a {type.Name} where one belongs.");

    private static Shape Describe(Type type)
    {
        var info = Described.GetTypeInfo(type);
        if (info.Kind == JsonTypeInfoKind.Dictionary) return info.KeyType == typeof(string) || info.KeyType == typeof(int) ? new(type, info.ElementType, info.KeyType, null) : throw new NotSupportedException($"{type} cannot be sent: its keys are neither text nor whole numbers.");
        if (info.Kind == JsonTypeInfoKind.Enumerable) return new(type, info.ElementType, null, null);
        if (info.Kind == JsonTypeInfoKind.Object) return new(type, null, null, info);
        throw new NotSupportedException($"{type} cannot be sent in an online message. Add it to OnlineMapper.");
    }

    private sealed class Shape
    {
        private readonly Type _type;
        private readonly JsonPropertyInfo[] _fields = [];
        private readonly string[] _names = [];
        private readonly bool _optional; // some field is left out at times
        private readonly ConcurrentDictionary<string, string[]> _shorter = new(StringComparer.Ordinal);
        private readonly ConstructorInfo? _make;
        private readonly object?[] _defaults = [];
        private readonly Type[] _parameters = [];
        private readonly ConcurrentDictionary<string[], int[]> _order = new(ReferenceEqualityComparer.Instance);

        public Type? Item { get; }
        public Type? Key { get; }

        public Shape(Type type, Type? item, Type? key, JsonTypeInfo? info)
        {
            (_type, Item, Key) = (type, item, key);
            if (info is null) return;
            _fields = [.. info.Properties.Where(p => p.Get is not null)];
            _names = [.. _fields.Select(f => f.Name)];
            _optional = _fields.Any(f => f.ShouldSerialize is not null);
            _make = info.ConstructorAttributeProvider as ConstructorInfo ?? type.GetConstructors().FirstOrDefault(c => c.GetParameters().Length == 0) ?? type.GetConstructors().FirstOrDefault();
            var parameters = _make?.GetParameters() ?? [];
            _parameters = [.. parameters.Select(p => p.ParameterType)];
            _defaults = [.. parameters.Select(p => p.HasDefaultValue && p.DefaultValue is not null ? p.ParameterType.IsEnum ? Enum.ToObject(p.ParameterType, p.DefaultValue) : p.DefaultValue
                : p.ParameterType.IsValueType && Nullable.GetUnderlyingType(p.ParameterType) is null ? Activator.CreateInstance(p.ParameterType) : null)];
        }

        public WireNode Write(object value, Dictionary<CardView, WireNode>? cards)
        {
            var values = new WireNode[_fields.Length];
            if (!_optional) { for (var i = 0; i < _fields.Length; i++) values[i] = OnlineMapper.Write(_fields[i].Get!(value), _fields[i].PropertyType, cards); return _names.Length == 0 ? WireObject.Empty : new WireObject(_names, values); }
            var kept = new List<int>();
            for (var i = 0; i < _fields.Length; i++)
            {
                var one = _fields[i].Get!(value);
                if (_fields[i].ShouldSerialize?.Invoke(value, one) == false) continue;
                values[kept.Count] = OnlineMapper.Write(one, _fields[i].PropertyType, cards); kept.Add(i);
            }
            if (kept.Count == _fields.Length) return new WireObject(_names, values);
            return kept.Count == 0 ? WireObject.Empty : new WireObject(_shorter.GetOrAdd(string.Join(',', kept), _ => [.. kept.Select(i => _names[i])]), values[..kept.Count]);
        }

        public object Read(WireObject from, bool strict, int depth)
        {
            if (_make is null) throw Bad(_type);
            var known = _order.Count < 256 ? _order.GetOrAdd(from.Names, names => [.. names.Select(n => Array.IndexOf(_names, n))]) : [.. from.Names.Select(n => Array.IndexOf(_names, n))];
            var arguments = (object?[])_defaults.Clone(); List<(JsonPropertyInfo, object?)>? later = null; var given = new bool[_fields.Length];
            for (var i = 0; i < known.Length; i++)
            {
                if (known[i] < 0) { if (strict) throw new InvalidDataException($"An online message has a field that {_type.Name} does not: {from.Names[i]}."); continue; }
                var field = _fields[known[i]]; given[known[i]] = true;
                if (field.AssociatedParameter is { } parameter) arguments[parameter.Position] = OnlineMapper.Read(from.Values[i], _parameters[parameter.Position], strict, depth + 1);
                else if (field.Set is not null) (later ??= []).Add((field, OnlineMapper.Read(from.Values[i], field.PropertyType, strict, depth + 1)));
            }
            if (strict) for (var i = 0; i < _fields.Length; i++) if (!given[i] && _fields[i].IsRequired) throw new InvalidDataException($"An online message lacks {_type.Name}.{_names[i]}.");
            var made = _make.Invoke(BindingFlags.DoNotWrapExceptions, null, arguments, null);
            if (later is not null) foreach (var (field, value) in later) field.Set!(made, value);
            return made;
        }
    }
}
