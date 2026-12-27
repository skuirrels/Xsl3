// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Xml;
using System.Xml.XPath;

namespace Xsl3.Tree
{
    /// <summary>
    /// The navigator over a <see cref="CompactDocument"/>. Positioned on a content node (an index), or on an attribute
    /// or namespace node of the element <see cref="_node"/>. It behaves as XPathDocument's navigator does: namespace
    /// nodes in the same order (xmlns="" included), attributes and namespaces before children in document order, and
    /// the attributes of a node counted among its descendants by <see cref="IsDescendant"/>.
    /// </summary>
    internal sealed class CompactNavigator : XPathNavigator
    {
        private const int None = CompactDocument.None;

        private readonly CompactDocument _doc;
        private int _node;
        private int _attr = None;
        private int _ns = None;                                 // index into _scope
        private (string Prefix, string Uri, int Owner, int Decl)[]? _scope;

        /// <summary>The parts of this text node written with disable-output-escaping, or null.</summary>
        internal List<(int Start, int Length)>? RawText =>
            _attr == None && _ns == None && _doc._rawText != null && _doc._rawText.TryGetValue(_node, out var raw) ? raw : null;

        public CompactNavigator(CompactDocument doc)
        {
            _doc = doc;
            SetRoot();
        }

        private void SetRoot()
        {
            (_node, _attr, bool ns) = _doc.Root;
            _ns = ns ? 0 : None;
            _scope = ns ? _doc.RootNamespace : null;
        }

        private CompactNavigator(CompactNavigator other)
        {
            _doc = other._doc;
            _node = other._node;
            _attr = other._attr;
            _ns = other._ns;
            _scope = other._scope;
        }

        internal CompactDocument Document => _doc;

        /// <summary>The content node's start/end positions in a depth-first traversal with two events per node.</summary>
        internal (long Before, long After) TraversalPhases
        {
            get
            {
                if (!OnContent) throw new InvalidOperationException("Attributes and namespaces have no content traversal phases");
                int depth = 0;
                for (int parent = _doc.ParentAt(_node); parent != None; parent = _doc.ParentAt(parent)) depth++;
                // Preceding nodes have two events, except ancestors whose end is still pending.
                return (2L * _node - depth, 2L * _doc.EndAt(_node) - depth - 1);
            }
        }

        /// <summary>Xsl3 (P6): the node's type annotation from validation; null when it is untyped.</summary>
        internal System.Xml.Schema.XmlSchemaType? SchemaType =>
            _ns != None || !_doc.HasAnnotations ? null
            : _attr != None ? (_doc._attrTypes != null && _doc._attrTypes.TryGetValue(_attr, out var a) ? a : null)
            : _doc._types != null && _doc._types.TryGetValue(_node, out var e) ? e : null;

        /// <summary>Xsl3 (P6): whether the node is an attribute that is an ID by its schema type (the is-id property).</summary>
        internal bool IsIdAttribute => _attr != None && _ns == None && _doc._idAttrs != null && _doc._idAttrs.Contains(_attr);

        /// <summary>Xsl3 (P6): whether the node is an attribute fn:idref finds, typed or declared IDREF or IDREFS (is-idrefs).</summary>
        internal bool IsIdrefAttribute => _attr != None && _ns == None && _doc._idrefAttributes is { Count: > 0 } idrefs && idrefs.BinarySearch(_attr) >= 0;

        /// <summary>Xsl3 (P6): whether the node is an element whose content (typed xs:ID) is its ID.</summary>
        internal bool IsIdContent => OnContent && _doc._idContent != null && _doc._idContent.Contains(_node);

        internal IReadOnlyCollection<string>? LookupIds => OnContent && _doc._lookupIds != null
            && _doc._lookupIds.TryGetValue(_node, out var ids) ? ids : null;

        /// <summary>Xsl3 (P6): whether the tree has type annotations (a schema validated it).</summary>
        internal bool Typed => _doc.HasAnnotations;

        /// <summary>Xsl3 (P6): whether the node is an element validated as nilled (xsi:nil="true").</summary>
        internal bool IsNilled => _doc._nilled != null && OnContent && _doc.HasAnnotations && _doc._nilled.Contains(_node);

