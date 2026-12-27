// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml.XPath;
using Xsl3.XPath31;
using Xsl3.XPath31.Functions;
using Xsl3.Xdm;

namespace Xsl3.Runtime
{
    /// <summary>
    /// Xsl3: run-time support for the XSLT 2.0 rules that QilGenerator.V2 compiles: content of constructed nodes,
    /// simple content, attribute value templates, sequence-type conversion of variables and parameters.
    /// </summary>
    public sealed partial class XsltLibrary
    {
        /// <summary>A sequence that must have at most one item, as a string (empty for an empty sequence).</summary>
        public string X31String(IList<XPathItem> items)
        {
            AtomicValue? a = Sequences.AtomizeOptional(items, "the argument");
            return a?.Value ?? "";
        }

        public XPathNavigator X31NodeItem(XPathItem item, string code) =>
            item as XPathNavigator ?? throw new XdmException(code, "A node is required, but the item is an atomic value");

        public double X31RaiseDouble(string code, string message) => throw new XdmException(code, message);

        /// <summary>A sequence that must be exactly one node.</summary>
        public XPathNavigator X31SingleNode(IList<XPathItem> items, string code) =>
            items.Count == 1 && items[0] is XPathNavigator n ? n : throw new XdmException(code, items.Count == 1 ? "A node is required, but the item is an atomic value" : $"A single node is required, not {items.Count} items");

        /// <summary>
        /// Key values (xsl:key's use, key()'s second argument) as the strings the 1.0 key machinery compares:
        /// the atomised values, encoded so that equal strings are values that are equal by eq (XSLT 3.0 §20.2.2).
        /// Values that equal nothing (NaN) are dropped.
        /// </summary>
        /// <summary>The atomized values as xs:string (a key with a definition in backwards compatible mode).</summary>
        public IList<XPathItem> X31StringValues(IList<XPathItem> values)
        {
            IList<XPathItem> atoms = Sequences.Atomize(values);
            var result = new XPathItem[atoms.Count];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = AtomicValue.OfString(atoms[i].Value);
            }
            return result;
        }

        public IList<XPathItem> X31KeyValues(IList<XPathItem> values, string collation, bool composite)
        {
            // An untyped node atomizes to one string-like value. Encode it directly
            // without allocating the intermediate atomic value and sequence.
            if (!composite && collation == Collation.CodepointUri && values.Count == 1
                && values[0] is XPathNavigator node && Schema.SchemaTypes.TypeOf(node) == null)
            {
                return new List<XPathItem>(1) { NodeKey(node) };
            }

            var result = new List<XPathItem>(values.Count);
            if (composite)
            {
                // One key: the values' key strings, in order (XSLT 3.0 §20.2.1).
                var parts = X31KeyValues(values, collation, composite: false);
                result.Add(AtomicValue.OfString("k" + string.Join("\u0001", parts.Select(p => p.Value))));
                return result;
            }
            Collation? coll = collation == Collation.CodepointUri ? null : KeyCollation(collation);
            foreach (XPathItem item in Sequences.Atomize(values))
            {
                var a = (AtomicValue)item;
                string? key = coll != null && a.Type.Primitive is Primitive.String or Primitive.UntypedAtomic or Primitive.AnyUri
                    ? "c" + System.Convert.ToHexString(coll.KeyBytes(a.Value))
                    : KeyString(a);
                if (key != null)
                {
                    result.Add(AtomicValue.OfString(key));
                }
            }
            return result;
        }

        // Per transform, reuse the immutable atom for frequently repeated
        // short values. Different documents and different value indexes may
        // map to the same slot, so always compare the full lexical value.
        private Xdm.StringValue?[]? _nodeKeys;
        private int _shortKeyCount;

        private Xdm.StringValue NodeKey(XPathNavigator node)
        {
            if (node is Tree.CompactNavigator compact && compact.StoredValueIndex() is int index and >= 0)
            {
                string value = compact.Document._values[index];
                // Defer the 16 KiB table on small inputs. A miss allocates
                // the same key as the ordinary path and retains no navigator.
                if (value.Length > Tree.CompactDocument.Builder.ShortValue ||
                    (_nodeKeys == null && ++_shortKeyCount <= 256))
                    return AtomicValue.OfString(CodepointKeyString(value));
                var keys = _nodeKeys ??= new Xdm.StringValue?[2048];
                ref Xdm.StringValue? slot = ref keys[index & (keys.Length - 1)];
                if (slot is { } hit && value.AsSpan().SequenceEqual(hit.String.AsSpan(1))) return hit;
                return slot = AtomicValue.OfString(CodepointKeyString(value));
            }
            return AtomicValue.OfString(CodepointKeyString(node.Value));
        }

        private readonly Dictionary<string, Collation> _keyCollations = new(System.StringComparer.Ordinal);

        private Collation KeyCollation(string uri)
        {
            if (!_keyCollations.TryGetValue(uri, out Collation? c))
            {
                _keyCollations[uri] = c = Collation.Resolve(uri);
            }
            return c;
        }

        private static string CodepointKeyString(string value) => "s" + value;

