// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System;
using System.Runtime.CompilerServices;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Schema;
using System.Xml.XPath;

namespace Xsl3.Streaming;

internal sealed partial class StreamedDocument
{
    private readonly Node? _forkBoundary;
    private readonly long _forkFirstChild = -1;
    private Node? _projectedDiscard;
    private int _projectedDiscardDepth;
    private bool _projectedDiscardText;

    private void BeginProjectedDiscard(Node node)
    {
        // Other consumers need every logical node for replay, matches or observations.
        // An omitted projection subtree can avoid frames only when this fork is its sole consumer.
        if (node.Kind != XPathNodeType.Element || node.Ended || _ready || _observer != null
            || _capturing != null || _consumedHeaders != null || _consumptionMatches != null
            || _descendants != null || _consuming != 1) return;
        _projectedDiscard = node;
        _projectedDiscardDepth = _reader.Depth;
        _projectedDiscardText = false;
        node.Skipped = node.ChildrenStarted = true;
    }

    private void ReadProjectedDiscard()
    {
        Check();
        Node node = _projectedDiscard!;
        // One reader advance per source scan preserves the tee's demand and batch bound.
        // Keep the normal wrapper chain so validation, whitespace state and read errors still run.
        bool read = _reader.Read();
        XmlNodeType type = read ? _reader.NodeType : XmlNodeType.None;
        if (type == XmlNodeType.EntityReference)
        {
            _reader.ResolveEntity();
            type = _reader.NodeType;
        }
        if (!read || _reader.Depth <= _projectedDiscardDepth)
        {
            bool end = read && type == XmlNodeType.EndElement && _reader.Depth == _projectedDiscardDepth;
            if (end) node.Schema = Schema(_reader.SchemaInfo) ?? node.Schema;
            _ready = read && !end;
            node.Ended = true;
            _current = node;
            _projectedDiscard = null;
        }
        else
        {
            // Projection must preserve the source's position numbering even for omitted nodes.
            // Adjacent text/CDATA/whitespace and entity boundaries form one XPath text node.
            switch (type)
            {
                case XmlNodeType.Element: case XmlNodeType.Comment: case XmlNodeType.ProcessingInstruction:
                    _number++;
                    _projectedDiscardText = false;
                    break;
                case XmlNodeType.Text: case XmlNodeType.CDATA:
                case XmlNodeType.SignificantWhitespace: case XmlNodeType.Whitespace:
                    if (!_projectedDiscardText && KeepText(type))
                    {
                        _number++;
                        _projectedDiscardText = true;
                    }
                    break;
                case XmlNodeType.EntityReference: case XmlNodeType.EndEntity:
                    break;
                default:
                    _projectedDiscardText = false;
                    break;
            }
        }
    }

    // Binding projection reads only this prong's navigation state. The source may already
    // be pumping events on another thread, so its mutable frame flags are never consulted.
    internal Node ForkPosition(StreamedNavigator position)
    {
        return TryForkPosition(position.Document.Identity, position.PositionNode.Number) ?? throw PositionError();
    }

    private Node? TryForkPosition(StreamedDocument identity, long number)
    {
        Check();
        if (_forkBoundary == null) throw PositionError();
        if (!ReferenceEquals(Identity, identity)) return null;
        Node? node = Active(number);
        if (node == null && number == _forkFirstChild && _current == _forkBoundary)
            node = FirstChild(_forkBoundary);
        return node?.Number == number ? node : null;
    }