        public override System.Xml.Schema.IXmlSchemaInfo? SchemaInfo =>
            SchemaType is { } type ? new Xsl3.Schema.NodeSchemaInfo(type, IsNilled) : null;

        private bool OnContent => _attr == None && _ns == None;

        public override XPathNavigator Clone() => new CompactNavigator(this);

        public override XPathNodeType NodeType =>
            _ns != None ? XPathNodeType.Namespace : _attr != None ? XPathNodeType.Attribute : (XPathNodeType)_doc.Kind(_node);

        public override string LocalName
        {
            get
            {
                if (_ns != None)
                {
                    return _scope![_ns].Prefix;
                }
                if (_attr != None)
                {
                    return _doc._local[_doc._attrName[_attr]];
                }
                int name = _doc.NameAt(_node);
                return name == None ? string.Empty : _doc._local[name];
            }
        }

        public override string NamespaceURI
        {
            get
            {
                if (_ns != None)
                {
                    return string.Empty;
                }
                if (_attr != None)
                {
                    return _doc._uri[_doc._attrName[_attr]];
                }
                int name = _doc.NameAt(_node);
                return name == None ? string.Empty : _doc._uri[name];
            }
        }

        public override string Prefix
        {
            get
            {
                if (_ns != None)
                {
                    return string.Empty;
                }
                if (_attr != None)
                {
                    return _doc._prefix[_doc._attrName[_attr]];
                }
                int name = _doc.NameAt(_node);
                return name == None ? string.Empty : _doc._prefix[name];
            }
        }

        public override string Name
        {
            get
            {
                string prefix = Prefix, local = LocalName;
                return prefix.Length == 0 ? local : string.Concat(prefix, ":", local);
            }
        }

        // The builder interns short strings across attributes and text.
        // Multi-node string values and namespaces have no such index.
        internal int StoredValueIndex()
        {
            if (_attr != None) return _doc._attrValue[_attr];
            if (_ns != None) return None;
            if (_doc.Kind(_node) is not ((int)XPathNodeType.Element or (int)XPathNodeType.Root))
                return _doc.DataAt(_node);
            int child = _node + 1;
            return _doc.EndAt(_node) == child + 1 && _doc.IsText(child) ? _doc.DataAt(child) : None;
        }

        public override string Value
        {
            get
            {
                if (_ns != None)
                {
                    return _scope![_ns].Uri;
                }
                if (_attr != None)
                {
                    return _doc._values[_doc._attrValue[_attr]];
                }
                return _doc.Kind(_node) is (int)XPathNodeType.Element or (int)XPathNodeType.Root
                    ? _doc.StringValue(_node)
                    : _doc.LeafValue(_node);
            }
        }

        public override string BaseURI => _doc.BaseUri(_node);

        public override bool IsEmptyElement => OnContent && (_doc.KindAt(_node) & CompactDocument.EmptyTag) != 0;

        public override XmlNameTable NameTable => _doc._nameTable;

        public override bool HasAttributes => OnContent && _doc.Kind(_node) == (int)XPathNodeType.Element && _doc.DataAt(_node) != None;

        public override bool HasChildren => OnContent && _node + 1 < _doc.EndAt(_node);

        public override object UnderlyingObject => Clone();

        // Read a scalar without moving the cursor. Mixed content must still be traversed
        // so callers can distinguish nested elements from comments and text.
        internal string? SimpleElementText()
        {
            if (!OnContent || _doc.Kind(_node) != (int)XPathNodeType.Element) return null;
            int first = _node + 1;
            int end = _doc.EndAt(_node);
            if (first == end) return string.Empty;
            return end == first + 1 && _doc.IsText(first) ? _doc.LeafValue(first) : null;
        }

        // A single attribute of the requested name, or null if a full attribute scan is needed.
        internal string? SoleAttribute(string localName, string namespaceUri)
        {
            if (!HasAttributes) return null;
            int a = _doc.DataAt(_node);
            if (a + 1 < _doc._attrCount && _doc._attrOwner[a + 1] == _node) return null;
            int name = _doc._attrName[a];
            return _doc._local[name] == localName && _doc._uri[name] == namespaceUri
                ? _doc._values[_doc._attrValue[a]] : null;
        }