        private static string? KeyString(AtomicValue a)
        {
            if (a.Type.IsNumeric)
            {
                double d = Numeric.ToDouble(a);
                return double.IsNaN(d) ? null : "n" + d.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            }
            Primitive p = a.Type.Primitive;
            return a switch
            {
                _ when p is Primitive.String or Primitive.UntypedAtomic or Primitive.AnyUri => CodepointKeyString(a.Value),
                // Dates and times are equal when they are the same instant (timezones normalised).
                DateTimeValue dt => "t" + p + " " + dt.DateTime.ToTimeline(p, 0).ToString(System.Globalization.CultureInfo.InvariantCulture),
                DurationValue d => "d" + d.Duration.Months + " " + d.Duration.Seconds.ToString(System.Globalization.CultureInfo.InvariantCulture),
                // QNames and NOTATIONs are equal by expanded name, whatever their prefixes.
                QNameValue q => "t" + p + " " + q.QName.EQName,
                _ => "t" + p + " " + a.Value,
            };
        }

        /// <summary>An attribute value template's expression: the atomised items joined with single spaces.</summary>
        public string X31AvtString(IList<XPathItem> items)
        {
            if (items.Count == 1 && items[0] is not ArrayItem && !(items[0] is XPathNavigator node && Xsl3.Schema.SchemaTypes.TypeOf(node) != null))
            {
                return Sequences.Atomize(items[0]).Value;
            }
            // XSLT 3.0 §5.6.1: as simple content (§5.7.2), so adjacent text nodes are merged with no separator.
            return X31SimpleContent(items, " ");
        }

        /// <summary>
        /// The items of complex content (XSLT 3.0 §5.7.1): each run of adjacent atomic values becomes one string
        /// with single spaces between the values (empty strings are dropped), and a document node is replaced by
        /// its children. Nodes are returned as they are; the caller copies them.
        /// </summary>
        public IList<XPathItem> X31ContentItems(IList<XPathItem> items)
        {
            if (items.Any(i => i is ArrayItem))
            {
                // Arrays in content are flattened to their members, nodes included (XSLT 3.0 §5.7.1).
                items = Flatten(items);
            }
            var result = new List<XPathItem>(items.Count);
            StringBuilder? run = null;
            void Flush()
            {
                if (run != null)
                {
                    if (run.Length > 0) result.Add(AtomicValue.OfString(run.ToString()));
                    run = null;
                }
            }
            foreach (XPathItem item in items)
            {
                if (item is XPathNavigator nav)
                {
                    Flush();
                    if (nav.NodeType == XPathNodeType.Root)
                    {
                        XPathNavigator child = nav.Clone();
                        if (child.MoveToFirstChild())
                        {
                            do
                            {
                                result.Add(child.Clone());
                            }
                            while (child.MoveToNext());
                        }
                    }
                    else
                    {
                        result.Add(nav);
                    }
                }
                else
                {
                    if (run == null)
                    {
                        run = new StringBuilder();
                    }
                    else
                    {
                        run.Append(' ');
                    }
                    if (item is ArrayItem || item is XPathNavigator node && Xsl3.Schema.SchemaTypes.TypeOf(node) != null)
                    {
                        // An array atomizes to its members' atomized values (XPath 3.1 §2.5.2); a node of a list type
                        // to its items (P6).
                        run.Append(string.Join(" ", Sequences.Atomize(Sequences.One(item)).Select(a => a.Value)));
                    }
                    else if (item is FunctionItem function)
                    {
                        // A map or function in the content of a node (XSLT 3.0 §5.7.1).
                        throw InvalidComplexContent(function);
                    }
                    else
                    {
                        run.Append(Sequences.Atomize(item).Value);
                    }
                }
            }
            Flush();
            return result;
        }

        public bool X31IsArray(XPathItem item) => item is ArrayItem;

        /// <summary>The members of an array, flattened (?*); empty for other items.</summary>
        public IList<XPathItem> X31ArrayMembers(XPathItem item) =>
            item is ArrayItem array ? array.Members.SelectMany(m => m).ToList() : Sequences.Empty;

        private static List<XPathItem> Flatten(IList<XPathItem> items)
        {
            var flat = new List<XPathItem>(items.Count);
            foreach (XPathItem item in items)
            {
                if (item is ArrayItem array)
                {
                    foreach (IList<XPathItem> member in array.Members)
                    {
                        flat.AddRange(Flatten(member));
                    }
                }
                else
                {
                    flat.Add(item);
                }
            }
            return flat;
        }

        /// <summary>Consume one simple-content item while its streamed source is current.</summary>
        public XPathItem X31SimpleContentItem(XPathItem item)
        {
            // Text nodes retain their original adjacency. Every other source item remains a boundary,
            // even when its typed value is empty. Single atoms already represent that boundary, so
            // they need neither an immutable array wrapper nor a second atomization at the join.
            if (item is AtomicValue || item is XPathNavigator
                { NodeType: XPathNodeType.Text or XPathNodeType.Whitespace or XPathNodeType.SignificantWhitespace })
                return item;
            if (item is XPathNavigator node && Xsl3.Schema.SchemaTypes.TypeOf(node) == null)
                return AtomicValue.OfString(node.Value);
            IList<XPathItem> atoms = Sequences.Atomize(Sequences.One(item));
            return atoms.Count == 1 ? atoms[0] : X31Wrap(atoms);
        }

