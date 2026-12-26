// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Numerics;
using System.Xml.Schema;
using System.Xml.XPath;

namespace Xsl3.Xdm
{
    /// <summary>
    /// A function item (XPath 3.1 §2.8.1): a map, an array, or a function proper. Like atomic values, function
    /// items are <see cref="XPathItem"/>s so that they travel through the engine's boxed <c>item*</c> values
    /// (docs/plan/p3-xslt30.md, decision 1). They have no string value (FOTY0014) and no typed value (FOTY0013).
    /// </summary>
    internal abstract class FunctionItem : XPathItem
    {
        public abstract int Arity { get; }

        /// <summary>The function's name, or null for an anonymous function (an inline function, a map, …).</summary>
        public virtual QName? Name => null;

        /// <summary>The declared parameter types (item()* where undeclared).</summary>
        public abstract SequenceTypeTest ParameterType(int index);

        public abstract SequenceTypeTest ReturnType { get; }

        /// <summary>A short description for error messages.</summary>
        public abstract string Describe();

        public sealed override bool IsNode => false;
        public override XmlSchemaType? XmlType => null;
        public override string Value => throw new XdmException("FOTY0014", $"{Describe()} has no string value");
        public override object TypedValue => throw new XdmException("FOTY0013", $"{Describe()} can't be atomized");
        public override Type ValueType => typeof(FunctionItem);
        public override bool ValueAsBoolean => throw new XdmException("FORG0006", $"{Describe()} has no effective boolean value");
        public override DateTime ValueAsDateTime => throw new InvalidCastException();
        public override double ValueAsDouble => throw new InvalidCastException();
        public override int ValueAsInt => throw new InvalidCastException();
        public override long ValueAsLong => throw new InvalidCastException();
        public override object ValueAs(Type returnType, System.Xml.IXmlNamespaceResolver? nsResolver) =>
            returnType.IsInstanceOfType(this) ? this : throw new InvalidCastException($"Cannot convert {Describe()} to {returnType}");
        public override string ToString() => Describe();
    }

