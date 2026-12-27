// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml;
using System.Xml.XPath;

namespace Xsl3.Tree
{
    public sealed partial class CompactDocument
    {
        /// <summary>
        /// Builds a compact tree from reader events, following InternalXPathDocument.LoadFromReader and
        /// XPathDocumentBuilder: adjacent text, CDATA and whitespace merge into one text node (Text over significant
        /// whitespace over whitespace), top-level whitespace is dropped, xml:id values are collapsed, and DTD ID
        /// attributes are indexed.
        /// </summary>
        internal sealed class Builder : IDisposable
        {
            private readonly CompactDocument _doc = new();
            private readonly XmlNameTable _nameTable;

            // Names by (atomized) local name, then namespace and prefix.
            private readonly Dictionary<string, List<(string Uri, string Prefix, int Id)>>? _names;
            private readonly List<string>? _local, _uri, _prefix;

            // A temporary tree's names come from the pool of its name table instead.
            private readonly NamePool? _pool;

            // Values: each distinct short one once.
            private string[] _values;
            private int _valueCount;
            private ulong[]? _shared;
            // Only full input trees intern short values. The scratch table holds
            // hashes and indexes, never strings or storage owned by the finished tree.
            private ulong[]? _rentedSlots;
            private int _sharedCount;
            private const int MaxPooledSlots = 1 << 18;
            internal const int ShortValue = 32;

            // Open elements, and their base URIs.
            private int[] _open;
            private string[] _openBase;
            private int _depth;

            // Text not yet made a node.
            private string? _text;
            private StringBuilder? _textMore;
            private XPathNodeType _textType;

            // DTD ID attributes: element (local, prefix) -> attribute (local, prefix); the current element's.
            private Dictionary<(string, string), (string, string)>? _idAttributes;
            private (string Local, string Prefix)? _idAttribute;

            // Xsl3: the DTD's IDREF and IDREFS attributes, by element; those of the element being built (fn:idref).
            private Dictionary<(string, string), List<(string Local, string Prefix)>>? _idrefAttributes;
            private List<(string Local, string Prefix)>? _idrefs;

            /// <param name="fragment">A tree with no document node: its root is its one top-level node (XQuery's fragments).</param>
            /// <param name="small">A tree expected to be small (a temporary tree), so the arrays start small.</param>
            public Builder(XmlNameTable nameTable, string baseUri, bool fragment = false, bool small = false)
            {
                _nameTable = nameTable;
                CompactDocument d = _doc;
                d._nameTable = nameTable;
                d._baseUri = fragment ? "" : baseUri ?? "";
                if (small)
                {
                    _pool = d._pool = NamePool.For(nameTable);
                    d._xmlPrefix = _pool.XmlPrefix;
                    d._xmlUri = _pool.XmlUri;
                    _open = new int[4];
                    _openBase = new string[4];
                }
                else
                {
                    _names = new Dictionary<string, List<(string, string, int)>>(ReferenceEqualityComparer.Instance);
                    _local = new List<string>();
                    _uri = new List<string>();
                    _prefix = new List<string>();
                    _shared = new ulong[4];
                    _buffers = new Buffers();
                    d._xmlPrefix = nameTable.Add("xml");
                    d._xmlUri = nameTable.Add(XmlReservedNs.NsXml);
                    _open = new int[16];
                    _openBase = new string[16];
                }
                int capacity = small ? 8 : 1024, attributes = small ? 4 : 256;
                d._kind = new byte[capacity];
                d._parent = new int[capacity];
                d._end = new int[capacity];
                d._name = new int[capacity];
                d._data = new int[capacity];
                if (small)
                {
                    // Most temporary trees have no attributes or namespace nodes: their arrays come with the first.
                    d._attrOwner = d._attrName = d._attrValue = Array.Empty<int>();
                    d._nsOwner = Array.Empty<int>();
                    d._nsPrefix = d._nsUri = Array.Empty<string>();
                }
                else
                {
                    d._attrOwner = new int[attributes];
                    d._attrName = new int[attributes];
                    d._attrValue = new int[attributes];
                    d._nsOwner = new int[4];
                    d._nsPrefix = new string[4];
                    d._nsUri = new string[4];
                }
                // (Sized here, not by an initializer: a temporary tree would allocate the large array only to drop it.)
                _values = small ? new string[8] : new string[256];
                if (fragment)
                {
                    // Top-level nodes have no parent.
                    _open[0] = None;
                }
                else
                {
                    NewNode(XPathNodeType.Root, None, None, None);
                    _open[0] = 0;
                }
                _openBase[0] = d._baseUri;
                _depth = 1;
            }

            /// <summary>The document under construction (for writer-built trees, whose base URIs differ).</summary>
            internal CompactDocument Document => _doc;

            /// <summary>Whether an element is open (so attributes and namespaces are its, not top-level nodes).</summary>
            internal bool InElement => _open[_depth - 1] != None && _doc.Kind(_open[_depth - 1]) == (int)XPathNodeType.Element;