        /// <summary>
        /// Simple content (XSLT 3.0 §5.7.2), for attributes, comments, processing instructions, namespace nodes and
        /// xsl:value-of: adjacent text nodes merge, zero-length text nodes are dropped, every item is atomised, and
        /// the strings are joined with <paramref name="separator"/>.
        /// </summary>
        public string X31SimpleContent(IList<XPathItem> items, string separator)
        {
            var parts = new List<string>(items.Count);
            StringBuilder? text = null;
            foreach (XPathItem item in items)
            {
                if (item is XPathNavigator { NodeType: XPathNodeType.Text or XPathNodeType.Whitespace or XPathNodeType.SignificantWhitespace } t)
                {
                    (text ??= new StringBuilder()).Append(t.Value);
                    continue;
                }
                if (text != null)
                {
                    if (text.Length > 0) parts.Add(text.ToString());
                    text = null;
                }
                if (item is XPathNavigator { NodeType: XPathNodeType.Root or XPathNodeType.Element } container && Xsl3.Schema.SchemaTypes.TypeOf(container) == null)
                {
                    parts.Add(container.Value);
                }
                else if (item is ArrayItem || item is XPathNavigator node && Xsl3.Schema.SchemaTypes.TypeOf(node) != null)
                {
                    // (An array, or a node of a list type (P6), atomizes to any number of values.)
                    foreach (XPathItem atom in Sequences.Atomize(Sequences.One(item)))
                    {
                        parts.Add(atom.Value);
                    }
                }
                else
                {
                    parts.Add(Sequences.Atomize(item).Value);
                }
            }
            if (text != null && text.Length > 0)
            {
                parts.Add(text.ToString());
            }
            return string.Join(separator, parts);
        }

        /// <summary>The function conversion rules to a variable's, parameter's or function's declared type.</summary>
        public IList<XPathItem> X31Coerce(IList<XPathItem> value, double typeId, string errorCode)
        {
            var type = (SequenceTypeTest)Constant((int)typeId);
            if (value is CoercedSequence { Type: var done } && ReferenceEquals(done, type))
            {
                // Already converted to this type (a recursive call passing its parameter on): nothing to check again.
                return value;
            }
            IList<XPathItem> coerced;
            try
            {
                coerced = Unshared(Coercion.CoerceTo(value, type, errorCode, () => "The value"), new[] { value });
            }
            catch (XdmException e) when (e.Code == "FORG0001" && errorCode.StartsWith("XT", System.StringComparison.Ordinal))
            {
                // An untyped value that doesn't cast to the required type: the XSLT conversion's own error (XTTE0570
                // for a variable, XTTE0505 for a function result, ...), not the cast's FORG0001.
                throw new XdmException(errorCode, e.Message);
            }
            if (type.Item is FunctionItemTest { Parameters: not null, ReturnType: not null })
            {
                return coerced;
            }
            // A longer sequence remembers the type it was converted to, so that passing it on costs nothing.
            return coerced.Count >= CoercedSequence.MinimumCount ? new CoercedSequence(coerced, type) : coerced;
        }
        /// <summary>The value, if it is an instance of the type (no conversion is applied); else the error.</summary>
        public IList<XPathItem> X31InstanceCheck(IList<XPathItem> value, double typeId, string errorCode)
        {
            var type = (SequenceTypeTest)Constant((int)typeId);
            return type.Matches(value) ? value : throw new XdmException(errorCode, $"The context item must be {type}, but is {Coercion.Describe(value)}");
        }

        /// <summary>Nothing: the argument is evaluated for its errors (a type check).</summary>
        public IList<XPathItem> X31Discard(IList<XPathItem> value) => Sequences.Empty;

        /// <summary>The text of the built-in template rule for an item that isn't a node: an atomic value's string value.</summary>
        public string X31ItemText(XPathItem item) => item is AtomicValue a ? a.Value : "";

        // ------------------------------------------------------------ xsl:where-populated, xsl:on-empty

        /// <summary>An xsl:on-empty (or xsl:on-non-empty) whose value waits for the rest of its sequence constructor.</summary>
        internal sealed class DeferredItem(bool onEmpty, FunctionItem value) : AtomicValue(AtomicTypes.String)
        {
            public readonly bool OnEmpty = onEmpty;
            public readonly FunctionItem Body = value;

            public override string Value => "";

            public override object ClrValue => "";
        }

        public XPathItem X31Deferred(bool onEmpty, IList<XPathItem> value) => new DeferredItem(onEmpty, (FunctionItem)value[0]);

        /// <summary>
        /// A sequence constructor with xsl:on-empty or xsl:on-non-empty (XSLT 3.0 §8.4.2–3): when the other items are
        /// all vacuous, the values of the xsl:on-empty instructions; otherwise the items, with each xsl:on-non-empty's value
        /// in its place.
        /// </summary>
        public IList<XPathItem> X31OnEmpty(IList<XPathItem> items)
        {
            bool vacuous = true;
            foreach (XPathItem item in items)
            {
                if (item is not DeferredItem && !IsVacuous(item))
                {
                    vacuous = false;
                    break;
                }
            }
            var result = new List<XPathItem>();
            bool replace = vacuous && items.Any(item => item is DeferredItem { OnEmpty: true });
            foreach (XPathItem item in items)
            {
                if (item is DeferredItem deferred)
                {
                    if (deferred.OnEmpty == vacuous)
                    {
                        result.AddRange(CallFunction(deferred.Body));
                    }
                }
                else if (!replace)
                {
                    result.Add(item);
                }
            }
            return result;
        }