    // Source frames continue to advance, so an event freezes their metadata and phase flags.
    // The original frame supplies identity/provenance, not mutable navigation state.
    private readonly struct ForkHeader(Node node, bool projected = false)
    {
        internal readonly Node Original = node.Original ?? node;
        // Original already supplies provenance. Its name/text data is immutable after
        // publication; do not retain an intermediate prong's observer or replay state.
        internal XPathNodeType Kind => Original.Kind;
        internal string LocalName => Original.LocalName;
        internal string Namespace => Original.Namespace;
        internal string Prefix => Original.Prefix;
        internal string Text => Original.Text;
        internal string BaseUri => Original.BaseUri;
        internal string Language => Original.Language;
        // Prongs may own atomized arrays and private schema annotations.
        internal readonly Attribute[] Attributes = node.Attributes;
        internal readonly Namespace[] Namespaces = node.Namespaces;
        internal readonly IXmlSchemaInfo? SchemaInfo = projected ? null : node.Schema;
        internal readonly bool Empty = node.EmptyElement, Ended = !projected && node.Ended, Started = !projected && node.ChildrenStarted,
            Consumed = !projected && node.Consumed, Skipped = !projected && node.Skipped, NoNext = !projected && node.NoNext;
        internal readonly long FirstChild = projected ? -1 : node.FirstChild;

        internal Node Create(Node? parent, bool boundary, XmlNameTable? names = null)
        {
            var node = new Node(Original.Number, Kind, parent)
            {
                Original = Original, LocalName = LocalName, Namespace = Namespace, Prefix = Prefix,
                Text = Text, BaseUri = BaseUri, Language = Language, Attributes = Attributes, Namespaces = Namespaces,
                Schema = Schema(SchemaInfo), EmptyElement = Empty, Ended = boundary ? Empty : Ended,
                ChildrenStarted = !boundary && Started, FirstChild = boundary ? -1 : FirstChild,
                Consumed = Consumed, Skipped = Skipped, NoNext = NoNext,
            };
            if (names != null) Atomize(node, names);
            for (int i = 0; i < node.Attributes.Length; i++)
                if (node.Attributes[i].Schema is { } info)
                {
                    // Boundary, ancestor and event projections all own their PSVI snapshots.
                    if (ReferenceEquals(node.Attributes, Attributes)) node.Attributes = (Attribute[])node.Attributes.Clone();
                    node.Attributes[i] = node.Attributes[i] with { Schema = Schema(info) };
                }
            return node;
        }

        // A retained motionless position owns headers, never a replay buffer or a link
        // back to the source frame. Content axes remain unavailable on this snapshot.
        internal Node HeaderOnly(Node? parent, XmlNameTable? names = null)
        {
            Node node = Create(parent, boundary: false, names);
            node.Original = null;
            node.Ended = node.Consumed = node.Skipped = node.ChildrenStarted = true;
            node.FirstChild = node.NextSibling = -1;
            return node;
        }

        internal Node CreateFresh(Node parent, XmlNameTable names)
        {
            // A start event has already been normalized and validated by the source.
            // Navigation and observer state belong to this view, not the pumping source.
            Node node = Create(parent, boundary: true, names);
            node.Consumed = node.Skipped = node.NoNext = false;
            return node;
        }

        private static void Atomize(Node node, XmlNameTable names)
        {
            node.LocalName = names.Add(node.LocalName); node.Namespace = names.Add(node.Namespace); node.Prefix = names.Add(node.Prefix);
            Attribute[] attributes = node.Attributes;
            for (int i = 0; i < attributes.Length; i++)
            {
                Attribute a = attributes[i];
                string local = names.Add(a.LocalName), uri = names.Add(a.Namespace), prefix = names.Add(a.Prefix);
                if (ReferenceEquals(local, a.LocalName) && ReferenceEquals(uri, a.Namespace) && ReferenceEquals(prefix, a.Prefix)) continue;
                // Published records are immutable; copy only when this view has different atoms.
                if (ReferenceEquals(node.Attributes, attributes)) node.Attributes = (Attribute[])attributes.Clone();
                node.Attributes[i] = a with { LocalName = local, Namespace = uri, Prefix = prefix };
            }
            Namespace[] namespaces = node.Namespaces;
            for (int i = 0; i < namespaces.Length; i++)
            {
                Namespace ns = namespaces[i];
                string prefix = names.Add(ns.Prefix), uri = names.Add(ns.Uri);
                if (ReferenceEquals(prefix, ns.Prefix) && ReferenceEquals(uri, ns.Uri)) continue;
                if (ReferenceEquals(node.Namespaces, namespaces)) node.Namespaces = (Namespace[])namespaces.Clone();
                node.Namespaces[i] = ns with { Prefix = prefix, Uri = uri };
            }
        }
    }