            /// <param name="typed">Xsl3 (P6): keep the reader's type annotations even if it has none before it is read (a copy of a typed tree).</param>
            /// <param name="completeDtdIdentity">XDM/XSLT 2.0+ identity, including ATTLIST-only declarations and positioned readers; false retains stock XPathDocument loading policy.</param>
            public void Read(XmlReader reader, XmlSpace space, bool keepTopLevelWhitespace = false, bool typed = false,
                IEnumerable<KeyValuePair<string, string>>? rootNamespaces = null,
                IReadOnlyDictionary<(string, string), (string, string)>? idDeclarations = null,
                IEnumerable<(string, string, string, string)>? idrefDeclarations = null,
                bool completeDtdIdentity = false)
            {
                if (idDeclarations is { Count: > 0 })
                {
                    _idAttributes ??= new();
                    foreach (var declaration in idDeclarations) _idAttributes[declaration.Key] = declaration.Value;
                }
                if (idrefDeclarations != null)
                    foreach (var (elementLocal, elementPrefix, attributeLocal, attributePrefix) in idrefDeclarations)
                    {
                        _idrefAttributes ??= new();
                        if (!_idrefAttributes.TryGetValue((elementLocal, elementPrefix), out var declarations))
                            _idrefAttributes[(elementLocal, elementPrefix)] = declarations = new();
                        declarations.Add((attributeLocal, attributePrefix));
                    }
                string? xmlnsUri = _nameTable.Get(XmlReservedNs.NsXmlNs);
                Xsl3.Schema.INodeIdentityReader? identities = Xsl3.Schema.NodeIdentity.Reader(reader);
                bool topLevelReader = reader.ReadState == ReadState.Initial;
                // A caller may already have read past the DOCTYPE. Its declarations still
                // belong to the reader, independently of the current event or schema types.
                if (!topLevelReader && completeDtdIdentity) ReadDtdDeclarations(reader, includeUndeclared: true);
                // Xsl3: the elements the DTD declares with element-only content, and whether each open one is such.
                HashSet<(string, string)>? elementOnly = null;
                bool[] inElementOnly = System.Array.Empty<bool>();
                int initialDepth = reader.Depth;
                // Xsl3 (P6): a validating reader's type annotations are kept.
                typed |= reader.SchemaInfo != null;
                if (topLevelReader && !reader.Read())
                {
                    return;
                }
                if (topLevelReader && space == XmlSpace.Preserve && !typed && identities == null &&
                    _pool == null && _doc._count == 1 && _depth == 1 && _text == null &&
                    _idAttributes == null && _idrefAttributes == null && rootNamespaces == null &&
                    !keepTopLevelWhitespace && XmlReaderInternals.IsTextReaderImpl(reader) && reader.CanReadValueChunk)
                {
                    char[] scratch = ArrayPool<char>.Shared.Rent(128);
                    try
                    {
                        if (ReadSimple(reader, xmlnsUri, scratch)) return;
                    }
                    finally { ArrayPool<char>.Shared.Return(scratch, clearArray: true); }
                }

                do
                {
                    if (!topLevelReader && reader.Depth < initialDepth)
                    {
                        return;
                    }
                    switch (reader.NodeType)
                    {
                        case XmlNodeType.Element:
                        {
                            Xsl3.Schema.NodeIdentity? identity = identities?.CurrentIdentity;
                            bool empty = reader.IsEmptyElement;
                            if (elementOnly != null)
                            {
                                // Xsl3: whether the DTD gives this element element-only content (its whitespace is left out).
                                if (reader.Depth >= inElementOnly.Length)
                                {
                                    System.Array.Resize(ref inElementOnly, reader.Depth * 2 + 2);
                                }
                                inElementOnly[reader.Depth] = elementOnly.Contains((reader.LocalName, reader.Prefix));
                            }
                            StartElement(reader.Prefix, reader.LocalName, reader.NamespaceURI, reader.BaseURI);
                            if (identity?.LookupIds is { } lookups) PreserveIdLookup(lookups);
                            if (typed && reader.SchemaInfo is { } elementInfo)
                            {
                                AnnotateElement(elementInfo.SchemaType, elementInfo.IsNil);
                                if (elementInfo.SchemaType is { } elementType && Xsl3.Schema.SchemaTypes.Normalization(elementType) is { } facet)
                                {
                                    NormalizeText(facet);
                                }
                            }
                            while (reader.MoveToNextAttribute())
                            {
                                string ns = reader.NamespaceURI;
                                if ((object)ns == (object?)xmlnsUri)
                                {
                                    NamespaceDeclaration(reader.Prefix.Length == 0 ? string.Empty : reader.LocalName, reader.Value);
                                }
                                else if (typed && reader.SchemaInfo?.SchemaType is { } attributeType)
                                {
                                    // (Its schema normalized value, XDM 3.1 §6.3.4.)
                                    string value = Xsl3.Schema.SchemaTypes.Normalization(attributeType) is { } facet ? Xsl3.Xdm.Lexical.ApplyWhitespace(reader.Value, facet) : reader.Value;
                                    Attribute(reader.Prefix, reader.LocalName, ns, value);
                                    AnnotateAttribute(attributeType, value);
                                }
                                else
                                {
                                    Attribute(reader.Prefix, reader.LocalName, ns, reader.Value);
                                }
                                var name = (reader.LocalName, ns);
                                if (identity?.IdAttributes?.Contains(name) == true) MarkAttributeId(reader.Value);
                                if (identity?.IdrefAttributes?.Contains(name) == true) MarkAttributeIdref();
                            }
                            if (rootNamespaces != null)
                            {
                                // Grounding a streamed subtree must keep in-scope namespaces that
                                // ReadSubtree does not expose as physical xmlns attributes.
                                int element = _open[_depth - 1];
                                var declaredPrefixes = new HashSet<string>(StringComparer.Ordinal) { "xml" };
                                for (int n = _doc._nsCount - 1; n >= 0 && _doc._nsOwner[n] == element; n--)
                                    declaredPrefixes.Add(_doc._nsPrefix[n]);
                                foreach (var ns in rootNamespaces)
                                    if (declaredPrefixes.Add(ns.Key)) NamespaceDeclaration(ns.Key, ns.Value);
                                rootNamespaces = null;
                            }
                            if (empty)
                            {
                                EndElement(emptyTag: true);
                            }
                            break;
                        }
                        case XmlNodeType.EndElement:
                            EndElement(emptyTag: false);
                            break;
                        case XmlNodeType.Text:
                        case XmlNodeType.CDATA:
                            Text(reader.Value, XPathNodeType.Text);
                            break;
                        case XmlNodeType.SignificantWhitespace:
                            if (elementOnly != null && reader.Depth > 0 && reader.Depth - 1 < inElementOnly.Length && inElementOnly[reader.Depth - 1])
                            {
                                break; // element content whitespace
                            }
                            if (reader.XmlSpace == XmlSpace.Preserve)
                            {
                                Text(reader.Value, XPathNodeType.SignificantWhitespace);
                            }
                            else
                            {
                                goto case XmlNodeType.Whitespace;
                            }
                            break;
                        case XmlNodeType.Whitespace:
                            if (elementOnly != null && reader.Depth > 0 && reader.Depth - 1 < inElementOnly.Length && inElementOnly[reader.Depth - 1])
                            {
                                break; // element content whitespace
                            }
                            if (space == XmlSpace.Preserve && (keepTopLevelWhitespace || !topLevelReader || reader.Depth != 0))
                            {
                                Text(reader.Value, XPathNodeType.Whitespace);
                            }
                            break;
                        case XmlNodeType.Comment:
                            FlushText();
                            Child(XPathNodeType.Comment, None, Value(reader.Value));
                            break;
                        case XmlNodeType.ProcessingInstruction:
                        {
                            FlushText();
                            int pi = Child(XPathNodeType.ProcessingInstruction, Name(string.Empty, reader.LocalName, string.Empty), Value(reader.Value));
                            string baseUri = reader.BaseURI;
                            if (!ReferenceEquals(baseUri, _openBase[_depth - 1]) && baseUri != _openBase[_depth - 1])
                            {
                                (_doc._baseUris ??= new Dictionary<int, string>())[pi] = baseUri;
                            }
                            break;
                        }
                        case XmlNodeType.EntityReference:
                            reader.ResolveEntity();
                            break;
                        case XmlNodeType.DocumentType:
                            if (DtdInfoBridge.GetElementOnlyElements(reader) is { Count: > 0 } declared)
                            {
                                elementOnly = declared;
                                inElementOnly = new bool[16];
                            }
                            ReadDtdDeclarations(reader, includeUndeclared: completeDtdIdentity);
                            break;
                    }
                }
                while (reader.Read());
            }