        /// <summary>Whether a sequence has only vacuous items (XSLT 3.0 §8.4.2): zero-length strings and text nodes, documents without children, empty arrays.</summary>
        public bool X31Vacuous(IList<XPathItem> items)
        {
            foreach (XPathItem item in items)
            {
                if (!IsVacuous(item))
                {
                    return false;
                }
            }
            return true;
        }

        private static bool IsVacuous(XPathItem item) => item switch
        {
            XPathNavigator n => n.NodeType switch
            {
                XPathNodeType.Text or XPathNodeType.Whitespace or XPathNodeType.SignificantWhitespace => n.Value.Length == 0,
                XPathNodeType.Root => !n.HasChildren,
                _ => false,
            },
            ArrayItem a => a.Members.All(m => m.All(IsVacuous)),
            FunctionItem => false,
            AtomicValue v => v.Type.Primitive is Primitive.String or Primitive.UntypedAtomic && v.Value.Length == 0,
            _ => false,
        };

        // Deemed empty (XSLT 3.0 §8.4.1): a document or element without children, another node whose string value is
        // "", an atomic value that is "" as a string, an empty map, an array whose members' items are all deemed empty.
        private static bool DeemedEmpty(XPathItem item) => item switch
        {
            XPathNavigator { NodeType: XPathNodeType.Element or XPathNodeType.Root } n => !n.HasChildren,
            XPathNavigator { NodeType: XPathNodeType.Namespace } => false,
            XPathNavigator n => n.Value.Length == 0,
            ArrayItem a => a.Members.All(m => m.All(DeemedEmpty)),
            MapItem m => m.Count == 0,
            FunctionItem => false,
            AtomicValue v => v.Value.Length == 0,
            _ => false,
        };

        /// <summary>xsl:where-populated: the items without those deemed empty (also elements without children).</summary>
        public IList<XPathItem> X31Populated(IList<XPathItem> items)
        {
            var result = new List<XPathItem>(items.Count);
            foreach (XPathItem item in items)
            {
                if (!DeemedEmpty(item))
                {
                    result.Add(item is XPathNavigator n ? n.Clone() : item);
                }
            }
            return result;
        }

        // ------------------------------------------------------------ xsl:result-document

        /// <summary>
        /// Writes a secondary result (XSLT 3.0 §25.1). An empty href means the principal result: the document's
        /// children are returned to become part of it.
        /// </summary>
        public IList<XPathItem> X31ResultDocument(string href, IList<XPathItem> document, string baseUri, double formatId, string formatName,
            double formatsId, string parameters, double namesId, IList<XPathItem> callerFrame)
        {
            CheckResultOutputState(callerFrame);
            bool raw = parameters.Contains("#raw" + SerializationParameters.NameEnd, System.StringComparison.Ordinal);
            var doc = raw ? null! : (XPathNavigator)document[0];
            var (settings, extras, text) = ResultSerialization(baseUri, formatId, formatName, formatsId, parameters, namesId);
            if (href.Length == 0)
            {
                return _runtime.ForkPrincipal is { } fork ? fork(document, settings, extras, raw)
                    : WritePrincipalResult(XmlQueryRuntime.Principal, document, settings, extras, raw);
            }
            var (uri, output) = OpenSecondaryResult(href, baseUri, settings, extras, text);
            // The file is closed whatever happens, so an error caught by xsl:try doesn't leave it open.
            try
            {
                if (raw)
                {
                    if (extras?.RawMethod is "json" or "adaptive")
                    {
                        ItemSerializer.Write(document, extras, output);
                    }
                    else
                    {
                        System.Xml.XmlWriterSettings s = settings.Clone();
                        s.CloseOutput = false;
                        ItemSerializer.WriteSequence(document, s, extras ?? new OutputExtras(), ws => System.Xml.XmlWriter.Create(EmptyTagFilter.Wrap(output, ws, extras), ws));
                    }
                    output.Dispose();
                    return Sequences.Empty;
                }
                if (!text && XmlQueryRuntime.ResultTreeHandler is { } treeHandler)
                {
                    XPathNavigator resultTree = Xsl3.Schema.NodeValidator.Preserve(doc, copyNamespaces: true);
                    ((Xsl3.Tree.CompactNavigator)resultTree).Document.SetResultUri(uri);
                    treeHandler(uri, resultTree);
                }
                settings.CloseOutput = true;
                using (System.Xml.XmlWriter w = PrincipalResult.Create(s => System.Xml.XmlWriter.Create(EmptyTagFilter.Wrap(output, s, extras), s), settings, extras))
                {
                    if (text) w.WriteString(doc.Value);
                    else WriteChildren(w, doc);
                    w.Flush();
                }
            }
            finally
            {
                output.Dispose();
            }
            return Sequences.Empty;
        }