        // Attributes

        public override bool MoveToFirstAttribute()
        {
            if (!OnContent || _doc.Kind(_node) != (int)XPathNodeType.Element || _doc.DataAt(_node) == None)
            {
                return false;
            }
            _attr = _doc.DataAt(_node);
            return true;
        }

        public override bool MoveToNextAttribute()
        {
            if (_attr == None || _attr + 1 >= _doc._attrCount || _doc._attrOwner[_attr + 1] != _node)
            {
                return false;
            }
            _attr++;
            return true;
        }

        public override bool MoveToAttribute(string localName, string namespaceURI)
        {
            if (!OnContent || _doc.Kind(_node) != (int)XPathNodeType.Element)
            {
                return false;
            }
            int a = _doc.DataAt(_node);
            if (a == None)
            {
                return false;
            }
            int target = _doc.ExpandedId(localName, namespaceURI);
            if (target == CompactDocument.Absent)
            {
                return false;
            }
            for (; a < _doc._attrCount && _doc._attrOwner[a] == _node; a++)
            {
                if (_doc._expanded[_doc._attrName[a]] == target)
                {
                    _attr = a;
                    return true;
                }
            }
            return false;
        }

        public override string GetAttribute(string localName, string namespaceURI)
        {
            if (OnContent && _doc.Kind(_node) == (int)XPathNodeType.Element && _doc.DataAt(_node) is int a and not None)
            {
                int target = _doc.ExpandedId(localName, namespaceURI);
                for (; target != CompactDocument.Absent && a < _doc._attrCount && _doc._attrOwner[a] == _node; a++)
                {
                    if (_doc._expanded[_doc._attrName[a]] == target)
                    {
                        return _doc._values[_doc._attrValue[a]];
                    }
                }
            }
            return string.Empty;
        }


        // Namespaces

        /// <summary>Xsl3: an element made with inherit-namespaces="no" (its children don't inherit its namespaces).</summary>
        internal bool NoInherit => OnContent && _doc._noInherit != null && _doc._noInherit.Contains(_node);

        public override bool MoveToFirstNamespace(XPathNamespaceScope scope)
        {
            if (!OnContent || _doc.Kind(_node) != (int)XPathNodeType.Element)
            {
                return false;
            }
            // With no declarations or inheritance boundaries, the only
            // namespace is implicit xml. Avoid walking every ancestor on
            // each element of a shallow copy.
            if (scope is XPathNamespaceScope.Local or XPathNamespaceScope.ExcludeXml &&
                _doc._scopes == null && _doc._noInherit == null)
                return false;
            var list = _doc.InScopeNamespaces(_node);
            int i = NextNamespace(list, 0, scope);
            if (i == None)
            {
                return false;
            }
            _scope = list;
            _ns = i;
            return true;
        }

        public override bool MoveToNextNamespace(XPathNamespaceScope scope)
        {
            if (_ns == None)
            {
                return false;
            }
            int i = NextNamespace(_scope!, _ns + 1, scope);
            if (i == None)
            {
                return false;
            }
            _ns = i;
            return true;
        }

        /// <summary>The first namespace at or after i that the scope includes; Local stops at the first inherited one.</summary>
        private int NextNamespace((string Prefix, string Uri, int Owner, int Decl)[] list, int i, XPathNamespaceScope scope)
        {
            for (; i < list.Length; i++)
            {
                switch (scope)
                {
                    case XPathNamespaceScope.Local:
                        return list[i].Owner == _node ? i : None;
                    case XPathNamespaceScope.ExcludeXml:
                        if (list[i].Owner == None)
                        {
                            continue;
                        }
                        return i;
                    default:
                        return i;
                }
            }
            return None;
        }

        // Content

        public override bool MoveToNext()
        {
            if (!OnContent)
            {
                return false;
            }
            int next = _doc.Next(_node);
            if (next == None)
            {
                return false;
            }
            _node = next;
            return true;
        }

