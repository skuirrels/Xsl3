// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.XPath;
using Xsl3.Xdm;

namespace Xsl3.Runtime
{
    /// <summary>
    /// Xsl3: the json and adaptive output methods (Serialization 3.1 §10, §11), which serialize the raw result
    /// sequence (maps, arrays, atomic values and nodes) rather than a tree.
    /// </summary>
    internal static class ItemSerializer
    {
        public static void Write(IList<XPathItem> items, OutputExtras extras, TextWriter output)
        {
            var sb = new StringBuilder();
            if (extras.RawMethod == "json")
            {
                if (items.Count > 1)
                {
                    throw new XdmException("SERE0023", $"The json output method can't serialize a sequence of {items.Count} items");
                }
                Json(sb, items.Count == 0 ? null : items[0], extras, 0);
                // Write the completed builder in chunks. Normalization needs the
                // whole string, and custom writers may override only Write(string).
                if (extras.Normalization == null &&
                    (output.GetType() == typeof(StreamWriter) || output.GetType() == typeof(StringWriter)))
                {
                    output.Write(sb);
                    return;
                }
            }
            else
            {
                string separator = extras.ItemSeparator ?? "\n";
                for (int i = 0; i < items.Count; i++)
                {
                    if (i > 0)
                    {
                        sb.Append(separator);
                    }
                    Adaptive(sb, items[i], top: true, extras);
                }
            }
            output.Write(extras.Normalization is NormalizationForm form ? sb.ToString().Normalize(form) : sb.ToString());
        }

        /// <summary>
        /// Sequence normalization with item-separator (Serialization 3.1 §2), for the xml, html, xhtml and text
        /// methods: the items, written with the separator between them.
        /// </summary>
        public static void WriteSequence(IList<XPathItem> items, XmlWriterSettings settings, OutputExtras extras, System.Func<XmlWriterSettings, XmlWriter> factory)
        {
            OutputExtras plain = extras.Clone();
            plain.RawMethod = null;
            XmlWriterSettings s = settings.Clone();
            s.ConformanceLevel = ConformanceLevel.Fragment;
            if (extras.ItemSeparator is { } separator && separator.AsSpan().IndexOfAny('\r', '\n') >= 0)
            {
                // The separator is written as it is: its newline isn't replaced by the platform's (\r\n on Windows).
                s.NewLineHandling = NewLineHandling.None;
            }
            using XmlWriter w = PrincipalResult.Create(factory, s, plain);
            for (int i = 0; i < items.Count; i++)
            {
                // Without a separator, adjacent atomic values are separated by a space.
                if (i > 0 && (extras.ItemSeparator != null || items[i] is not XPathNavigator && items[i - 1] is not XPathNavigator))
                {
                    w.WriteString(extras.ItemSeparator ?? " ");
                }
                switch (items[i])
                {
                    case XPathNavigator { NodeType: XPathNodeType.Attribute or XPathNodeType.Namespace } n:
                        throw new XdmException("SENR0001", $"An {n.NodeType.ToString().ToLowerInvariant()} node can't be serialized on its own");
                    case XPathNavigator { NodeType: XPathNodeType.Root } doc:
                        XPathNavigator child = doc.Clone();
                        if (child.MoveToFirstChild())
                        {
                            do
                            {
                                w.WriteNode(child, defattr: true);
                            }
                            while (child.MoveToNext());
                        }
                        break;
                    case XPathNavigator node:
                        w.WriteNode(node, defattr: true);
                        break;
                    case FunctionItem f:
                        throw new XdmException("SENR0001", $"{f.Describe()} can't be serialized with this method");
                    case var item:
                        w.WriteString(item.Value);
                        break;
                }
            }
            w.Flush();
        }