        private static void CheckResultOutputState(IList<XPathItem> callerFrame)
        {
            if (callerFrame.Count != 0 && ((TunnelFrame)callerFrame[0]).Find(OutputEntry, "") is { } callerOutput && callerOutput.ParamValue[0].Value == TemporaryOutput)
            {
                // In a template called from a function body or the content of a variable or parameter (XSLT 3.0 §25.2).
                throw new XdmException("XTDE1480", "xsl:result-document can't be evaluated while a temporary tree or a function result is being constructed");
            }
        }

        private (System.Xml.XmlWriterSettings Settings, OutputExtras? Extras, bool Text) ResultSerialization(
            string baseUri, double formatId, string formatName, double formatsId, string parameters, double namesId)
        {
            XsltNameContext names = (XsltNameContext)Constant((int)namesId);
            var format = (ResultFormat)Constant((int)formatId);
            if (formatName.Length > 0)
            {
                var (ns, local) = names.Resolve(formatName, "", "XTDE1460");
                var formats = (Dictionary<(string, string), ResultFormat>)Constant((int)formatsId);
                if (!formats.TryGetValue((ns, local), out format!))
                {
                    throw new XdmException("XTDE1460", $"There is no output definition named '{formatName}'");
                }
            }
            var result = SerializationParameters.Apply(format, parameters, names, uri =>
            {
                // A parameter-document is read like a document fn:doc reads, relative to the static base URI.
                System.Xml.XmlResolver resolver = _runtime.Documents.TrackResolver(_runtime.ExternalContext.DataSources)!;
                System.Uri absolute = resolver.ResolveUri(baseUri.Length == 0 ? null : resolver.ResolveUri(null, baseUri), uri);
                if (resolver.GetEntity(absolute, null, typeof(System.IO.Stream)) is not System.IO.Stream stream)
                    throw new XdmException("SEPM0017", $"The serialization parameter document '{uri}' can't be read");
                try { return System.Xml.XmlReader.Create(stream, new System.Xml.XmlReaderSettings { CloseInput = true }, absolute.AbsoluteUri); }
                catch
                {
                    try { stream.Dispose(); } catch (Exception) { }
                    throw;
                }
            });
            // XML-only root constraints do not apply after the text method flattens the tree.
            if (result.Text && result.Extras != null) result.Extras.SingleRoot = false;
            return result;
        }

        private (string Uri, System.IO.TextWriter Writer) OpenSecondaryResult(string href, string baseUri,
            System.Xml.XmlWriterSettings settings, OutputExtras? extras, bool text)
        {
            string uri = X31OutputUri(href, baseUri);
            _runtime.Documents.ClaimWrite(uri);
            System.Func<string, string, System.IO.TextWriter>? handler = XmlQueryRuntime.ResultDocumentHandler;
            System.Func<string, System.IO.Stream>? opener = XmlQueryRuntime.ResultDocumentOpener;
            if (handler == null && opener == null)
            {
                throw new XdmException("XTDE1480", $"Secondary results are not enabled (XsltSettings.EnableResultDocument); can't write {uri}");
            }
            System.IO.TextWriter output = handler != null
                ? handler(uri, extras?.RawMethod is "json" or "adaptive" ? extras.RawMethod : text ? "text" : settings.OutputMethod.ToString().ToLowerInvariant())
                : new System.IO.StreamWriter(Open(opener!, uri), settings.Encoding);
            return (uri, output);
        }

        // A secondary result's file: a file system failure is the error of a result that can't be written.
        private static System.IO.Stream Open(System.Func<string, System.IO.Stream> opener, string uri)
        {
            try
            {
                return opener(uri);
            }
            catch (System.Exception e) when (e is System.IO.IOException or System.UnauthorizedAccessException)
            {
                throw new XdmException("XTDE1480", $"The secondary result {uri} can't be written: {e.Message}");
            }
        }

        private static void WriteChildren(System.Xml.XmlWriter w, XPathNavigator doc)
        {
            XPathNavigator child = doc.Clone();
            if (child.MoveToFirstChild())
            {
                do
                {
                    w.WriteNode(child, defattr: true);
                }
                while (child.MoveToNext());
            }
        }

        // ------------------------------------------------------------ xsl:number

        public XPathItem X31IntegerItem(double value) => AtomicValue.OfInteger(new System.Numerics.BigInteger(value));

        /// <summary>
        /// xsl:number's formatting (XSLT 3.0 §12.4): the format string is split into format tokens and the
        /// separators between them; the nth number uses the nth token (the last one again when there are fewer
        /// tokens) and the separator before it. Each number is formatted as format-integer formats it.
        /// </summary>
        /// <summary>
        /// xsl:number value="…" with backwards-compatible behaviour (XSLT 3.0 §12.1): the first item as fn:number has it;
        /// a value that isn't a non-negative finite number is written as a string (NaN, Infinity).
        /// </summary>
        public string X31CompatNumberFormat(IList<XPathItem> values, string format, string groupingSeparator, string groupingSize, string ordinal, string lang, string startAt)
        {
            AtomicValue n = (AtomicValue)X31CompatNumeric(values)[0];
            double d = n.ValueAsDouble;
            if (double.IsNaN(d) || double.IsInfinity(d) || d < 0)
            {
                return double.IsNaN(d) ? "NaN" : d > 0 ? "Infinity" : double.IsInfinity(d) ? "-Infinity" : Lexical.DoubleToString(d);
            }
            return X31NumberFormat(Sequences.One(n), format, groupingSeparator, groupingSize, ordinal, lang, startAt);
        }