    /// <summary>
    /// A map key under op:same-key (XPath 3.1 §17.1.1): numbers by mathematical value (NaN equal to NaN),
    /// strings, URIs and untyped values by code points, dates and times by instant (with or without a timezone
    /// both), other values by their own equality.
    /// </summary>
    internal readonly struct MapKey : IEquatable<MapKey>
    {
        public MapKey(AtomicValue value)
        {
            (Kind, Normal) = Normalize(value);
        }

        // Xsl3 (P4): the key of a string, for lookups only (MapItem.GetString): equal to the key of an xs:string,
        // xs:untypedAtomic or xs:anyURI value with these characters.
        public MapKey(string s)
        {
            Kind = 2;
            Normal = s;
        }

        private int Kind { get; }

        private object Normal { get; }

        private static (int, object) Normalize(AtomicValue v)
        {
            switch (v)
            {
                case IntegerValue i:
                    return (1, (decimal?)TryDecimal(i.Integer) ?? (object)i.Integer);
                case DecimalValue d:
                    return (1, d.Decimal);
                case DoubleValue d:
                    return (1, NumberNormal(d.Double));
                case FloatValue f:
                    return (1, NumberNormal(f.Float));
            }
            switch (v.Type.Primitive)
            {
                case Primitive.String or Primitive.UntypedAtomic or Primitive.AnyUri:
                    return (2, v.Value);
                case Primitive.Boolean:
                    return (3, ((BooleanValue)v).Boolean);
                case Primitive.DateTime or Primitive.Date or Primitive.Time or Primitive.GYear or Primitive.GYearMonth or Primitive.GMonth
                    or Primitive.GMonthDay or Primitive.GDay:
                    var dt = (DateTimeValue)v;
                    return (10 + (int)v.Type.Primitive, (dt.DateTime.TimezoneMinutes.HasValue, dt.DateTime.ToTimeline(v.Type.Primitive, 0)));
                case Primitive.Duration or Primitive.YearMonthDuration or Primitive.DayTimeDuration:
                    var du = ((DurationValue)v).Duration;
                    return (4, (du.Months, du.Seconds));
                case Primitive.QName or Primitive.Notation when v is QNameValue q:
                    // By namespace and local name: the prefix doesn't count (QT3 same-key-022).
                    return (40 + (int)v.Type.Primitive, (q.QName.NamespaceUri, q.QName.LocalName));
                default:
                    return (40 + (int)v.Type.Primitive, v.Value);
            }
        }

        private static decimal? TryDecimal(BigInteger i) => Numeric.FitsDecimal(i) ? (decimal)i : null;

        private static object NumberNormal(double d)
        {
            if (double.IsNaN(d))
            {
                return double.NaN;
            }
            if (double.IsInfinity(d) || d != Math.Floor(d) && Math.Abs(d) > 1e28 || Math.Abs(d) > 7.9e28)
            {
                return d;
            }
            // A double equals a decimal when their mathematical values are equal: compare as decimal when the double's
            // exact binary value is a decimal (1.5, 3), not when it only rounds to one (1.1E0 isn't 1.1: QT3 same-key-007).
            return ExactDecimal(d) is decimal m ? m : d;
        }

        private static decimal? ExactDecimal(double d)
        {
            long bits = BitConverter.DoubleToInt64Bits(d);
            bool negative = bits < 0;
            int exponent = (int)((bits >> 52) & 0x7FF);
            long mantissa = bits & 0xFFFFFFFFFFFFFL;
            if (exponent == 0)
            {
                exponent = 1;
            }
            else
            {
                mantissa |= 1L << 52;
            }
            exponent -= 1075;
            if (mantissa == 0)
            {
                return 0m;
            }
            while ((mantissa & 1) == 0 && exponent < 0)
            {
                mantissa >>= 1;
                exponent++;
            }
            // mantissa * 2^exponent: with a negative exponent, mantissa * 5^-exponent / 10^-exponent.
            BigInteger numerator = exponent >= 0 ? (BigInteger)mantissa << exponent : mantissa * BigInteger.Pow(5, -exponent);
            int scale = exponent >= 0 ? 0 : -exponent;
            if (scale > 28 || numerator >= BigInteger.One << 96)
            {
                return null;
            }
            byte[] bytes = new byte[12];
            numerator.TryWriteBytes(bytes, out _, isUnsigned: true);
            return new decimal(BitConverter.ToInt32(bytes, 0), BitConverter.ToInt32(bytes, 4), BitConverter.ToInt32(bytes, 8), negative, (byte)scale);
        }

        public bool Equals(MapKey other) => Kind == other.Kind && Equals(Normal, other.Normal);

        public override bool Equals(object? obj) => obj is MapKey k && Equals(k);

        public override int GetHashCode() => HashCode.Combine(Kind, Normal);
    }

    /// <summary>
    /// An XDM map (XPath 3.1 §2.8.4): immutable; updates share structure with the original. Entries come back in
    /// the order they were added (the order is implementation-dependent; this one is at least deterministic).
    /// </summary>
    internal sealed class MapItem : FunctionItem
    {
        // Persistent dictionary updates copy a path of tree nodes. Share the entry
        // reference across those nodes instead of copying its three fields each time.
        internal sealed record Entry(AtomicValue Key, IList<XPathItem> Value, long Order);

        private static long s_order;

        // Xsl3 (P4): a map constructor builds its final lookup table once. The generated
        // code chains additions, but a caller retaining the builder must not mutate a
        // published map. Copy only on a subsequent addition.
        internal sealed class Builder(string duplicateKeyCode) : FunctionItem
        {
            private Dictionary<MapKey, Entry> _entries = new();
            private bool _shared;
            private bool _stringKeys = true;

            public void Add(AtomicValue key, IList<XPathItem> value)
            {
                if (_shared)
                {
                    _entries = new Dictionary<MapKey, Entry>(_entries);
                    _shared = false;
                }
                if (!_entries.TryAdd(new MapKey(key), new Entry(key, value, System.Threading.Interlocked.Increment(ref s_order))))
                    throw new XdmException(duplicateKeyCode, $"The map constructor has the key '{key.Value}' twice");
                _stringKeys &= key is StringValue;
            }

