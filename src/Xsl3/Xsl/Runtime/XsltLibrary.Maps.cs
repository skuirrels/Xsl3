// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System.Collections.Generic;
using System.Numerics;
using System.Xml.XPath;
using Xsl3.Xdm;
using Xsl3.XPath31.Functions;

namespace Xsl3.Runtime
{
    /// <summary>Xsl3: run-time support for XPath 3.1 maps and arrays: constructors and the lookup operator.</summary>
    public sealed partial class XsltLibrary
    {
        private sealed class ArrayBuilder : FunctionItem
        {
            private IList<XPathItem>? _first, _second;
            private List<IList<XPathItem>>? _many;

            public void Add(IList<XPathItem> member)
            {
                if (_first == null) _first = member;
                else if (_second == null) _second = member;
                else (_many ??= new List<IList<XPathItem>> { _first, _second }).Add(member);
            }

            public ArrayItem Build() =>
                _many != null ? ArrayItem.Of(_many) :
                _first == null ? ArrayItem.Empty :
                _second == null ? ArrayItem.FromSingle(_first) :
                ArrayItem.FromPair(_first, _second);

            public override int Arity => 0;
            public override SequenceTypeTest ParameterType(int index) => SequenceTypeTest.AnySequence;
            public override SequenceTypeTest ReturnType => SequenceTypeTest.AnySequence;
            public override string Describe() => "an array under construction";
        }

        public XPathItem X31MapNew() => new MapItem.Builder("XQDY0137");

        /// <summary>An XSLT MapExpr uses XTDE3365 rather than XPath's XQDY0137 (XSLT 3.0 §21.4).</summary>
        public XPathItem X31MapNewXslt() => new MapItem.Builder("XTDE3365");

        /// <summary>xsl:map-entry (XSLT 3.0 §21.2): a map with one entry; the key is one atomic value (XTTE3375).</summary>
        public XPathItem X31MapSingleton(IList<XPathItem> key, IList<XPathItem> value)
        {
            IList<XPathItem> atoms = Sequences.Atomize(key);
            if (atoms.Count != 1)
            {
                throw new XdmException("XPTY0004", $"The key of xsl:map-entry must be one atomic value, not {Coercion.Describe(atoms)}");
            }
            return MapItem.Empty.Put((AtomicValue)atoms[0], Copy(value));
        }

        /// <summary>xsl:map: the maps its content gives, merged; anything else is XTTE3375, a duplicate key XTDE3365.</summary>
        public XPathItem X31MapMerge(IList<XPathItem> maps)
        {
            MapItem result = MapItem.Empty;
            foreach (XPathItem item in maps)
            {
                if (item is not MapItem map)
                {
                    throw new XdmException("XTTE3375", $"The content of xsl:map must be maps, not {Coercion.Describe(Sequences.One(item))}");
                }
                foreach (var (key, value) in map.Entries)
                {
                    if (result.ContainsKey(key))
                    {
                        throw new XdmException("XTDE3365", $"xsl:map has two entries with the key {key.Value}");
                    }
                    result = result.Put(key, value);
                }
            }
            return result;
        }

        /// <summary>An entry of a map constructor: one atomic key, absent from the builder under its host's error contract.</summary>
        public XPathItem X31MapEntry(XPathItem builder, IList<XPathItem> key, IList<XPathItem> value)
        {
            AtomicValue k = Sequences.AtomizeOptional(key, "a map key") ?? throw Err.XPTY0004("A map key can't be an empty sequence");
            ((MapItem.Builder)builder).Add(k, Copy(value));
            return builder;
        }

        public XPathItem X31MapDone(XPathItem builder) => ((MapItem.Builder)builder).Build();

        public XPathItem X31ArrayNew() => new ArrayBuilder();

        public XPathItem X31ArrayMember(XPathItem builder, IList<XPathItem> member)
        {
            var b = (ArrayBuilder)builder;
            b.Add(Copy(member));
            return b;
        }

        public XPathItem X31ArrayDone(XPathItem builder) => ((ArrayBuilder)builder).Build();

        /// <summary><c>array { E }</c>: one member per item.</summary>
        public XPathItem X31ArrayOfItems(IList<XPathItem> items)
        {
            var members = new IList<XPathItem>[items.Count];
            for (int i = 0; i < members.Length; i++)
            {
                members[i] = new[] { Unshare(items[i]) };
            }
            return ArrayItem.Of(members);
        }

        /// <summary>
        /// The lookup operator (XPath 3.1 §3.11.3): for each map or array in <paramref name="bases"/>, the values of
        /// the keys (all of them for <c>?*</c>). Anything else is XPTY0004.
        /// </summary>
        public IList<XPathItem> X31Lookup(IList<XPathItem> bases, IList<XPathItem> keys, bool wildcard)
        {
            var result = new List<XPathItem>();
            IList<XPathItem> atoms = wildcard ? Sequences.Empty : Sequences.Atomize(keys);
            foreach (XPathItem item in bases)
            {
                switch (item)
                {
                    case MapItem map:
                        if (wildcard)
                        {
                            foreach (var e in map.Entries)
                            {
                                Add(result, e.Value);
                            }
                        }
                        else
                        {
                            foreach (XPathItem k in atoms)
                            {
                                if (map.Get((AtomicValue)k) is IList<XPathItem> v)
                                {
                                    Add(result, v);
                                }
                            }
                        }
                        break;
                    case ArrayItem array:
                        if (wildcard)
                        {
                            foreach (IList<XPathItem> m in array.Members)
                            {
                                Add(result, m);
                            }
                        }
                        else
                        {
                            foreach (XPathItem k in atoms)
                            {
                                if (k is not IntegerValue i)
                                {
                                    throw Err.XPTY0004($"An array is looked up with integers, not {((AtomicValue)k).Type.Name}");
                                }
                                Add(result, array.Get(i.Integer));
                            }
                        }
                        break;
                    default:
                        throw Err.XPTY0004($"The lookup operator applies to maps and arrays, not {FunctionDescription(item)}");
                }
            }
            return result;
        }

        private static void Add(List<XPathItem> result, IList<XPathItem> value)
        {
            for (int i = 0; i < value.Count; i++)
            {
                result.Add(value[i]);
            }
        }

        private static string FunctionDescription(XPathItem item) => item switch
        {
            FunctionItem f => f.Describe(),
            AtomicValue a => a.Type.Name.ToString(),
            _ => "a node",
        };

        // Values stored in maps and arrays outlive the loop that computed them: the loop's list and navigator may
        // be reused (XmlQueryItemSequence.CreateOrReuse, the iterator's navigator), so they are copied.
        private static IList<XPathItem> Copy(IList<XPathItem> value)
        {
            if (value.Count == 0)
            {
                return Sequences.Empty;
            }
            var copy = new XPathItem[value.Count];
            for (int i = 0; i < copy.Length; i++)
            {
                copy[i] = Unshare(value[i]);
            }
            return copy;
        }

        private static XPathItem Unshare(XPathItem item) => item is XPathNavigator n ? n.Clone() : item;
    }
}