        public string X31NumberFormat(IList<XPathItem> values, string format, string groupingSeparator, string groupingSize, string ordinal, string lang, string startAt)
        {
            if (lang.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(lang, "^[a-zA-Z]{1,8}(-[a-zA-Z0-9]{1,8})*$"))
            {
                throw new XdmException("XTDE0030", $"xsl:number: lang=\"{lang}\" is not a language code");
            }
            var numbers = new List<System.Numerics.BigInteger>();
            foreach (XPathItem item in Sequences.Atomize(values))
            {
                var a = (AtomicValue)item;
                if (a is IntegerValue { Integer.Sign: >= 0 } integer)
                {
                    // Integers beyond a double's precision stay exact.
                    numbers.Add(integer.Integer);
                    continue;
                }
                double d = a.Type.IsNumeric ? Numeric.ToDouble(a) : ToNumber(a);
                if (double.IsNaN(d) || double.IsInfinity(d) || d < 0)
                {
                    // XSLT 2.0: a value that isn't a non-negative integer is a dynamic error.
                    throw new XdmException("XTDE0980", $"xsl:number can't format {a.Value}: the value must be a non-negative integer");
                }
                numbers.Add(new System.Numerics.BigInteger(System.Math.Floor(d + 0.5))); // rounded as fn:round rounds
            }

            if (startAt.Length > 0)
            {
                // start-at (XSLT 3.0 §12.1): the numbers are re-based, the last integer serving for the rest.
                if (!System.Text.RegularExpressions.Regex.IsMatch(startAt, @"^\s*-?[0-9]+(\s+-?[0-9]+)*\s*$"))
                {
                    throw new XdmException("XTDE0030", $"xsl:number: start-at=\"{startAt}\" is not a list of integers");
                }
                string[] starts = startAt.Split((char[]?)null, System.StringSplitOptions.RemoveEmptyEntries);
                for (int s = 0; s < numbers.Count; s++)
                {
                    numbers[s] += System.Numerics.BigInteger.Parse(starts[System.Math.Min(s, starts.Length - 1)], System.Globalization.CultureInfo.InvariantCulture) - 1;
                }
            }

            // Split the format into prefix, tokens and separators.
            var tokens = new List<string>();
            var separators = new List<string>();
            int i = 0;
            string prefix = ReadNonAlphanumeric(format, ref i);
            while (i < format.Length)
            {
                tokens.Add(ReadAlphanumeric(format, ref i));
                string sep = ReadNonAlphanumeric(format, ref i);
                separators.Add(sep);
            }
            string suffix = "";
            if (tokens.Count > 0 && separators.Count == tokens.Count)
            {
                suffix = separators[^1];
                separators.RemoveAt(separators.Count - 1);
            }
            if (tokens.Count == 0)
            {
                // No format token: "1", with the format as both prefix and suffix.
                tokens.Add("1");
                suffix = prefix;
            }

            var sb = new StringBuilder(prefix);
            for (int n = 0; n < numbers.Count; n++)
            {
                if (n > 0)
                {
                    sb.Append(separators.Count == 0 ? "." : separators[System.Math.Min(n - 1, separators.Count - 1)]);
                }
                string token = tokens[System.Math.Min(n, tokens.Count - 1)];
                sb.Append(FormatNumberToken(numbers[n], token, groupingSeparator, groupingSize, ordinal, lang));
            }
            sb.Append(suffix);
            return sb.ToString();
        }

        private static string FormatNumberToken(System.Numerics.BigInteger n, string token, string groupingSeparator, string groupingSize, string ordinal, string lang)
        {
            string picture = token;
            if (groupingSeparator.Length > 0 && int.TryParse(groupingSize, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int size) && size > 0)
            {
                // A decimal token gets the grouping: build a picture with separators every `size` digits.
                IntegerFormatter plain;
                try
                {
                    plain = new IntegerFormatter(token, "XTDE0030");
                }
                catch (XdmException)
                {
                    plain = new IntegerFormatter("1");
                }
                if (plain.IsDecimal)
                {
                    string digits = plain.Format(n);
                    var grouped = new StringBuilder();
                    for (int i = 0; i < digits.Length; i++)
                    {
                        if (i > 0 && (digits.Length - i) % size == 0) grouped.Append(groupingSeparator);
                        grouped.Append(digits[i]);
                    }
                    return grouped.ToString();
                }
            }
            string modifier = ordinal.Length > 0 && ordinal != "no" ? ";o" : "";
            try
            {
                return new IntegerFormatter(picture + modifier, "XTDE0030", allowEmpty: true).Format(n, lang.Length > 0 ? lang : null);
            }
            catch (XdmException)
            {
                // An unrecognised token formats as "1" does.
                return new IntegerFormatter("1" + modifier).Format(n);
            }
        }

        private static string ReadAlphanumeric(string s, ref int i)
        {
            int start = i;
            while (i < s.Length && (char.IsLetterOrDigit(s, i) || char.GetUnicodeCategory(s, i) is System.Globalization.UnicodeCategory.OtherNumber or System.Globalization.UnicodeCategory.LetterNumber))
            {
                i += char.IsSurrogatePair(s, i) ? 2 : 1;
            }
            return s[start..i];
        }