            public MapItem Build()
            {
                if (_entries.Count == 0) return Empty;
                _shared = true;
                return new MapItem(_entries) { HasOnlyStringKeys = _stringKeys };
            }

            public override int Arity => 0;
            public override SequenceTypeTest ParameterType(int index) => SequenceTypeTest.AnySequence;
            public override SequenceTypeTest ReturnType => SequenceTypeTest.AnySequence;
            public override string Describe() => "a map under construction";
        }

        // Only set for constructors that checked every key. Other maps make no guarantee.
        internal bool HasOnlyStringKeys { get; private init; }

        public static readonly MapItem Empty = new(ImmutableDictionary<MapKey, Entry>.Empty);

        // Xsl3 (P4): a map built in one go (MapItem.Of: map:merge, map constructors, JSON) keeps a hash table and no
        // persistent dictionary until it is first updated; maps made by updates share structure through the
        // persistent one. Exactly one of the two is the map's contents (_entries may also be set alongside
        // _lookup, as a cache, when an updated map is read often).
        private ImmutableDictionary<MapKey, Entry>? _entries;
        private Dictionary<MapKey, Entry>? _lookup;

        private MapItem(ImmutableDictionary<MapKey, Entry> entries)
        {
            _entries = entries;
        }

        private MapItem(Dictionary<MapKey, Entry> lookup)
        {
            _lookup = lookup;
        }

        public int Count => _lookup?.Count ?? _entries!.Count;

        public IEnumerable<AtomicValue> Keys => Ordered.Select(e => e.Key);

        public IEnumerable<KeyValuePair<AtomicValue, IList<XPathItem>>> Entries => Ordered.Select(e => new KeyValuePair<AtomicValue, IList<XPathItem>>(e.Key, e.Value));

        private IEnumerable<Entry> Ordered
        {
            get
            {
                IEnumerable<Entry> values = _lookup != null ? _lookup.Values : _entries!.Values;
                return Count <= 1 ? values : values.OrderBy(e => e.Order);
            }
        }

        // JSON walks the complete map. Constructor maps usually enumerate in
        // insertion order, but neither a dictionary nor a cache rebuilt from
        // persistent updates guarantees it. Check before skipping the sort.
        internal IEnumerable<Entry> SerializationEntries
        {
            get
            {
                if (_lookup is not { } lookup)
                    return Ordered;

                long previous = long.MinValue;
                foreach (Entry entry in lookup.Values)
                {
                    if (entry.Order < previous)
                        return Ordered;
                    previous = entry.Order;
                }
                return lookup.Values;
            }
        }

        public bool ContainsKey(AtomicValue key) => Lookup(new MapKey(key), out _);

        public IList<XPathItem>? Get(AtomicValue key) => Lookup(new MapKey(key), out var e) ? e.Value : null;

        /// <summary>The value for the key that is the string <paramref name="key"/> (as xs:string), or null.</summary>
        public IList<XPathItem>? GetString(string key) => Lookup(new MapKey(key), out var e) ? e.Value : null;

        // Xsl3 (P4): an updated map that is read again and again (a lookup table in a loop) gets a hash table of its
        // entries, which the map's immutability makes safe to keep; the persistent dictionary is a tree, slower to
        // search. Built after a few reads, so maps made, read once and updated don't pay for it. Races only build it twice.
        private int _reads;

        private bool Lookup(MapKey key, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Entry? entry)
        {
            Dictionary<MapKey, Entry>? lookup = _lookup;
            if (lookup == null && _entries!.Count >= 8 && ++_reads == 16)
            {
                _lookup = lookup = new Dictionary<MapKey, Entry>(_entries);
            }
            return lookup != null ? lookup.TryGetValue(key, out entry) : _entries!.TryGetValue(key, out entry);
        }

        // The persistent dictionary, made from the hash table the first time the map is updated.
        private ImmutableDictionary<MapKey, Entry> Persistent => _entries ??= _lookup!.ToImmutableDictionary();