            // True at EOF. On false the general loop resumes at the current
            // event with the same open elements and any pending text. DTDs
            // always transfer control before the first element. Only the
            // stock reader has the chunk-filling behaviour ReadChars uses.
            private bool ReadSimple(XmlReader reader, string? xmlnsUri, char[] scratch)
            {
                Span<int> names = stackalloc int[NameSlotCount];
                names.Clear();
                Span<int> whitespace = stackalloc int[ShortValue + 1];
                whitespace.Clear();
                CompactDocument d = _doc;
                XmlNodeType type = reader.NodeType;
                while (true)
                {
                    switch (type)
                    {
                        case XmlNodeType.Element:
                        {
                            bool empty = reader.IsEmptyElement;
                            string prefix = reader.Prefix, local = reader.LocalName, ns = reader.NamespaceURI;
                            string baseUri = reader.BaseURI;
                            if (_depth == _open.Length || !ReferenceEquals(baseUri, _openBase[_depth - 1]))
                            {
                                StartElement(prefix, local, ns, baseUri);
                            }
                            else
                            {
                                int name = ReaderName(names, prefix, local, ns);
                                _open[_depth] = Child(XPathNodeType.Element, name, None);
                                _openBase[_depth++] = baseUri;
                            }
                            int owner = _open[_depth - 1];
                            while (reader.MoveToNextAttribute())
                            {
                                ns = reader.NamespaceURI;
                                if (ns.Length != 0)
                                {
                                    if (ReferenceEquals(ns, xmlnsUri))
                                        NamespaceDeclaration(reader.Prefix.Length == 0 ? string.Empty : reader.LocalName, reader.Value);
                                    else Attribute(reader.Prefix, reader.LocalName, ns, reader.Value);
                                    continue;
                                }
                                int index = d._attrCount;
                                if (index == d._attrOwner.Length) GrowAttributes(index);
                                d._attrOwner[index] = owner;
                                d._attrName[index] = ReaderName(names, "", reader.LocalName, ns);
                                ReadOnlySpan<char> value = ReadChars(reader, scratch, out string? original);
                                d._attrValue[index] = Value(value, original);
                                ref int first = ref d.DataAt(owner);
                                if (first == None) first = index;
                                d._attrCount = index + 1;
                            }
                            if (empty)
                            {
                                d.KindAt(owner) |= EmptyTag;
                                _depth--;
                            }
                            break;
                        }
                        case XmlNodeType.EndElement:
                            d.EndAt(_open[--_depth]) = d._count;
                            break;
                        case XmlNodeType.Text:
                        case XmlNodeType.Whitespace:
                        {
                            bool space = type == XmlNodeType.Whitespace;
                            if (space && reader.Depth == 0) break;
                            XPathNodeType kind = space ? XPathNodeType.Whitespace : XPathNodeType.Text;
                            ReadOnlySpan<char> value = ReadChars(reader, scratch, out string? original);
                            // Defer interning until we know there is no adjacent
                            // text (e.g. CDATA) for the general loop to merge.
                            bool more = reader.Read();
                            type = reader.NodeType;
                            if (!more || type is not (XmlNodeType.Element or XmlNodeType.EndElement))
                            {
                                Text(original ?? new string(value), kind);
                                return !more;
                            }
                            int id;
                            if (space && value.Length < whitespace.Length)
                            {
                                ref int slot = ref whitespace[value.Length];
                                id = slot - 1;
                                if (id < 0 || !value.SequenceEqual(_values[id]))
                                {
                                    id = Value(value, original);
                                    slot = id + 1;
                                }
                            }
                            else id = Value(value, original);
                            Child(kind, None, id);
                            continue;
                        }
                        case XmlNodeType.XmlDeclaration:
                            break;
                        default:
                            return false;
                    }
                    if (!reader.Read()) return true;
                    type = reader.NodeType;
                }
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private static ReadOnlySpan<char> ReadChars(XmlReader reader, char[] scratch, out string? original)
            {
                int count = reader.ReadValueChunk(scratch, 0, scratch.Length);
                original = null;
                // XmlTextReaderImpl fills the buffer unless the value ends
                // or a surrogate pair would be split across chunks. Check
                // both boundary counts, including a pair across input reads.
                if (count < scratch.Length - 1) return scratch.AsSpan(0, count);

                original = ReadLongValue(reader, scratch, count);
                return original;
            }

            private static string ReadLongValue(XmlReader reader, char[] scratch, int count)
            {
                char[] buffer = ArrayPool<char>.Shared.Rent(4096);
                try
                {
                    int more = reader.ReadValueChunk(buffer, 0, buffer.Length);
                    if (more < buffer.Length - 1)
                        return string.Concat(scratch.AsSpan(0, count), buffer.AsSpan(0, more));

                    var builder = new StringBuilder();
                    builder.Append(scratch, 0, count);
                    do
                    {
                        builder.Append(buffer, 0, more);
                        more = reader.ReadValueChunk(buffer, 0, buffer.Length);
                    } while (more > 0);
                    return builder.ToString();
                }
                finally { ArrayPool<char>.Shared.Return(buffer, clearArray: true); }
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private int ReaderName(Span<int> names, string prefix, string local, string ns)
            {
                ref int slot = ref names[NameSlot(local)];
                int id = slot - 1;
                if (id >= 0 && ReferenceEquals(local, _local![id]) &&
                    ReferenceEquals(ns, _uri![id]) && ReferenceEquals(prefix, _prefix![id]))
                    return id;
                id = Name(prefix, local, ns);
                slot = id + 1;
                return id;
            }

            // Only full input documents rent scratch columns. The builder is
            // disposed even when Read throws. Pages and the finished document
            // always own their storage. Keep each rental at or below 1 MiB.
            private sealed class Buffers
            {
                internal byte[]? Kind;
                internal int[]? Parent, End, Name, Data;
                internal int[]? Owner, Attribute, Value;
                internal string[]? Strings;
            }

            private readonly Buffers? _buffers;

            private static void Resize<T>(ref T[] data, ref T[]? rented, int size, int limit)
            {
                T[]? next = size <= limit ? ArrayPool<T>.Shared.Rent(size) : null;
                // Parallel columns and page boundaries require exact capacities.
                if (next != null && next.Length != size) Return(ref next);
                T[] result = next ?? GC.AllocateUninitializedArray<T>(size);
                data.CopyTo(result, 0);
                Return(ref rented);
                data = result;
                rented = next;
            }

            private static void Return<T>(ref T[]? rented)
            {
                if (rented == null) return;
                ArrayPool<T>.Shared.Return(rented, RuntimeHelpers.IsReferenceOrContainsReferences<T>());
                rented = null;
            }

            private static void FinishColumn<T>(ref T[] data, ref T[]? rented, int count)
            {
                if (rented == null) return;
                data = data.AsSpan(0, count).ToArray();
                Return(ref rented);
            }

            private void GrowAttributes(int count)
            {
                int size = Math.Max(4, count * (_buffers != null && count < 16384 ? 4 : 2));
                if (_buffers is { } buffers)
                {
                    Resize(ref _doc._attrOwner, ref buffers.Owner, size, 1 << 18);
                    Resize(ref _doc._attrName, ref buffers.Attribute, size, 1 << 18);
                    Resize(ref _doc._attrValue, ref buffers.Value, size, 1 << 18);
                }
                else
                {
                    Array.Resize(ref _doc._attrOwner, size);
                    Array.Resize(ref _doc._attrName, size);
                    Array.Resize(ref _doc._attrValue, size);
                }
            }

            private void ReadDtdDeclarations(XmlReader reader, bool includeUndeclared)
            {
                if (includeUndeclared && DtdInfoBridge.GetUnparsedEntities(reader) is { } entities)
                    _doc.UnparsedEntities = (entities, null);
                foreach (var (elementLocal, elementPrefix, attributeLocal, attributePrefix) in DtdInfoBridge.GetIdAttributes(reader, includeUndeclared))
                    (_idAttributes ??= new())[(elementLocal, elementPrefix)] = (attributeLocal, attributePrefix);
                foreach (var (elementLocal, elementPrefix, attributeLocal, attributePrefix) in DtdInfoBridge.GetIdrefAttributes(reader, includeUndeclared))
                {
                    _idrefAttributes ??= new();
                    if (!_idrefAttributes.TryGetValue((elementLocal, elementPrefix), out var list))
                        _idrefAttributes[(elementLocal, elementPrefix)] = list = new();
                    if (!list.Contains((attributeLocal, attributePrefix))) list.Add((attributeLocal, attributePrefix));
                }
            }

            public CompactDocument Finish()
            {
                FlushText();
                while (_depth > 0)
                {
                    int open = _open[--_depth];
                    if (open != None)
                    {
                        _doc.EndAt(open) = _doc._count;
                    }
                }
                if (_doc._count == 0 && _doc._attrCount == 0 && _doc._nsCount == 0)
                {
                    // An empty fragment is an empty text node, as XPathDocumentBuilder makes it.
                    NewNode(XPathNodeType.Text, None, None, Value(string.Empty));
                }
                if (_pool != null)
                {
                    // The pool's arrays as they are now: they hold every name this tree uses.
                    _doc._local = _pool.Local;
                    _doc._uri = _pool.Uri;
                    _doc._prefix = _pool.Prefix;
                    _doc._expanded = _pool.Expanded;
                }
                else
                {
                    _doc._local = _local!.ToArray();
                    _doc._uri = _uri!.ToArray();
                    _doc._prefix = _prefix!.ToArray();
                }
                if (_buffers is { } buffers)
                {
                    FinishColumn(ref _doc._kind, ref buffers.Kind, _doc._count);
                    FinishColumn(ref _doc._parent, ref buffers.Parent, _doc._count);
                    FinishColumn(ref _doc._end, ref buffers.End, _doc._count);
                    FinishColumn(ref _doc._name, ref buffers.Name, _doc._count);
                    FinishColumn(ref _doc._data, ref buffers.Data, _doc._count);
                    FinishColumn(ref _doc._attrOwner, ref buffers.Owner, _doc._attrCount);
                    FinishColumn(ref _doc._attrName, ref buffers.Attribute, _doc._attrCount);
                    FinishColumn(ref _doc._attrValue, ref buffers.Value, _doc._attrCount);
                    FinishColumn(ref _values, ref buffers.Strings, _valueCount);
                    if (_values.Length != _valueCount) Array.Resize(ref _values, _valueCount);
                }
                _doc._values = _values;
                if (_doc._idContent != null)
                {
                    // Xsl3 (P6): an element typed xs:ID is an ID by its content.
                    foreach (int element in _doc._idContent)
                    {
                        _doc._ids ??= new Dictionary<string, int>(StringComparer.Ordinal);
                        _doc._ids.TryAdd(Xsl3.Xdm.Lexical.Collapse(_doc.StringValue(element)), element);
                    }
                }
                _doc.BuildScopes();
                if (_pool == null)
                {
                    _doc.BuildExpandedNames();
                }
                return _doc;
            }

            private int Name(string prefix, string local, string ns)
            {
                if (_pool != null)
                {
                    return _pool.Name(prefix, local, ns);
                }
                // Reader names are atomized in the reader's name table, which is the document's; atomize only on a miss.
                if (!_names!.TryGetValue(local, out var list))
                {
                    local = _nameTable.Add(local);
                    if (!_names.TryGetValue(local, out list))
                    {
                        _names[local] = list = new List<(string, string, int)>(1);
                    }
                }
                foreach (var (uri, p, id) in list)
                {
                    if (((object)uri == (object)ns || uri == ns) && ((object)p == (object)prefix || p == prefix))
                    {
                        return id;
                    }
                }
                ns = _nameTable.Add(ns);
                prefix = _nameTable.Add(prefix);
                int newId = _local!.Count;
                _local.Add(local);
                _uri!.Add(ns);
                _prefix!.Add(prefix);
                list.Add((ns, prefix, newId));
                return newId;
            }

            private int Value(string value) => Value(value, value);

            private int Value(ReadOnlySpan<char> value, string? original)
            {
                int slot = -1;
                uint hash = 0;
                if (_shared != null && value.Length <= ShortValue)
                {
                    hash = unchecked((uint)string.GetHashCode(value, StringComparison.Ordinal));
                    slot = SharedSlot(value, hash, _shared);
                    int existing = (int)(_shared[slot] & uint.MaxValue) - 1;
                    if (existing >= 0) return existing;
                    int limit = _shared.Length < MaxPooledSlots ? _shared.Length / 2 : _shared.Length - _shared.Length / 4;
                    if (_sharedCount >= limit)
                    {
                        GrowShared();
                        slot = SharedSlot(value, hash, _shared);
                    }
                }
                if (_valueCount == _values.Length)
                    GrowValues();
                int id = _valueCount;
                _values[_valueCount++] = original ?? new string(value);
                if (slot >= 0)
                {
                    _shared![slot] = ((ulong)hash << 32) | (uint)(id + 1);
                    _sharedCount++;
                }
                return id;
            }

            // Zero is empty. Other entries pair an ordinal hash with a value-array
            // index, avoiding duplicate string references and collision string loads.
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private int SharedSlot(ReadOnlySpan<char> value, uint hash, ulong[] slots)
            {
                int mask = slots.Length - 1;
                int slot = (int)(hash & (uint)mask);
                while (slots[slot] != 0)
                {
                    ulong entry = slots[slot];
                    if ((uint)(entry >> 32) == hash && value.SequenceEqual(_values[(int)(entry & uint.MaxValue) - 1])) return slot;
                    slot = (slot + 1) & mask;
                }
                return slot;
            }

            private void GrowValues()
            {
                if (_buffers is { } buffers)
                    Resize(ref _values, ref buffers.Strings, _valueCount * (_valueCount < 16384 ? 4 : 2), 1 << 17);
                else
                    Array.Resize(ref _values, _valueCount * 2);
            }

            public void Dispose()
            {
                ReturnSharedSlots();
                if (_buffers is not { } buffers) return;
                Return(ref buffers.Kind);
                Return(ref buffers.Parent);
                Return(ref buffers.End);
                Return(ref buffers.Name);
                Return(ref buffers.Data);
                Return(ref buffers.Owner);
                Return(ref buffers.Attribute);
                Return(ref buffers.Value);
                Return(ref buffers.Strings);
            }

            private void ReturnSharedSlots()
            {
                if (_rentedSlots is { } slots)
                {
                    _shared = _rentedSlots = null;
                    ArrayPool<ulong>.Shared.Return(slots, clearArray: true);
                }
            }

            // Leave tiny tables to the GC and limit each pooled buffer to 2 MiB.
            // The probe mask needs a power of two. ArrayPool only promises a minimum.
            private static ulong[]? RentSharedSlots(int size)
            {
                if (size < 256 || size > MaxPooledSlots) return null;
                ulong[] buffer = ArrayPool<ulong>.Shared.Rent(size);
                if (buffer.Length != size)
                {
                    ArrayPool<ulong>.Shared.Return(buffer);
                    return null;
                }
                Array.Clear(buffer);
                return buffer;
            }

            private void GrowShared()
            {
                ulong[] previous = _shared!;
                if (previous.Length > Array.MaxLength / 2) throw new OutOfMemoryException();
                // Spend fewer passes rehashing small tables. Above the
                // pooled range retain the original doubling and 75% load.
                int size = previous.Length is >= 128 and < 16384 ? previous.Length * 8 : previous.Length * 2;
                ulong[]? rented = RentSharedSlots(size);
                ulong[] expanded = rented ?? new ulong[size];
                int mask = expanded.Length - 1;
                foreach (ulong entry in previous)
                {
                    if (entry == 0) continue;
                    int slot = (int)((entry >> 32) & (uint)mask);
                    // Previous entries are unique; resizing only needs to place them.
                    while (expanded[slot] != 0) slot = (slot + 1) & mask;
                    expanded[slot] = entry;
                }
                ReturnSharedSlots();
                _shared = expanded;
                _rentedSlots = rented;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            private int NewNode(XPathNodeType kind, int parent, int name, int data)
            {
                CompactDocument d = _doc;
                int i = d._count;
                if (i == d.NodeCapacity)
                {
                    Grow();
                }
                // The flat columns always point to the tail page while building.
                int offset = _pool == null ? i & (NodePages.Length - 1) : i;
                d._kind[offset] = (byte)kind;
                d._parent[offset] = parent;
                d._end[offset] = i + 1;
                d._name[offset] = name;
                d._data[offset] = data;
                d._count = i + 1;
                return i;
            }

            private void Grow()
            {
                CompactDocument d = _doc;
                if (d._nodePages != null)
                {
                    d._nodePages.Add(d);
                    return;
                }
                if (_pool == null && d._kind.Length == NodePages.Length)
                {
                    var pages = new NodePages(d);
                    pages.Add(d);
                    d._nodePages = pages;
                    return;
                }
                // Temporary trees retain flat arrays; full inputs stop resizing at one page.
                int limit = _pool == null ? NodePages.Length : Array.MaxLength;
                int size = (int)Math.Min(d._kind.Length * (_pool == null ? 4L : 2L), limit);
                if (size <= d._kind.Length) throw new OutOfMemoryException();
                if (_buffers is { } buffers)
                {
                    Resize(ref d._kind, ref buffers.Kind, size, NodePages.Length / 2);
                    Resize(ref d._parent, ref buffers.Parent, size, NodePages.Length / 2);
                    Resize(ref d._end, ref buffers.End, size, NodePages.Length / 2);
                    Resize(ref d._name, ref buffers.Name, size, NodePages.Length / 2);
                    Resize(ref d._data, ref buffers.Data, size, NodePages.Length / 2);
                    return;
                }
                Array.Resize(ref d._kind, size);
                Array.Resize(ref d._parent, size);
                Array.Resize(ref d._end, size);
                Array.Resize(ref d._name, size);
                Array.Resize(ref d._data, size);
            }

            /// <summary>Adds a child of the innermost open node.</summary>
            private int Child(XPathNodeType kind, int name, int data) => NewNode(kind, _open[_depth - 1], name, data);

            /// <param name="baseUri">The element's base URI, or null for a writer-built tree (whose elements have none).</param>
            internal void StartElement(string prefix, string local, string ns, string? baseUri)
            {
                FlushText();
                int element = Child(XPathNodeType.Element, Name(prefix, local, ns), None);
                string parentBase = _openBase[_depth - 1];
                baseUri ??= parentBase;
                if (!ReferenceEquals(baseUri, parentBase) && baseUri != parentBase)
                {
                    (_doc._baseUris ??= new Dictionary<int, string>())[element] = baseUri;
                }
                if (_depth == _open.Length)
                {
                    Array.Resize(ref _open, _depth * 2);
                    Array.Resize(ref _openBase, _depth * 2);
                }
                _open[_depth] = element;
                _openBase[_depth] = baseUri;
                _depth++;
                _idAttribute = _idAttributes != null && _idAttributes.TryGetValue((local, prefix), out var id) ? id : null;
                _idrefs = _idrefAttributes != null && _idrefAttributes.TryGetValue((local, prefix), out var idrefs) ? idrefs : null;
            }

            /// <summary>Xsl3: gives the document node a base URI of its own (a copy of a document node keeps its original's).</summary>
            internal void SetDocumentBaseUri(string baseUri)
            {
                if (_depth != 1 || InElement || baseUri.Length == 0)
                {
                    return;
                }
                _doc._baseUri = baseUri;
                _openBase[0] = baseUri;
            }

            /// <summary>Xsl3: gives the innermost open element a base URI of its own (a copy keeps its original's).</summary>
            internal void SetElementBaseUri(string baseUri)
            {
                if (_depth == 0 || !InElement || baseUri.Length == 0)
                {
                    return;
                }
                int element = _open[_depth - 1];
                string parentBase = _depth > 1 ? _openBase[_depth - 2] : _doc._baseUri;
                if (baseUri != parentBase)
                {
                    (_doc._baseUris ??= new Dictionary<int, string>())[element] = baseUri;
                }
                _openBase[_depth - 1] = baseUri;
            }

            internal void EndElement(bool emptyTag)
            {
                FlushText();
                int element = _open[--_depth];
                _doc.EndAt(element) = _doc._count;
                // An element written <e/>: a reader reports it; a writer allows it when the element has no children.
                if (emptyTag && _doc._count == element + 1)
                {
                    _doc.KindAt(element) |= EmptyTag;
                }
            }

            internal void Attribute(string prefix, string local, string ns, string value)
            {
                CompactDocument d = _doc;
                // None for a fragment's parentless (top-level) attribute.
                int element = InElement ? _open[_depth - 1] : None;
                int i = d._attrCount;
                if (i == d._attrOwner.Length)
                {
                    GrowAttributes(i);
                }
                int name = Name(prefix, local, ns);
                if (IsXmlId(name))
                {
                    // xml:id processing normalizes the value as the ID type does (xml:id 1.0 §4), as the vendored builder does.
                    value = Xsl3.Xdm.Lexical.Collapse(value);
                }
                d._attrOwner[i] = element;
                d._attrName[i] = name;
                d._attrValue[i] = Value(value);
                if (element != None && d.DataAt(element) == None)
                {
                    d.DataAt(element) = i;
                }
                d._attrCount = i + 1;
                if (_idrefs != null && element != None && _idrefs.Contains((local, prefix)))
                {
                    MarkAttributeIdref();
                }
                if (_idAttribute is { } id && local == id.Local && prefix == id.Prefix)
                {
                    MarkAttributeId(value);
                }
            }

            // Xsl3 (P6): the elements read from a validating reader whose text is whitespace-normalized by their type.
            private Dictionary<int, Xsl3.Xdm.WhitespaceFacet>? _normalize;

            /// <summary>Xsl3 (P6): the element just started has its text normalized as its type's whiteSpace facet says.</summary>
            internal void NormalizeText(Xsl3.Xdm.WhitespaceFacet facet) => (_normalize ??= new Dictionary<int, Xsl3.Xdm.WhitespaceFacet>())[_open[_depth - 1]] = facet;

            /// <summary>Xsl3 (P6): the type annotation of the element just started (null: xs:anyType), and whether it is nilled.</summary>
            // Xsl3 (P6): the elements whose type gives them element-only content.
            private HashSet<int>? _elementOnly;

            internal void AnnotateElement(System.Xml.Schema.XmlSchemaType? type, bool nilled)
            {
                int element = _open[_depth - 1];
                if (type is System.Xml.Schema.XmlSchemaComplexType { ContentType: System.Xml.Schema.XmlSchemaContentType.ElementOnly })
                {
                    (_elementOnly ??= new HashSet<int>()).Add(element);
                }
                if (type != null && Xsl3.Schema.SchemaTypes.IsId(type))
                {
                    (_doc._idContent ??= new HashSet<int>()).Add(element); // (its ID is registered when the tree is finished)
                }
                (_doc._types ??= new Dictionary<int, System.Xml.Schema.XmlSchemaType>())[element] = type ?? Xsl3.Schema.SchemaTypes.AnyType;
                if (nilled)
                {
                    (_doc._nilled ??= new HashSet<int>()).Add(element);
                }
            }

            /// <summary>Xsl3 (P6): the type annotation of the attribute just added; one of type xs:ID makes its element an ID.</summary>
            internal void AnnotateAttribute(System.Xml.Schema.XmlSchemaType type, string value)
            {
                int attribute = _doc._attrCount - 1;
                (_doc._attrTypes ??= new Dictionary<int, System.Xml.Schema.XmlSchemaType>())[attribute] = type;
                if (Xsl3.Schema.SchemaTypes.IsIdref(type))
                {
                    MarkAttributeIdref();
                }
                if (Xsl3.Schema.SchemaTypes.IsId(type))
                {
                    (_doc._idAttrs ??= new HashSet<int>()).Add(attribute); // (a parentless one too: a copy of it is an ID)
                }
                if (Xsl3.Schema.SchemaTypes.IsId(type) && _doc._attrOwner[attribute] is int element and not None)
                {
                    _doc._ids ??= new Dictionary<string, int>(StringComparer.Ordinal);
                    _doc._ids.TryAdd(Xsl3.Xdm.Lexical.Collapse(value), element);
                }
            }

            /// <summary>The attribute just added has is-idrefs, even while parentless or untyped.</summary>
            internal void MarkAttributeIdref()
            {
                int attribute = _doc._attrCount - 1;
                var references = _doc._idrefAttributes ??= new List<int>();
                // DTD declarations, type annotations and reader sidecars can describe
                // the same current attribute. Its identity property is registered once.
                if (references.Count == 0 || references[^1] != attribute) references.Add(attribute);
            }

            /// <summary>Xsl3 (P6): the attribute just added is an ID (its element can be found by its value), though untyped.</summary>
            internal void MarkAttributeId(string value)
            {
                (_doc._idAttrs ??= new HashSet<int>()).Add(_doc._attrCount - 1);
                if (_doc._attrOwner[_doc._attrCount - 1] is int element and not None)
                {
                    _doc._ids ??= new Dictionary<string, int>(StringComparer.Ordinal);
                    _doc._ids.TryAdd(Xsl3.Xdm.Lexical.Collapse(value), element);
                }
            }

            internal void PreserveIdLookup(IEnumerable<string> values)
            {
                int element = _open[_depth - 1];
                foreach (string value in values)
                {
                    _doc._ids ??= new(StringComparer.Ordinal);
                    if (!_doc._ids.TryAdd(value, element)) continue;
                    _doc._lookupIds ??= new();
                    if (!_doc._lookupIds.TryGetValue(element, out var ids)) _doc._lookupIds.Add(element, ids = new());
                    ids.Add(value);
                }
            }

            private bool IsXmlId(int name) => _pool != null
                ? _pool.Local[name] == "id" && (object)_pool.Uri[name] == (object)_doc._xmlUri
                : _local![name] == "id" && (object)_uri![name] == (object)_doc._xmlUri;

            internal void NoInherit()
            {
                if (InElement)
                {
                    (_doc._noInherit ??= new HashSet<int>()).Add(_open[_depth - 1]);
                }
            }

            internal void NamespaceDeclaration(string prefix, string uri)
            {
                CompactDocument d = _doc;
                // None for a fragment's parentless (top-level) namespace node.
                int element = InElement ? _open[_depth - 1] : None;
                if (element == None && prefix == "xml")
                {
                    // XPathDocumentBuilder lets a parentless xml namespace node override its built-in one, and the
                    // fragment is then left without a root (so it becomes an empty text node): do the same.
                    return;
                }
                int i = d._nsCount;
                if (i == d._nsOwner.Length)
                {
                    Array.Resize(ref d._nsOwner, Math.Max(4, i * 2));
                    Array.Resize(ref d._nsPrefix, Math.Max(4, i * 2));
                    Array.Resize(ref d._nsUri, Math.Max(4, i * 2));
                }
                d._nsOwner[i] = element;
                d._nsPrefix[i] = _nameTable.Add(prefix);
                d._nsUri[i] = _nameTable.Add(uri);
                d._nsCount = i + 1;
            }

            internal void Comment(string value)
            {
                FlushText();
                Child(XPathNodeType.Comment, None, Value(value));
            }

            internal void ProcessingInstruction(string target, string value)
            {
                FlushText();
                Child(XPathNodeType.ProcessingInstruction, Name(string.Empty, target, string.Empty), Value(value));
            }

            // The parts of the text being gathered that were written raw (disable-output-escaping).
            private List<(int Start, int Length)>? _textRaw;

            internal void Text(string value, XPathNodeType type, bool raw)
            {
                if (raw && value.Length > 0)
                {
                    (_textRaw ??= new()).Add(((_text?.Length ?? 0) + (_textMore?.Length ?? 0), value.Length));
                }
                Text(value, type);
            }

            internal void Text(string value, XPathNodeType type)
            {
                if (_text == null)
                {
                    _text = value;
                    _textType = type;
                    return;
                }
                (_textMore ??= new StringBuilder()).Append(value);
                if (type < _textType)
                {
                    // Text over significant whitespace over whitespace (the enum's order).
                    _textType = type;
                }
            }

            private void FlushText()
            {
                if (_text == null)
                {
                    return;
                }
                string value = _textMore is { Length: > 0 } more ? _text + more.ToString() : _text;
                _textMore?.Clear();
                _text = null;
                if (_elementOnly != null && _depth > 0 && _elementOnly.Contains(_open[_depth - 1]) && string.IsNullOrWhiteSpace(value))
                {
                    // Xsl3 (P6): whitespace in element-only content isn't in the data model (XDM 3.1 §6.2.4).
                    _textRaw = null;
                    return;
                }
                if (_normalize != null && _depth > 0 && _normalize.TryGetValue(_open[_depth - 1], out Xsl3.Xdm.WhitespaceFacet facet))
                {
                    // Xsl3 (P6): a typed element's simple content is its schema normalized value (XDM 3.1 §6.2.4).
                    value = Xsl3.Xdm.Lexical.ApplyWhitespace(value, facet);
                    if (value.Length == 0)
                    {
                        _textRaw = null;
                        return;
                    }
                }
                int node = Child(_textType, None, Value(value));
                if (_textRaw != null)
                {
                    (_doc._rawText ??= new())[node] = _textRaw;
                    _textRaw = null;
                }
            }
        }
    }
}