        private static string ReadNonAlphanumeric(string s, ref int i)
        {
            int start = i;
            while (i < s.Length && !(char.IsLetterOrDigit(s, i) || char.GetUnicodeCategory(s, i) is System.Globalization.UnicodeCategory.OtherNumber or System.Globalization.UnicodeCategory.LetterNumber))
            {
                i += char.IsSurrogatePair(s, i) ? 2 : 1;
            }
            return s[start..i];
        }

        // ------------------------------------------------------------ tunnel parameters

        /// <summary>The tunnel parameters of a call: an immutable list of name/value frames.</summary>
        internal sealed class TunnelFrame : AtomicValue
        {
            public TunnelFrame(TunnelFrame? outer, string ns, string local, IList<XPathItem> value) : base(AtomicTypes.String)
            {
                Outer = outer;
                Ns = ns;
                Local = local;
                ParamValue = value;
            }

            public TunnelFrame? Outer { get; }

            public string Ns { get; }

            public string Local { get; }

            public IList<XPathItem> ParamValue { get; }

            public override string Value => "";

            public override object ClrValue => this;

            public TunnelFrame? Find(string ns, string local)
            {
                for (TunnelFrame? f = this; f != null; f = f.Outer)
                {
                    if (f.Local == local && f.Ns == ns) return f;
                }
                return null;
            }
        }

        // The value is copied: QIL may pass it in a list it reuses (navigators are cloned for the same reason).
        public IList<XPathItem> X31TunnelAdd(IList<XPathItem> frame, string ns, string local, IList<XPathItem> value) =>
            new XPathItem[] { new TunnelFrame(frame.Count == 0 ? null : (TunnelFrame)frame[0], ns, local, CopyItems(value)) };

        private static XPathItem[] CopyItems(IList<XPathItem> items)
        {
            var copy = new XPathItem[items.Count];
            for (int i = 0; i < copy.Length; i++)
            {
                copy[i] = items[i] is XPathNavigator n ? n.Clone() : items[i];
            }
            return copy;
        }

        public bool X31TunnelHas(IList<XPathItem> frame, string ns, string local) =>
            frame.Count != 0 && ((TunnelFrame)frame[0]).Find(ns, local) != null;

        /// <summary>
        /// A result document's URI: its href resolved against the base output URI (or, without one, the static base
        /// URI); the base output URI itself for the principal result (href="").
        /// </summary>
        public string X31OutputUri(string href, string staticBaseUri)
        {
            string? baseUri = XmlQueryRuntime.BaseOutputUri ?? (staticBaseUri.Length == 0 ? null : staticBaseUri);
            if (href.Length == 0)
            {
                return XmlQueryRuntime.BaseOutputUri ?? "";
            }
            return UriReference.IsAbsolute(href) || baseUri == null || !UriReference.IsAbsolute(baseUri) ? href : UriReference.Resolve(href, baseUri);
        }

        // The current template rule travels with the tunnel parameters too, for xsl:next-match in a named template.
        private const string RuleEntry = "\u0001xsl3-rule";
        internal const double AbsentTemplateRule = -1;

        /// <summary>The tunnel frame with template rule <paramref name="rule"/> as the current template rule.</summary>
        public IList<XPathItem> X31TunnelSetRule(IList<XPathItem> frame, double rule) =>
            new XPathItem[] { new TunnelFrame(frame.Count == 0 ? null : (TunnelFrame)frame[0], RuleEntry, "", Sequences.One(AtomicValue.OfDouble(rule))) };

        /// <summary>The current template rule a tunnel frame carries, or -1 (absent).</summary>
        public double X31TunnelRule(IList<XPathItem> frame) =>
            frame.Count != 0 && ((TunnelFrame)frame[0]).Find(RuleEntry, "") is { } entry ? Numeric.ToDouble((AtomicValue)entry.ParamValue[0]) : AbsentTemplateRule;

        // The current captured substrings travel with the tunnel parameters into called templates (XSLT 3.0 §5.4.4):
        // the xsl:analyze-string segment, or none.
        private const string MatchEntry = "\u0001xsl3-match";

        /// <summary>The tunnel frame with <paramref name="segment"/>'s captured substrings as the current ones.</summary>
        public IList<XPathItem> X31TunnelSetMatch(IList<XPathItem> frame, XPathItem segment) =>
            new XPathItem[] { new TunnelFrame(frame.Count == 0 ? null : (TunnelFrame)frame[0], MatchEntry, "", Sequences.One(segment)) };

        /// <summary>The tunnel frame with no current captured substrings.</summary>
        public IList<XPathItem> X31TunnelClearMatch(IList<XPathItem> frame) =>
            frame.Count == 0 || ((TunnelFrame)frame[0]).Find(MatchEntry, "") == null
                ? frame
                : new XPathItem[] { new TunnelFrame((TunnelFrame)frame[0], MatchEntry, "", Sequences.Empty) };

        /// <summary>regex-group() in a template called from xsl:matching-substring: from the tunnel frame.</summary>
        public XPathItem X31TunnelGroup(IList<XPathItem> frame, IList<XPathItem> n) =>
            frame.Count != 0 && ((TunnelFrame)frame[0]).Find(MatchEntry, "") is { ParamValue.Count: 1 } entry
                ? X31SegmentGroup(entry.ParamValue[0], n)
                : AtomicValue.OfString("");