        // A replaced entry keeps its place.
        public MapItem Put(AtomicValue key, IList<XPathItem> value)
        {
            var k = new MapKey(key);
            long order = Lookup(k, out Entry? existing) ? existing.Order : System.Threading.Interlocked.Increment(ref s_order);
            return new(Persistent.SetItem(k, new Entry(key, value, order)));
        }

        public MapItem Remove(AtomicValue key) => new(Persistent.Remove(new MapKey(key)));

        public static MapItem Of(IEnumerable<KeyValuePair<AtomicValue, IList<XPathItem>>> entries)
        {
            var lookup = new Dictionary<MapKey, Entry>();
            foreach (var e in entries)
            {
                var k = new MapKey(e.Key);
                long order = lookup.TryGetValue(k, out Entry? existing) ? existing.Order : System.Threading.Interlocked.Increment(ref s_order);
                lookup[k] = new Entry(e.Key, e.Value, order);
            }
            return lookup.Count == 0 ? Empty : new MapItem(lookup);
        }

        public override int Arity => 1;

        private static readonly SequenceTypeTest s_keyType = new(new AtomicTypeTest(AtomicTypes.AnyAtomicType), Cardinality.ExactlyOne);

        public override SequenceTypeTest ParameterType(int index) => s_keyType;

        public override SequenceTypeTest ReturnType => SequenceTypeTest.AnySequence;

        public override string Describe() => $"a map with {Count} entries";
    }

    /// <summary>An XDM array (XPath 3.1 §2.8.5): immutable; its members are sequences.</summary>
    internal sealed class ArrayItem : FunctionItem
    {
        public static readonly ArrayItem Empty = new(ImmutableList<IList<XPathItem>>.Empty);

        private readonly IReadOnlyList<IList<XPathItem>> _members;

        private ArrayItem(IReadOnlyList<IList<XPathItem>> members)
        {
            _members = members;
        }

        public static ArrayItem Of(IEnumerable<IList<XPathItem>> members) => new(ImmutableList.CreateRange(members));

        // Short square constructors are common fold accumulators. A read-only
        // snapshot avoids allocating a persistent tree for each intermediate value.
        internal static ArrayItem FromPair(IList<XPathItem> first, IList<XPathItem> second) =>
            new(ImmutableArray.Create(first, second));

        internal static ArrayItem FromSingle(IList<XPathItem> member) =>
            new(ImmutableArray.Create<IList<XPathItem>>(member));

        // Switch to a persistent list on update so repeated appends still share structure.
        private ImmutableList<IList<XPathItem>> Persistent =>
            _members as ImmutableList<IList<XPathItem>> ?? ImmutableList.CreateRange(_members);

        public int Count => _members.Count;

        public IList<XPathItem> this[int index] => _members[index];

        public IReadOnlyList<IList<XPathItem>> Members => _members;

        /// <summary>The member at a 1-based position (FOAY0001 if there is none).</summary>
        public IList<XPathItem> Get(BigInteger position) =>
            position >= 1 && position <= Count ? _members[(int)position - 1] : throw new XdmException("FOAY0001", $"Array index {position} is out of bounds (the array has {Count} members)");

        public ArrayItem Append(IList<XPathItem> member) => new(Persistent.Add(member));

        public ArrayItem Put(BigInteger position, IList<XPathItem> member)
        {
            Get(position);
            return new(Persistent.SetItem((int)position - 1, member));
        }

        public ArrayItem Insert(int index, IList<XPathItem> member) => new(Persistent.Insert(index, member));

        public ArrayItem RemoveAt(int index) => new(Persistent.RemoveAt(index));

        public ArrayItem Sub(int start, int length) => new(Persistent.GetRange(start, length));

        public override int Arity => 1;

        private static readonly SequenceTypeTest s_indexType = new(new AtomicTypeTest(AtomicTypes.Integer), Cardinality.ExactlyOne);

        public override SequenceTypeTest ParameterType(int index) => s_indexType;

        public override SequenceTypeTest ReturnType => SequenceTypeTest.AnySequence;

        public override string Describe() => $"an array with {Count} members";
    }
}