        public override bool MoveToPrevious()
        {
            if (!OnContent || _node == 0)
            {
                return false;
            }
            int parent = _doc.ParentAt(_node);
            int p = _node - 1;
            if (p == parent)
            {
                return false;
            }
            // p is the last node of the previous sibling's subtree: climb to the child of parent.
            while (_doc.ParentAt(p) != parent)
            {
                p = _doc.ParentAt(p);
            }
            _node = p;
            return true;
        }

        public override bool MoveToFirstChild()
        {
            if (!OnContent || _node + 1 >= _doc.EndAt(_node))
            {
                return false;
            }
            _node++;
            return true;
        }

        public override bool MoveToParent()
        {
            if (!OnContent)
            {
                if (_node == None)
                {
                    // A parentless attribute or namespace node.
                    return false;
                }
                _attr = None;
                _ns = None;
                _scope = null;
                return true;
            }
            int parent = _doc.ParentAt(_node);
            if (parent == None)
            {
                return false;
            }
            _node = parent;
            return true;
        }

        public override void MoveToRoot()
        {
            if (_doc._count > 0)
            {
                // The document node, or a fragment's top node (index 0; a fragment has one).
                _node = 0;
                _attr = None;
                _ns = None;
                _scope = null;
                return;
            }
            SetRoot();
        }

        public override bool MoveTo(XPathNavigator other)
        {
            if (other is not CompactNavigator that || !ReferenceEquals(that._doc, _doc))
            {
                return false;
            }
            _node = that._node;
            _attr = that._attr;
            _ns = that._ns;
            _scope = that._scope;
            return true;
        }

        /// <summary>Xsl3: to an attribute of the tree, by its index (fn:idref).</summary>
        internal void MoveToAttributeIndex(int attribute)
        {
            _node = _doc._attrOwner[attribute];
            _attr = attribute;
            _ns = None;
            _scope = null;
        }

        public override bool MoveToId(string id)
        {
            int element = _doc.LookupId(id);
            if (element == None)
            {
                return false;
            }
            _node = element;
            _attr = None;
            _ns = None;
            _scope = null;
            return true;
        }

        public override bool IsSamePosition(XPathNavigator other) =>
            other is CompactNavigator that && ReferenceEquals(that._doc, _doc) && that._node == _node && that._attr == _attr && that._ns == _ns;

        public override bool MoveToChild(string localName, string namespaceURI)
        {
            if (!OnContent)
            {
                return false;
            }
            int target = _doc.ExpandedId(localName, namespaceURI);
            if (target == CompactDocument.Absent)
            {
                return false;
            }
            return MoveToNamedElement(_node + 1, _doc.EndAt(_node), target);
        }

        public override bool MoveToNext(string localName, string namespaceURI)
        {
            if (!OnContent)
            {
                return false;
            }
            int target = _doc.ExpandedId(localName, namespaceURI);
            if (target == CompactDocument.Absent)
            {
                return false;
            }
            int parent = _doc.ParentAt(_node);
            return parent != None && MoveToNamedElement(_doc.EndAt(_node), _doc.EndAt(parent), target);
        }

        // Siblings share an exclusive upper bound. Skip each subtree without
        // looking up the parent again for every whitespace or nonmatching node.
        private bool MoveToNamedElement(int first, int end, int target)
        {
            CompactDocument d = _doc;
            int[] expanded = d._expanded;
            for (int c = first; c < end;)
            {
                int name = d.NameAt(c);
                if (name < 0)
                {
                    // Unnamed children are text or comments, always leaves.
                    c++;
                    continue;
                }
                // A processing instruction can share an element name.
                if (expanded[name] == target && d.Kind(c) == (int)XPathNodeType.Element)
                {
                    _node = c;
                    return true;
                }
                c = d.EndAt(c);
            }
            return false;
        }

        public override bool MoveToChild(XPathNodeType type)
        {
            if (!OnContent)
            {
                return false;
            }
            int mask = XPathNavigator.GetContentKindMask(type);
            CompactDocument d = _doc;
            for (int c = _node + 1 < d.EndAt(_node) ? _node + 1 : None; c != None; c = d.Next(c))
            {
                if (((1 << d.Kind(c)) & mask) != 0)
                {
                    _node = c;
                    return true;
                }
            }
            return false;
        }