        /// <summary>
        /// The characters an encoding lacks as escapes (Serialization 3.1 §10, §11): \uXXXX in JSON, character
        /// references in the adaptive method's output.
        /// </summary>
        public static string EscapeUnencodable(string text, Encoding encoding, bool json)
        {
            if (encoding.CodePage is 65001 or 1200 or 1201 or 12000 or 12001)
            {
                return text;
            }
            Encoding strict = Encoding.GetEncoding(encoding.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            StringBuilder? sb = null;
            for (int i = 0; i < text.Length; i++)
            {
                int width = char.IsSurrogatePair(text, i) ? 2 : 1;
                bool encodable = text[i] < 0x80;
                if (!encodable)
                {
                    try
                    {
                        strict.GetByteCount(text.AsSpan(i, width));
                        encodable = true;
                    }
                    catch (EncoderFallbackException)
                    {
                    }
                }
                if (encodable)
                {
                    sb?.Append(text, i, width);
                }
                else
                {
                    sb ??= new StringBuilder(text, 0, i, text.Length + 16);
                    if (json)
                    {
                        for (int k = 0; k < width; k++)
                        {
                            sb.Append("\\u").Append(((int)text[i + k]).ToString("X4", CultureInfo.InvariantCulture));
                        }
                    }
                    else
                    {
                        sb.Append("&#x").Append(char.ConvertToUtf32(text, i).ToString("X", CultureInfo.InvariantCulture)).Append(';');
                    }
                }
                i += width - 1;
            }
            return sb?.ToString() ?? text;
        }

        // ------------------------------------------------------------ json

        private static void Json(StringBuilder sb, XPathItem? item, OutputExtras extras, int depth)
        {
            switch (item)
            {
                case null:
                    sb.Append("null");
                    break;
                case MapItem map:
                {
                    sb.Append('{');
                    // String keys are already unique by their serialized names. Mixed
                    // keys (for example, 1 and "1") still need the serialization check.
                    var seen = extras.AllowDuplicateNames || map.HasOnlyStringKeys
                        ? null : new HashSet<string>(System.StringComparer.Ordinal);
                    bool first = true;
                    foreach (var (key, value, _) in map.SerializationEntries)
                    {
                        string name = key.Value;
                        if (seen != null && !seen.Add(name))
                        {
                            throw new XdmException("SERE0022", $"The map has two keys that serialize as \"{name}\"");
                        }
                        if (!first)
                        {
                            sb.Append(',');
                        }
                        first = false;
                        Indent(sb, extras, depth + 1);
                        JsonString(sb, name, extras.CharacterMap);
                        sb.Append(extras.Indent ? ": " : ":");
                        Json(sb, Single(value), extras, depth + 1);
                    }
                    if (!first)
                    {
                        Indent(sb, extras, depth);
                    }
                    sb.Append('}');
                    break;
                }
                case ArrayItem array:
                {
                    sb.Append('[');
                    for (int i = 0; i < array.Count; i++)
                    {
                        if (i > 0)
                        {
                            sb.Append(',');
                        }
                        Indent(sb, extras, depth + 1);
                        Json(sb, Single(array.Members[i]), extras, depth + 1);
                    }
                    if (array.Count > 0)
                    {
                        Indent(sb, extras, depth);
                    }
                    sb.Append(']');
                    break;
                }
                case FunctionItem f:
                    throw new XdmException("SERE0021", $"The json output method can't serialize {f.Describe()}");
                case XPathNavigator node:
                    JsonString(sb, extras.JsonNodeOutputMethod switch
                    {
                        "text" => node.Value,
                        "html" or "xhtml" => NodeAsHtml(node, extras.JsonNodeOutputMethod == "xhtml"),
                        _ => NodeAsXml(node),
                    }, extras.CharacterMap);
                    break;
                case IntegerValue integer:
                    JsonNumber(sb, integer.Integer, null);
                    break;
                case DecimalValue dec:
                    JsonNumber(sb, dec.Decimal, Lexical.DecimalFormat);
                    break;
                case AtomicValue a:
                    switch (a.Type.Primitive)
                    {
                        case Primitive.Boolean:
                            sb.Append(a.Value == "true" ? "true" : "false");
                            break;
                        case Primitive.Double or Primitive.Float or Primitive.Decimal or Primitive.Integer:
                            string number = a.Value;
                            if (number is "NaN" or "INF" or "-INF")
                            {
                                throw new XdmException("SERE0020", $"The json output method can't serialize the number {number}");
                            }
                            sb.Append(number);
                            break;
                        default:
                            JsonString(sb, a.Value, extras.CharacterMap);
                            break;
                    }
                    break;
                default:
                    JsonString(sb, item.Value, extras.CharacterMap);
                    break;
            }
        }

        // Keep the stack buffer out of the recursive Json frame. Decimal fits
        // including sign and point, whereas XPath integers can be arbitrarily large.
        private static void JsonNumber<T>(StringBuilder sb, T number, string? format) where T : struct, System.ISpanFormattable
        {
            System.Span<char> buffer = stackalloc char[32];
            if (number.TryFormat(buffer, out int written, format, InvariantNumberFormat.Info))
                sb.Append(buffer[..written]);
            else
                sb.Append(number.ToString(format, InvariantNumberFormat.Info));
        }

        // A map entry's value or an array member: one item, or null for none (SERE0023 for more).
        private static XPathItem? Single(IList<XPathItem> value) => value.Count switch
        {
            0 => null,
            1 => value[0],
            _ => throw new XdmException("SERE0023", $"The json output method can't serialize a sequence of {value.Count} items"),
        };

        private static void Indent(StringBuilder sb, OutputExtras extras, int depth)
        {
            if (extras.Indent)
            {
                sb.Append('\n').Append(' ', 2 * depth);
            }
        }

        // A character map's characters are written as their strings, unescaped (Serialization 3.1 §11).
        private static void JsonString(StringBuilder sb, string s, IReadOnlyDictionary<int, string>? map)
        {
            sb.Append('"');
            int start = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (map != null && map.TryGetValue(c, out string? replacement))
                {
                    sb.Append(s, start, i - start).Append(replacement);
                    start = i + 1;
                    continue;
                }
                if (c >= ' ' && c is not ('"' or '\\' or '/' or >= '\u007f' and <= '\u009f'))
                    continue;

                sb.Append(s, start, i - start);
                start = i + 1;
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '/': sb.Append("\\/"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        sb.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                        break;
                }
            }
            sb.Append(s, start, s.Length - start);
            sb.Append('"');
        }