        // The current group and grouping key travel with the tunnel parameters into templates called from
        // xsl:for-each-group (xsl:call-template keeps them, XSLT 3.0 §14.2.1).
        private const string GroupEntry = "\u0001xsl3-group";

        /// <summary>The tunnel frame with <paramref name="group"/> as the current group (with no grouping key, for group-starting-with and group-ending-with).</summary>
        public IList<XPathItem> X31TunnelSetGroup(IList<XPathItem> frame, XPathItem group, bool noKey) =>
            new XPathItem[] { new TunnelFrame(frame.Count == 0 ? null : (TunnelFrame)frame[0], GroupEntry, "", new XPathItem[] { group, AtomicValue.OfBoolean(noKey) }) };

        /// <summary>Invocations within a declared-streamable construct clear the current group (§14.2.1).</summary>
        public IList<XPathItem> X31TunnelClearGroup(IList<XPathItem> frame) =>
            frame.Count == 0 || ((TunnelFrame)frame[0]).Find(GroupEntry, "") == null
                ? frame : new XPathItem[] { new TunnelFrame((TunnelFrame)frame[0], GroupEntry, "", Sequences.Empty) };

        /// <summary>current-group() in a template called from xsl:for-each-group: from the tunnel frame (XTDE1061 when there is none).</summary>
        public IList<XPathItem> X31TunnelCurrentGroup(IList<XPathItem> frame) =>
            frame.Count != 0 && ((TunnelFrame)frame[0]).Find(GroupEntry, "") is { ParamValue.Count: 2 } entry
                ? X31GroupMembers(entry.ParamValue[0])
                : throw new XdmException("XTDE1061", "current-group() is absent");

        /// <summary>current-grouping-key() in a template called from xsl:for-each-group (XTDE1071 when there is none).</summary>
        public IList<XPathItem> X31TunnelCurrentGroupingKey(IList<XPathItem> frame) =>
            frame.Count != 0 && ((TunnelFrame)frame[0]).Find(GroupEntry, "") is { ParamValue.Count: 2 } entry && entry.ParamValue[1] is AtomicValue { Value: "false" }
                ? X31GroupKey(entry.ParamValue[0])
                : throw new XdmException("XTDE1071", "current-grouping-key() is absent");

        // The current output URI travels with the tunnel parameters, set by xsl:result-document.
        private const string OutputEntry = "\u0001xsl3-output";

        /// <summary>The tunnel frame with <paramref name="uri"/> as the current output URI.</summary>
        public IList<XPathItem> X31TunnelSetOutput(IList<XPathItem> frame, string uri) =>
            new XPathItem[] { new TunnelFrame(frame.Count == 0 ? null : (TunnelFrame)frame[0], OutputEntry, "", Sequences.One(AtomicValue.OfString(uri))) };

        /// <summary>The current output URI of templates called in temporary output state (XSLT 3.0 §25.2).</summary>
        internal const string TemporaryOutput = "\u0001xsl3-temporary";

        /// <summary>current-output-uri() (XSLT 3.0 §20.5.2): the result document's URI, else the base output URI.</summary>
        public IList<XPathItem> X31CurrentOutputUri(IList<XPathItem> frame)
        {
            string? uri = frame.Count != 0 && ((TunnelFrame)frame[0]).Find(OutputEntry, "") is { } entry ? entry.ParamValue[0].Value : XmlQueryRuntime.BaseOutputUri;
            return string.IsNullOrEmpty(uri) || uri == TemporaryOutput ? Sequences.Empty : Sequences.One(new StringValue(AtomicTypes.AnyUri, uri));
        }

        public IList<XPathItem> X31TunnelGet(IList<XPathItem> frame, string ns, string local) =>
            frame.Count == 0 ? Sequences.Empty : ((TunnelFrame)frame[0]).Find(ns, local)?.ParamValue ?? Sequences.Empty;

        // The current mode travels with the tunnel parameters, as an entry of this namespace whose local name is the
        // mode, for mode="#current" where the template's mode isn't known when it's compiled (XSLT 3.0 §6.6).
        private const string ModeEntry = "\u0001xsl3-mode";

        /// <summary>The tunnel frame with <paramref name="mode"/> as the current mode.</summary>
        public IList<XPathItem> X31TunnelSetMode(IList<XPathItem> frame, string mode)
        {
            var head = frame.Count == 0 ? null : (TunnelFrame)frame[0];
            if (head?.Ns == ModeEntry)
            {
                return head.Local == mode ? frame : new XPathItem[] { new TunnelFrame(head.Outer, ModeEntry, mode, Sequences.Empty) };
            }
            return new XPathItem[] { new TunnelFrame(head, ModeEntry, mode, Sequences.Empty) };
        }

        /// <summary>The current mode a tunnel frame carries, or null.</summary>
        public string X31TunnelMode(IList<XPathItem> frame)
        {
            for (var f = frame.Count == 0 ? null : (TunnelFrame)frame[0]; f != null; f = f.Outer)
            {
                if (f.Ns == ModeEntry) return f.Local;
            }
            return "\u0002";
        }
    }
}