        public override bool MoveToNext(XPathNodeType type)
        {
            if (!OnContent)
            {
                return false;
            }
            int mask = XPathNavigator.GetContentKindMask(type);
            CompactDocument d = _doc;
            for (int c = d.Next(_node); c != None; c = d.Next(c))
            {
                if (((1 << d.Kind(c)) & mask) != 0)
                {
                    _node = c;
                    return true;
                }
            }
            return false;
        }

        public override bool MoveToFollowing(string localName, string namespaceURI, XPathNavigator? end)
        {
            int target = _doc.ExpandedId(localName, namespaceURI);
            if (target == CompactDocument.Absent)
            {
                return false;
            }
            CompactDocument d = _doc;
            int[] expanded = d._expanded;
            int stop = FollowingEnd(end);
            for (int i = _node + 1; i < stop; i++)
            {
                // Among content nodes only elements and PIs have names.
                int name = d.NameAt(i);
                if (name >= 0 && expanded[name] == target && d.Kind(i) == (int)XPathNodeType.Element)
                {
                    SetContent(i);
                    return true;
                }
            }
            return false;
        }

        public override bool MoveToFollowing(XPathNodeType type, XPathNavigator? end)
        {
            CompactDocument d = _doc;
            int mask = XPathNavigator.GetContentKindMask(type);
            int stop = FollowingEnd(end);
            for (int i = _node + 1; i < stop; i++)
            {
                if (((1 << d.Kind(i)) & mask) != 0)
                {
                    SetContent(i);
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// The index the following scan stops before: the end navigator's node, or just past its element when it is on
        /// an attribute or namespace (which come before the element's children); the document's end without one.
        /// </summary>
        private int FollowingEnd(XPathNavigator? end)
        {
            if (end is CompactNavigator that && ReferenceEquals(that._doc, _doc))
            {
                int stop = that.OnContent ? that._node : that._node + 1;
                // XPathDocument scans until it meets the end node, so an end that isn't ahead means the rest of the
                // document (as for the descendants of the document element, whose "end" stays on it).
                if (stop >= _node + 1)
                {
                    return stop;
                }
            }
            return _doc._count;
        }

        private void SetContent(int node)
        {
            _node = node;
            _attr = None;
            _ns = None;
            _scope = null;
        }

        // Order

        public override XmlNodeOrder ComparePosition(XPathNavigator? other)
        {
            if (other is not CompactNavigator that || !ReferenceEquals(that._doc, _doc))
            {
                return XmlNodeOrder.Unknown;
            }
            if (_node != that._node)
            {
                return _node < that._node ? XmlNodeOrder.Before : XmlNodeOrder.After;
            }
            int a = Secondary(), b = that.Secondary();
            return a == b ? XmlNodeOrder.Same : a < b ? XmlNodeOrder.Before : XmlNodeOrder.After;
        }

        /// <summary>
        /// The order within a node: the node, then its namespaces (as XPathDocument creates them: xml, then the
        /// declarations in document order), then its attributes.
        /// </summary>
        private int Secondary() => _ns != None ? int.MinValue + 2 + _scope![_ns].Decl : _attr != None ? _attr : int.MinValue;

        public override bool IsDescendant([NotNullWhen(true)] XPathNavigator? other)
        {
            if (other is not CompactNavigator that || !ReferenceEquals(that._doc, _doc) || !OnContent)
            {
                return false;
            }
            int o = that._node;
            // An attribute or namespace node counts as below its own element, as XPathDocument's navigator has it.
            return that.OnContent ? _node < o && o < _doc.EndAt(_node) : _node <= o && o < _doc.EndAt(_node);
        }

        /// <summary>The id generate-id() uses: the node's kind letter and index, and the attribute or namespace's.</summary>
        internal string UniqueId
        {
            get
            {
                char letter = XPathNavigator.NodeTypeLetter[(int)NodeType];
                return _attr != None ? $"{letter}{_node}a{_attr}" : _ns != None ? $"{letter}{_node}n{_ns}" : $"{letter}{_node}";
            }
        }
    }
}