        // ------------------------------------------------------------ adaptive

        // The character map applies to strings and to nodes, which are serialized with the xml method (§11).
        private static void Adaptive(StringBuilder sb, XPathItem item, bool top, OutputExtras extras)
        {
            IReadOnlyDictionary<int, string>? characterMap = extras.CharacterMap;
            switch (item)
            {
                case MapItem map:
                {
                    sb.Append("map{");
                    bool first = true;
                    foreach (var (key, value) in map.Entries)
                    {
                        if (!first)
                        {
                            sb.Append(',');
                        }
                        first = false;
                        Adaptive(sb, key, top: false, extras);
                        sb.Append(':');
                        AdaptiveSequence(sb, value, extras);
                    }
                    sb.Append('}');
                    break;
                }
                case ArrayItem array:
                    sb.Append('[');
                    for (int i = 0; i < array.Count; i++)
                    {
                        if (i > 0)
                        {
                            sb.Append(',');
                        }
                        AdaptiveSequence(sb, array.Members[i], extras);
                    }
                    sb.Append(']');
                    break;
                case FunctionItem f:
                    sb.Append(f.Name is QName name ? name.EQName : "(anonymous-function)").Append('#').Append(f.Arity);
                    break;
                case XPathNavigator node:
                    switch (node.NodeType)
                    {
                        case XPathNodeType.Attribute:
                            sb.Append(node.Name).Append("=\"").Append(EscapeAttribute(node.Value)).Append('"');
                            break;
                        case XPathNodeType.Namespace:
                            sb.Append(node.LocalName.Length == 0 ? "xmlns" : "xmlns:" + node.LocalName).Append("=\"").Append(EscapeAttribute(node.Value)).Append('"');
                            break;
                        default:
                            if (extras.AdaptiveXmlDeclaration)
                            {
                                // The node is serialized by the xml method, with its XML declaration (Serialization 3.1 §10.1.6).
                                sb.Append("<?xml version=\"1.0\" encoding=\"").Append(extras.Encoding).Append("\"?>");
                            }
                            sb.Append(NodeAsXml(node, characterMap));
                            break;
                    }
                    break;
                case AtomicValue a:
                    switch (a.Type.Primitive)
                    {
                        case Primitive.String or Primitive.UntypedAtomic or Primitive.AnyUri:
                            AdaptiveString(sb, a.Value, characterMap);
                            break;
                        case Primitive.Boolean:
                            sb.Append(a.Value == "true" ? "true()" : "false()");
                            break;
                        case Primitive.Decimal or Primitive.Double or Primitive.Integer:
                            sb.Append(a.Value);
                            break;
                        case Primitive.QName:
                            sb.Append(((QNameValue)a).QName.EQName);
                            break;
                        default:
                            sb.Append(a.Type.Name).Append("(\"").Append(a.Value.Replace("\"", "\"\"")).Append("\")");
                            break;
                    }
                    break;
                default:
                    sb.Append(item.Value);
                    break;
            }
        }