    // Projected untyped frames already own immutable names, text, attributes
    // and identity. Publish that same reference for the opening and closing
    // events. A nested view or a typed event still freezes its own metadata.
    private interface IForkEvent { }

    private sealed class ForkEvent(Node node, bool end) : IForkEvent
    {
        internal readonly ForkHeader Header = new(node);
        internal readonly bool End = end;
    }

    internal bool CanFork(Node boundary)
    {
        _cancellation.ThrowIfCancellationRequested();
        return !_disposed && boundary.Kind is (XPathNodeType.Root or XPathNodeType.Element) && !CanReplay(boundary)
            && !boundary.Consumed && !boundary.Skipped && Active(boundary.Number) != null
            && (_current == boundary || _current.Parent == boundary && _current.Number == boundary.FirstChild && !_current.ChildrenStarted);
    }

    internal ForkSource Fork(StreamedNavigator position, ForkInputProjection? projection = null)
    {
        ArgumentNullException.ThrowIfNull(position);
        if (!ReferenceEquals(position.Document, this) || position.NodeType is not (XPathNodeType.Root or XPathNodeType.Element))
            throw PositionError();
        return new(this, position.PositionNode, _forkBoundary == null && _observer == null
            && _current == position.PositionNode && !_current.ChildrenStarted ? projection : null);
    }

    /// <summary>A forward subtree and its ancestor headers, shared by one invocation of fork.</summary>
    internal sealed class ForkSource : IDisposable
    {
        private readonly StreamedDocument _source;
        private readonly Node _boundary;
        private readonly ForkHeader[] _headers;
        private ConsumptionScope _consumption;
        private bool _entered, _first = true, _complete, _disposed, _ran;
        private readonly ForkInputProjection.Matcher? _projection;

        internal ForkSource(StreamedDocument source, Node boundary, ForkInputProjection? projection = null)
        {
            source.Check();
            if (!source.CanFork(boundary)) throw PositionError();
            _source = source;
            _boundary = boundary;
            _projection = projection?.NewMatcher(boundary);
            var headers = new List<ForkHeader>();
            for (Node? node = boundary; node != null; node = node.Parent) headers.Add(new(node));
            headers.Reverse();
            _headers = headers.ToArray();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        private Node? ReadNode(out bool end)
        {
            end = false;
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_complete || _boundary.Ended) return null;
            if (!_entered)
            {
                _consumption = _source.BeginConsumption(_boundary);
                _entered = true;
            }
            if (_first && _source._current != _boundary)
                _first = false; // A first-child header may already have been inspected.
            else
            {
                _first = false;
                _source.ReadNext();
            }
            Node current = _source._current;
            end = current.Kind is XPathNodeType.Root or XPathNodeType.Element && current.Ended && !current.EmptyElement;
            if (current == _boundary && current.Ended) _complete = true;
            return current;
        }

        private IForkEvent? Read()
        {
            Node? node = ReadNode(out bool end);
            return node == null ? null : new ForkEvent(node, end);
        }

        private bool ReadProjected(ref ForkProngs.SourceBatch<IForkEvent> batch)
        {
            while (batch.TryScan())
            {
                if (_source._projectedDiscard != null)
                {
                    // Each omitted event still consumes one scan of this reservation.
                    // If the prongs stop, leave the source positioned for resumption.
                    do _source.ReadProjectedDiscard();
                    while (_source._projectedDiscard != null && batch.TryScan());
                    continue;
                }
                Node? node = ReadNode(out bool end);
                if (node == null) return true;
                if (_projection!.Keep(node, end))
                    batch.Append(node.Original == null && node.Schema == null ? node : new ForkEvent(node, end));
                else if (!end) _source.BeginProjectedDiscard(node);
            }
            return false;
        }