        private static void AdaptiveString(StringBuilder sb, string value, IReadOnlyDictionary<int, string>? characterMap)
        {
            sb.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                int width = char.IsSurrogatePair(value, i) ? 2 : 1;
                if (characterMap != null && characterMap.TryGetValue(width == 2 ? char.ConvertToUtf32(value[i], value[i + 1]) : value[i], out string? replacement))
                {
                    sb.Append(replacement);
                }
                else
                {
                    sb.Append(value, i, width);
                    if (value[i] == '"')
                    {
                        sb.Append('"');
                    }
                }
                i += width - 1;
            }
            sb.Append('"');
        }

        private static void AdaptiveSequence(StringBuilder sb, IList<XPathItem> value, OutputExtras extras)
        {
            if (value.Count == 1)
            {
                Adaptive(sb, value[0], top: false, extras);
                return;
            }
            sb.Append('(');
            for (int i = 0; i < value.Count; i++)
            {
                if (i > 0)
                {
                    sb.Append(',');
                }
                Adaptive(sb, value[i], top: false, extras);
            }
            sb.Append(')');
        }

        private static string EscapeAttribute(string s) =>
            s.Replace("&", "&amp;").Replace("<", "&lt;").Replace("\"", "&quot;").Replace("\n", "&#xA;").Replace("\r", "&#xD;").Replace("\t", "&#x9;");

        // A node serialized with the html or xhtml method (json-node-output-method), without an XML declaration.
        private static string NodeAsHtml(XPathNavigator node, bool xhtml)
        {
            var sw = new StringWriter(CultureInfo.InvariantCulture);
            var settings = new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment, Indent = false };
            settings.SetOutputMethod(xhtml ? XmlOutputMethod.Xml : XmlOutputMethod.Html);
            var extras = new OutputExtras { Xhtml = xhtml, Encoding = "UTF-8", MediaType = "text/html" };
            using (XmlWriter w = PrincipalResult.Create(s => XmlWriter.Create(sw, s), settings, extras))
            {
                XPathNavigator start = node.Clone();
                if (start.NodeType != XPathNodeType.Root || start.MoveToFirstChild())
                {
                    do
                    {
                        w.WriteNode(start, defattr: true);
                    }
                    while (node.NodeType == XPathNodeType.Root && start.MoveToNext());
                }
            }
            return sw.ToString();
        }

        // A node serialized with the xml method, without an XML declaration.
        private static string NodeAsXml(XPathNavigator node, IReadOnlyDictionary<int, string>? characterMap = null)
        {
            var sw = new StringWriter(CultureInfo.InvariantCulture);
            var xmlSettings = new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment };
            XmlWriter xml = XmlWriter.Create(EmptyTagFilter.Wrap(sw, xmlSettings, null), xmlSettings);
            using (XmlWriter w = characterMap is { Count: > 0 } ? new XPath31.Functions.CharacterMapWriter(xml, characterMap) : xml)
            {
                if (node.NodeType == XPathNodeType.Root)
                {
                    XPathNavigator child = node.Clone();
                    if (child.MoveToFirstChild())
                    {
                        do
                        {
                            w.WriteNode(child, defattr: true);
                        }
                        while (child.MoveToNext());
                    }
                }
                else
                {
                    w.WriteNode(node, defattr: true);
                }
            }
            // The xml method's empty-element tag, without the space XmlWriter puts before "/>" (a ">" in content is escaped).
            return sw.ToString().Replace(" />", "/>");
        }
    }
}