        internal void Run(IReadOnlyList<Action<StreamedNavigator, CancellationToken>> bodies, int capacity,
            CancellationToken cancellation = default, ForkCaller? caller = null)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ArgumentNullException.ThrowIfNull(bodies);
            if (_ran) throw new InvalidOperationException("A forward fork source can only run once");
            _ran = true;
            var prongs = new Action<StreamTee<IForkEvent>.Reader, CancellationToken>[bodies.Count];
            for (int i = 0; i < prongs.Length; i++)
            {
                Action<StreamedNavigator, CancellationToken> body = bodies[i];
                prongs[i] = (reader, token) =>
                {
                    using var view = new StreamedDocument(_source, _headers, reader, token);
                    body(new StreamedNavigator(view, view._current), token);
                };
            }
            CancellationToken sourceCancellation = _source._cancellation;
            using var linked = sourceCancellation.CanBeCanceled && cancellation.CanBeCanceled && sourceCancellation != cancellation
                ? CancellationTokenSource.CreateLinkedTokenSource(sourceCancellation, cancellation) : null;
            CancellationToken effective = linked?.Token ?? (cancellation.CanBeCanceled ? cancellation : sourceCancellation);
            try
            {
                if (_projection == null) ForkProngs.Run(Read, prongs, capacity, effective, caller);
                else ForkProngs.RunSource(ReadProjected, prongs, capacity, effective, caller);
            }
            finally { Dispose(); }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_entered) _consumption.Dispose();
        }
    }

    private StreamedDocument(StreamedDocument source, ForkHeader[] headers, StreamTee<IForkEvent>.Reader input, CancellationToken cancellation)
    {
        _reader = new ForkEventReader(headers[^1], input);
        _ownsReader = true;
        _space = source._space;
        _cancellation = cancellation;
        NameTable = _reader.NameTable;
        Identity = source.Identity;
        Node? parent = null;
        for (int i = 0; i < headers.Length; i++)
        {
            Node node = headers[i].Create(parent, boundary: i == headers.Length - 1, NameTable);
            _open.Add(node);
            parent = node;
        }
        Root = _open[0];
        _current = _forkBoundary = _open[^1];
        _number = _current.Number;
        _forkFirstChild = headers[^1].FirstChild;
    }

    // A prong atomizing a fresh element has no need for a private copy of
    // every descendant frame. The producer has already coalesced text and
    // applied the whitespace and schema rules. Stop at this exact end event.
    private string ReadForkString(Node node, ForkEventReader reader)
    {
        string first = "";
        StringBuilder? value = null;
        node.ChildrenStarted = true;
        while (true)
        {
            Check();
            if (!reader.Read()) throw PositionError();
            Node item = reader.Position;
            if (reader.End)
            {
                if (item.Number != node.Number) continue;
                node.Schema = Schema(reader.Annotation) ?? node.Schema;
                node.Ended = true;
                return value?.ToString() ?? first;
            }
            _number = Math.Max(_number, item.Number);
            if (node.FirstChild < 0) node.FirstChild = item.Number;
            if (!IsText(item.Kind)) continue;
            if (first.Length == 0) first = item.Text;
            else (value ??= new StringBuilder(first)).Append(item.Text);
        }
    }

    private void ReadForkEvent(ForkEventReader reader)
    {
        // Do not reparse logical events through XmlReader's attribute, whitespace and
        // text-coalescing machinery: the original source has already performed it.
        bool read = _ready || reader.Read();
        _ready = false;
        if (!read)
        {
            Root.Ended = Root.ChildrenStarted = true;
            _current = Root;
            return;
        }
        if (reader.End)
        {
            Node current = _open[^1];
            if (current.Number != reader.Position.Number) throw PositionError();
            current.Schema = Schema(reader.Annotation) ?? current.Schema;
            current.Ended = current.ChildrenStarted = true;
            _current = current;
            return;
        }
        Node parent = _open[^1];
        Node node = reader.Header.CreateFresh(parent, NameTable);
        parent.ChildrenStarted = true;
        if (parent.FirstChild < 0) parent.FirstChild = node.Number;
        _number = Math.Max(_number, node.Number);
        if (node.Kind == XPathNodeType.Element) _open.Add(node);
        _current = node;
    }

    /// <summary>Projects logical events into the existing streamed document parser without serializing XML.</summary>
    private sealed class ForkEventReader(ForkHeader boundary, StreamTee<IForkEvent>.Reader input) : XmlReader
    {
        private readonly NameTable _names = new();
        private ReadState _state;
        private int _attribute = -1;
        private bool _attributeValue;
        private long _skipNumber;
        private Predicate<IForkEvent>? _skipEnd;
        private readonly ForkHeader _boundary = boundary;
        private long _newest = boundary.Original.Number;
        private ForkEvent? _captured;
        internal Node Position = boundary.Original;
        internal ForkHeader Header => _captured?.Header ?? (Positioned ? new ForkHeader(Position, projected: true) : _boundary);
        internal IXmlSchemaInfo? Annotation => _captured?.Header.SchemaInfo;
        internal bool End;
        private bool Positioned => _state == ReadState.Interactive;
        private bool NamespaceAttribute => _attribute >= Header.Attributes.Length;
        private Attribute Attribute => Header.Attributes[_attribute];
        private Namespace Namespace => Header.Namespaces[_attribute - Header.Attributes.Length];
        public override XmlNameTable NameTable => _names;
        public override ReadState ReadState => _state;
        public override bool EOF => _state == ReadState.EndOfFile;
        public override int AttributeCount => Positioned && !End && Header.Kind == XPathNodeType.Element
            ? Header.Attributes.Length + Header.Namespaces.Length : 0;
        public override string BaseURI => Header.BaseUri;
        public override string XmlLang => Header.Language;
        public override XmlSpace XmlSpace => Header.Kind == XPathNodeType.SignificantWhitespace ? XmlSpace.Preserve : XmlSpace.None;
        public override bool IsEmptyElement => _attribute < 0 && Positioned && !End && Header.Empty;
        public override int Depth => !Positioned ? 0 : Header.Original.Depth + (_attributeValue ? 2 : _attribute >= 0 ? 1 : 0);
        public override IXmlSchemaInfo? SchemaInfo => _attribute >= 0 ? NamespaceAttribute ? null : Attribute.Schema : Header.SchemaInfo;
        public override string LocalName => _attributeValue || !Positioned ? "" : _names.Add(_attribute >= 0 ? NamespaceAttribute
            ? Namespace.Prefix.Length == 0 ? "xmlns" : Namespace.Prefix : Attribute.LocalName : Header.LocalName);
        public override string Prefix => _attributeValue || !Positioned ? "" : _names.Add(_attribute >= 0 ? NamespaceAttribute
            ? Namespace.Prefix.Length == 0 ? "" : "xmlns" : Attribute.Prefix : Header.Prefix);
        public override string NamespaceURI => _attributeValue || !Positioned ? "" : _names.Add(_attribute >= 0 ? NamespaceAttribute
            ? "http://www.w3.org/2000/xmlns/" : Attribute.Namespace : Header.Namespace);
        public override string Value => _attribute >= 0 ? NamespaceAttribute ? Namespace.Uri : Attribute.Value : Header.Text;
        public override bool HasValue => NodeType is XmlNodeType.Text or XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace
            or XmlNodeType.Comment or XmlNodeType.ProcessingInstruction or XmlNodeType.Attribute;
        public override XmlNodeType NodeType => _attributeValue ? XmlNodeType.Text : _attribute >= 0 ? XmlNodeType.Attribute
            : !Positioned ? XmlNodeType.None : Header.Kind switch
            {
                XPathNodeType.Element => End ? XmlNodeType.EndElement : XmlNodeType.Element,
                XPathNodeType.Text => XmlNodeType.Text,
                XPathNodeType.Whitespace => XmlNodeType.Whitespace,
                XPathNodeType.SignificantWhitespace => XmlNodeType.SignificantWhitespace,
                XPathNodeType.Comment => XmlNodeType.Comment,
                XPathNodeType.ProcessingInstruction => XmlNodeType.ProcessingInstruction,
                _ => XmlNodeType.None,
            };

        public override bool Read()
        {
            if (_state is ReadState.Closed or ReadState.EndOfFile) return false;
            _attribute = -1; _attributeValue = false;
            IForkEvent? token = input.Read();
            if (token is Node node)
            {
                // Start events have strictly increasing source numbers. Only
                // closing events revisit a number, even across projected gaps.
                End = node.Number <= _newest;
                Position = node;
                _captured = null;
            }
            else if (token is ForkEvent captured)
            {
                End = captured.End;
                Position = captured.Header.Original;
                _captured = captured;
            }
            if (token == null || Position.Kind == XPathNodeType.Root)
            {
                Position = _boundary.Original; _captured = null;
                _state = ReadState.EndOfFile;
                return false;
            }
            if (!End) _newest = Position.Number;
            _state = ReadState.Interactive;
            return true;
        }

        public override void Skip()
        {
            if (ReadState != ReadState.Interactive) return;
            if (!End && Position.Kind == XPathNodeType.Element && !(_captured?.Header.Empty ?? Position.EmptyElement))
            {
                _skipNumber = Position.Number;
                if (input.ReadUntilImmutable(_skipEnd ??= item => (item is Node node
                    ? node.Number : ((ForkEvent)item).Header.Original.Number) == _skipNumber) == null)
                {
                    Position = _boundary.Original; _captured = null;
                    _state = ReadState.EndOfFile;
                    return;
                }
            }
            Read();
        }

        public override string? GetAttribute(string name)
        {
            int saved = _attribute;
            bool value = _attributeValue;
            try { return MoveToAttribute(name) ? Value : null; }
            finally { _attribute = saved; _attributeValue = value; }
        }
        public override string? GetAttribute(string name, string? ns)
        {
            int saved = _attribute;
            bool value = _attributeValue;
            try { return MoveToAttribute(name, ns) ? Value : null; }
            finally { _attribute = saved; _attributeValue = value; }
        }
        public override string GetAttribute(int index)
        {
            int saved = _attribute;
            bool value = _attributeValue;
            try { MoveToAttribute(index); return Value; }
            finally { _attribute = saved; _attributeValue = value; }
        }
        public override bool MoveToAttribute(string name)
        {
            int saved = _attribute;
            bool value = _attributeValue;
            _attributeValue = false;
            for (int i = 0; i < AttributeCount; i++)
            {
                _attribute = i;
                if (Name == name) return true;
            }
            _attribute = saved; _attributeValue = value;
            return false;
        }
        public override bool MoveToAttribute(string name, string? ns)
        {
            int saved = _attribute;
            bool value = _attributeValue;
            _attributeValue = false;
            for (int i = 0; i < AttributeCount; i++)
            {
                _attribute = i;
                if (LocalName == name && NamespaceURI == (ns ?? "")) return true;
            }
            _attribute = saved; _attributeValue = value;
            return false;
        }
        public override void MoveToAttribute(int index)
        {
            if ((uint)index >= AttributeCount) throw new ArgumentOutOfRangeException(nameof(index));
            _attribute = index; _attributeValue = false;
        }
        public override bool MoveToFirstAttribute()
        {
            if (AttributeCount == 0) return false;
            MoveToAttribute(0); return true;
        }
        public override bool MoveToNextAttribute()
        {
            if (_attribute + 1 >= AttributeCount) return false;
            MoveToAttribute(_attribute + 1); return true;
        }
        public override bool MoveToElement()
        {
            if (_attribute < 0) return false;
            _attribute = -1; _attributeValue = false; return true;
        }
        public override bool ReadAttributeValue()
        {
            if (_attribute < 0 || _attributeValue) return false;
            _attributeValue = true; return true;
        }
        public override string? LookupNamespace(string prefix)
        {
            if (prefix == "xml") return "http://www.w3.org/XML/1998/namespace";
            if (prefix == "xmlns") return "http://www.w3.org/2000/xmlns/";
            for (Node? node = Header.Original; node != null; node = node.Parent)
                for (int i = node.Namespaces.Length - 1; i >= 0; i--)
                    if (node.Namespaces[i].Prefix == prefix) return node.Namespaces[i].Uri;
            return prefix.Length == 0 ? "" : null;
        }
        public override void ResolveEntity() => throw new InvalidOperationException("Logical fork events contain no entity references");
        public override void Close()
        {
            _state = ReadState.Closed; Position = _boundary.Original; _captured = null; input.Dispose();
        }
    }
}
