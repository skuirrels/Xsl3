// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Xml;
using System.Xml.XPath;
using MS.Internal.Xml.Cache;
using Xsl3.Tree;
using Xsl3.Xdm;

namespace Xsl3.XPath31.Functions
{
    // fn:parse-json, fn:json-doc, fn:json-to-xml and fn:xml-to-json (F&O 3.1 §17.5).
    internal static partial class FunctionLibrary
    {
        private const string FnNamespace = "http://www.w3.org/2005/xpath-functions";

        private static void RegisterJson()
        {
            Define("fn:parse-json($json-text as xs:string?) as item()?", (c, a) => a[0].Count == 0 ? Empty : ParseJson(S(a[0]), null, c));
            Define("fn:parse-json($json-text as xs:string?, $options as map(*)) as item()?", (c, a) => a[0].Count == 0 ? Empty : ParseJson(S(a[0]), Map(a[1]), c));
            Define("fn:json-doc($href as xs:string?) as item()?", (c, a) => a[0].Count == 0 ? Empty : ParseJson(JsonText(S(a[0]), c), null, c));
            Define("fn:json-doc($href as xs:string?, $options as map(*)) as item()?", (c, a) => a[0].Count == 0 ? Empty : ParseJson(JsonText(S(a[0]), c), Map(a[1]), c));
            Define("fn:json-to-xml($json-text as xs:string?) as document-node()?", (c, a) => a[0].Count == 0 ? Empty : JsonToXml(S(a[0]), null, c));
            Define("fn:json-to-xml($json-text as xs:string?, $options as map(*)) as document-node()?", (c, a) => a[0].Count == 0 ? Empty : JsonToXml(S(a[0]), Map(a[1]), c));
            Define("fn:xml-to-json($input as node()?) as xs:string?", (c, a) => a[0].Count == 0 ? Empty : Str(XmlToJson((XPathNavigator)a[0][0], null)));
            Define("fn:xml-to-json($input as node()?, $options as map(*)) as xs:string?", (c, a) => a[0].Count == 0 ? Empty : Str(XmlToJson((XPathNavigator)a[0][0], Map(a[1]))));
        }

        private static string JsonText(string href, FunctionContext c)
        {
            try
            {
                return UnparsedText(href, null, c);
            }
            catch (XdmException e) when (e.Code.StartsWith("FOUT", System.StringComparison.Ordinal))
            {
                throw new XdmException("FODC0002", e.Message);
            }
        }

        // ---------------------------------------------------------------- options

        private sealed class JsonOptions
        {
            public bool Liberal;
            public string Duplicates = "use-first";
            public bool Escape;
            public bool Validate;
            public bool Indent;
            public bool HasFallback;
            public FunctionItem? Fallback;

            /// <summary>
            /// The fallback function as the parser calls it: with the JSON escape for a character that isn't valid XML
            /// (\uFFFF, \b), returning the string to use instead; null without the option.
            /// </summary>
            public System.Func<string, string>? FallbackFor(FunctionContext c) => Fallback == null ? null : escape =>
            {
                Xsl3.Runtime.XsltLibrary library = c.Runtime?.XsltFunctions ?? throw new XdmException("FOJS0001", "The fallback function can't be called here");
                IList<XPathItem> result = library.CallFunction(Fallback, Sequences.One(AtomicValue.OfString(escape)));
                return result.Count == 1 && result[0] is AtomicValue { Type.Primitive: Primitive.String or Primitive.UntypedAtomic or Primitive.AnyUri } r
                    ? r.Value
                    : throw Err.XPTY0004($"The fallback function must return one xs:string, not {Coercion.Describe(result)}");
            };
        }

        private static JsonOptions Options(MapItem? map, bool toXml)
        {
            var o = new JsonOptions { Duplicates = toXml ? "retain" : "use-first" };
            if (map == null)
            {
                return o;
            }
            bool Flag(string name, bool value)
            {
                if (map.Get(AtomicValue.OfString(name)) is not IList<XPathItem> v)
                {
                    return value;
                }
                return v.Count == 1 && v[0] is BooleanValue b ? b.Boolean : throw Err.XPTY0004($"The {name} option must be an xs:boolean");
            }
            o.Liberal = Flag("liberal", false);
            o.Escape = Flag("escape", false);
            o.Validate = Flag("validate", false);
            o.Indent = Flag("indent", false);
            if (map.Get(AtomicValue.OfString("duplicates")) is IList<XPathItem> options)
            {
                // The function conversion rules: atomized, xs:untypedAtomic cast to xs:string.
                IList<XPathItem> d = Sequences.Atomize(options);
                if (d.Count != 1 || d[0] is not AtomicValue s || !(s.Type.DerivesFrom(AtomicTypes.String) || s.Type.Primitive == Primitive.UntypedAtomic))
                {
                    throw Err.XPTY0004("The duplicates option must be an xs:string");
                }
                o.Duplicates = s.Value;
                bool valid = toXml ? o.Duplicates is "reject" or "retain" or "use-first" : o.Duplicates is "reject" or "use-first" or "use-last";
                if (!valid)
                {
                    throw new XdmException("FOJS0005", $"'{o.Duplicates}' is not a value of the duplicates option");
                }
            }
            if (map.Get(AtomicValue.OfString("fallback")) is IList<XPathItem> f)
            {
                if (f.Count != 1 || f[0] is not FunctionItem { Arity: 1 } || f[0] is MapItem or ArrayItem)
                {
                    throw Err.XPTY0004("The fallback option must be a function(xs:string) as xs:string");
                }
                if (o.Escape)
                {
                    throw new XdmException("FOJS0005", "The escape and fallback options can't both be set");
                }
                o.HasFallback = true;
                o.Fallback = (FunctionItem)f[0];
            }
            return o;
        }

        // ---------------------------------------------------------------- the parser

        /// <summary>A JSON value as parsed: an object, array, string, number, boolean or null.</summary>
        private abstract record JsonValue;

        private sealed record JsonObject(List<(string Key, string RawKey, JsonValue Value)> Members) : JsonValue;

        private sealed record JsonArray(List<JsonValue> Members) : JsonValue;

        // Value: the unescaped string; Raw: the string with JSON escapes for the special characters (escape="true").
        private sealed record JsonString(string Value, string Raw) : JsonValue;

        private sealed record JsonNumber(string Lexical) : JsonValue;

        private sealed record JsonBoolean(bool Value) : JsonValue;

        private sealed record JsonNull : JsonValue;

        private sealed class JsonParser
        {
            private readonly string _s;
            private readonly bool _liberal;
            private readonly bool _keepEscapes;
            private readonly System.Func<string, string>? _fallback;
            private int _i;

            public JsonParser(string s, bool liberal, System.Func<string, string>? fallback = null, bool keepEscapes = false)
            {
                _s = s;
                _liberal = liberal;
                _keepEscapes = keepEscapes;
                _fallback = fallback;
            }

            private XdmException Error(string message) => new("FOJS0001", $"Invalid JSON at offset {_i}: {message}");

            public JsonValue Parse()
            {
                // A leading byte order mark is ignored (QT3 json-to-xml-015).
                if (_i < _s.Length && _s[_i] == '\uFEFF')
                {
                    _i++;
                }
                SkipSpace();
                JsonValue v = Value();
                SkipSpace();
                if (_i < _s.Length)
                {
                    throw Error("text after the value");
                }
                return v;
            }

            private void SkipSpace()
            {
                while (_i < _s.Length && _s[_i] is ' ' or '\t' or '\n' or '\r')
                {
                    _i++;
                }
            }

            private JsonValue Value()
            {
                if (_i >= _s.Length)
                {
                    throw Error("a value is missing");
                }
                switch (_s[_i])
                {
                    case '{':
                        return Object();
                    case '[':
                        return Array();
                    case '"':
                        return String();
                    case 't':
                        Expect("true");
                        return new JsonBoolean(true);
                    case 'f':
                        Expect("false");
                        return new JsonBoolean(false);
                    case 'n':
                        Expect("null");
                        return new JsonNull();
                    default:
                        return Number();
                }
            }

            private void Expect(string word)
            {
                if (string.CompareOrdinal(_s, _i, word, 0, word.Length) != 0)
                {
                    throw Error($"'{word}' expected");
                }
                _i += word.Length;
            }

            private JsonObject Object()
            {
                _i++;
                var members = new List<(string, string, JsonValue)>();
                SkipSpace();
                if (_i < _s.Length && _s[_i] == '}')
                {
                    _i++;
                    return new JsonObject(members);
                }
                while (true)
                {
                    SkipSpace();
                    if (_i >= _s.Length || _s[_i] != '"')
                    {
                        throw Error("a key string expected");
                    }
                    JsonString key = String();
                    SkipSpace();
                    if (_i >= _s.Length || _s[_i] != ':')
                    {
                        throw Error("':' expected");
                    }
                    _i++;
                    SkipSpace();
                    members.Add((key.Value, key.Raw, Value()));
                    SkipSpace();
                    if (_i < _s.Length && _s[_i] == ',')
                    {
                        _i++;
                        continue;
                    }
                    if (_i < _s.Length && _s[_i] == '}')
                    {
                        _i++;
                        return new JsonObject(members);
                    }
                    throw Error("',' or '}' expected");
                }
            }

            private JsonArray Array()
            {
                _i++;
                var members = new List<JsonValue>();
                SkipSpace();
                if (_i < _s.Length && _s[_i] == ']')
                {
                    _i++;
                    return new JsonArray(members);
                }
                while (true)
                {
                    SkipSpace();
                    members.Add(Value());
                    SkipSpace();
                    if (_i < _s.Length && _s[_i] == ',')
                    {
                        _i++;
                        continue;
                    }
                    if (_i < _s.Length && _s[_i] == ']')
                    {
                        _i++;
                        return new JsonArray(members);
                    }
                    throw Error("',' or ']' expected");
                }
            }

            private JsonString String()
            {
                int start = ++_i;
                // Ordinary keys and strings share one slice for their decoded and escaped forms.
                while (_i < _s.Length)
                {
                    char ch = _s[_i];
                    if (ch == '"')
                    {
                        string text = _s[start.._i];
                        _i++;
                        return new JsonString(text, text);
                    }
                    if (ch is '\\' or < ' ' or >= '\u007F' and <= '\u009F' or >= '\uFFFE' || char.IsSurrogate(ch))
                        break;
                    _i++;
                }
                var value = new StringBuilder().Append(_s, start, _i - start);
                // Only escape=true consumes a second representation. Keys still
                // need their decoded value for duplicate detection.
                var raw = _keepEscapes ? new StringBuilder().Append(_s, start, _i - start) : null;
                while (true)
                {
                    if (_i >= _s.Length)
                    {
                        throw Error("the string isn't closed");
                    }
                    char ch = _s[_i++];
                    if (ch == '"')
                    {
                        string decoded = value.ToString();
                        return new JsonString(decoded, raw?.ToString() ?? decoded);
                    }
                    if (ch < 0x20 && !_liberal)
                    {
                        throw Error("a control character in a string");
                    }
                    if (ch != '\\')
                    {
                        if (char.IsHighSurrogate(ch) && _i < _s.Length && char.IsLowSurrogate(_s[_i]))
                        {
                            // Consume both code units together, just as for two consecutive Unicode escapes.
                            char low = _s[_i++];
                            value.Append(ch).Append(low);
                            raw?.Append(ch).Append(low);
                        }
                        else
                        {
                            Special(value, raw, ch);
                        }
                        continue;
                    }
                    if (_i >= _s.Length)
                    {
                        throw Error("an escape is incomplete");
                    }
                    char e = _s[_i++];
                    switch (e)
                    {
                        case '"': value.Append('"'); raw?.Append('"'); break;
                        case '\\': value.Append('\\'); raw?.Append("\\\\"); break;
                        case '/': value.Append('/'); raw?.Append('/'); break;
                        case 'b': Special(value, raw, '\b'); break;
                        case 'f': Special(value, raw, '\f'); break;
                        case 'n': Special(value, raw, '\n'); break;
                        case 'r': Special(value, raw, '\r'); break;
                        case 't': Special(value, raw, '\t'); break;
                        case 'u':
                        {
                            int cp = Hex4();
                            // A surrogate pair written as two escapes is one character.
                            if (cp is >= 0xD800 and <= 0xDBFF && _i + 1 < _s.Length && _s[_i] == '\\' && _s[_i + 1] == 'u')
                            {
                                int save = _i;
                                _i += 2;
                                int low = Hex4();
                                if (low is >= 0xDC00 and <= 0xDFFF)
                                {
                                    value.Append((char)cp).Append((char)low);
                                    raw?.Append((char)cp).Append((char)low);
                                    break;
                                }
                                _i = save;
                            }
                            Special(value, raw, (char)cp);
                            break;
                        }
                        default:
                            throw Error($"'\\{e}' is not a JSON escape");
                    }
                }
            }

            // Keep a valid XML character; otherwise use the fallback or U+FFFD in the value, and the escape
            // in the raw form.
            private void Special(StringBuilder value, StringBuilder? raw, char ch)
            {
                bool valid = ch is '\t' or '\n' or '\r' || ch >= 0x20 && !char.IsSurrogate(ch) && ch is not ('￾' or '￿');
                if (valid)
                {
                    value.Append(ch);
                }
                else
                {
                    value.Append(Replacement(ch));
                }
                if (raw != null) AppendEscaped(raw, ch);
            }

            // What a character that isn't valid XML becomes: the fallback function's result for its escape, or U+FFFD.
            private string Replacement(char ch)
            {
                if (_fallback == null)
                {
                    return "\uFFFD";
                }
                var escape = new StringBuilder();
                AppendEscaped(escape, ch);
                return _fallback(escape.ToString());
            }

            private int Hex4()
            {
                if (_i + 4 > _s.Length || !int.TryParse(_s.AsSpan(_i, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int cp))
                {
                    throw Error("\\u needs four hexadecimal digits");
                }
                _i += 4;
                return cp;
            }

            private JsonNumber Number()
            {
                int start = _i;
                if (_i < _s.Length && _s[_i] == '-') _i++;
                if (_i < _s.Length && _s[_i] == '0') _i++;
                else if (_i < _s.Length && char.IsAsciiDigit(_s[_i])) while (_i < _s.Length && char.IsAsciiDigit(_s[_i])) _i++;
                else throw Error("a value expected");
                if (_i < _s.Length && _s[_i] == '.')
                {
                    _i++;
                    if (_i >= _s.Length || !char.IsAsciiDigit(_s[_i])) throw Error("digits expected after '.'");
                    while (_i < _s.Length && char.IsAsciiDigit(_s[_i])) _i++;
                }
                if (_i < _s.Length && _s[_i] is 'e' or 'E')
                {
                    _i++;
                    if (_i < _s.Length && _s[_i] is '+' or '-') _i++;
                    if (_i >= _s.Length || !char.IsAsciiDigit(_s[_i])) throw Error("digits expected in the exponent");
                    while (_i < _s.Length && char.IsAsciiDigit(_s[_i])) _i++;
                }
                return new JsonNumber(_s[start.._i]);
            }
        }

        /// <summary>A character in JSON-escaped form, for the special characters of escape="true" (F&amp;O 3.1 §17.5.1).</summary>
        private static void AppendEscaped(StringBuilder sb, char ch)
        {
            switch (ch)
            {
                case '\\': sb.Append("\\\\"); return;
                case '\b': sb.Append("\\b"); return;
                case '\f': sb.Append("\\f"); return;
                case '\n': sb.Append("\\n"); return;
                case '\r': sb.Append("\\r"); return;
                case '\t': sb.Append("\\t"); return;
            }
            if (ch < 0x20 || ch is >= '\u007F' and <= '\u009F' || char.IsSurrogate(ch) || ch is '￾' or '￿')
            {
                sb.Append("\\u").Append(((int)ch).ToString("X4", CultureInfo.InvariantCulture));
                return;
            }
            sb.Append(ch);
        }

        // ---------------------------------------------------------------- parse-json

        private static IList<XPathItem> ParseJson(string text, MapItem? options, FunctionContext c)
        {
            JsonOptions o = Options(options, toXml: false);
            JsonValue value = new JsonParser(text, o.Liberal, o.FallbackFor(c), o.Escape).Parse();
            return ToXdm(value, o);
        }

        private static IList<XPathItem> ToXdm(JsonValue v, JsonOptions o)
        {
            switch (v)
            {
                case JsonObject obj:
                {
                    var entries = new Dictionary<string, (string Key, IList<XPathItem> Value)>(System.StringComparer.Ordinal);
                    var order = new List<string>();
                    foreach (var (key, raw, member) in obj.Members)
                    {
                        string k = o.Escape ? raw : key;
                        if (entries.ContainsKey(k))
                        {
                            switch (o.Duplicates)
                            {
                                case "reject":
                                    throw new XdmException("FOJS0003", $"The JSON object has the key '{k}' twice");
                                case "use-last":
                                    entries[k] = (k, ToXdm(member, o));
                                    break;
                            }
                            continue;
                        }
                        entries[k] = (k, ToXdm(member, o));
                        order.Add(k);
                    }
                    return One(MapItem.Of(order.Select(k => new KeyValuePair<AtomicValue, IList<XPathItem>>(AtomicValue.OfString(k), entries[k].Value))));
                }
                case JsonArray array:
                    return One(ArrayItem.Of(array.Members.Select(m => ToXdm(m, o))));
                case JsonString s:
                    return Str(o.Escape ? s.Raw : s.Value);
                case JsonNumber n:
                    return One(AtomicValue.OfDouble(double.Parse(n.Lexical, NumberStyles.Float, CultureInfo.InvariantCulture)));
                case JsonBoolean b:
                    return Bool(b.Value);
                default:
                    return Empty;
            }
        }

        // ---------------------------------------------------------------- json-to-xml

        private static IList<XPathItem> JsonToXml(string text, MapItem? options, FunctionContext c)
        {
            JsonOptions o = Options(options, toXml: true);
            if (o.Validate && c.Runtime?.SchemaAware != true)
            {
                throw new XdmException("FOJS0004", "json-to-xml: validation needs a schema-aware processor");
            }
            JsonValue value = new JsonParser(text, o.Liberal, o.FallbackFor(c), o.Escape).Parse();
            // Avoid serializing and reparsing large inputs. Use the default large-object
            // threshold in UTF-16 bytes as a size heuristic. The reader path for smaller
            // inputs preserves warm-up behavior in mixed JSON/XML workloads.
            const int LargeInputChars = 85_000 / sizeof(char);
            string baseUri = c.StaticBaseUri ?? "";
            InternalXPathDocument doc;
            // The parser produces XML-safe keys and strings. A custom fallback can
            // return arbitrary characters, so keep XmlWriter validation in that case.
            if (text.Length >= LargeInputChars && o.Fallback == null)
            {
                doc = new InternalXPathDocument();
                using var writer = new XPathDocumentBuilder(doc, null, baseUri, InternalXPathDocument.LoadFlags.AtomizeNames);
                WriteJsonXml(new JsonTreeWriter(writer, baseUri), value, null, o, root: true);
            }
            else
            {
                var sb = new StringBuilder();
                using (XmlWriter writer = XmlWriter.Create(sb, new XmlWriterSettings { OmitXmlDeclaration = true, NewLineHandling = NewLineHandling.Entitize }))
                {
                    WriteJsonXml(new JsonMarkupWriter(writer), value, null, o, root: true);
                }
                using var reader = new XmlTextReader(baseUri, new StringReader(sb.ToString()));
                doc = new InternalXPathDocument(reader, XmlSpace.Preserve);
            }
            // The result inherits the static base URI but has no document URI (F&O 3.1 §17.5.3).
            doc.NoDocumentUri = true;
            if (o.Validate)
            {
                // Xsl3 (P6): validated against the schema for the XML representation of JSON (F&O 3.1 §17.5.3).
                return One(Xsl3.Schema.NodeValidator.Validate(doc.CreateNavigator(), Xsl3.Schema.SchemaTypes.FunctionsSchemas, strict: true, null));
            }
            return One(doc.CreateNavigator());
        }

        // Keep the JSON traversal and duplicate rules in one place. Struct writers
        // let the JIT specialize the calls without checking the target for every node.
        private interface IJsonXmlWriter
        {
            void WriteStartElement(string name, bool root);
            void WriteAttributeString(string name, string value);
            void WriteString(string value);
            void WriteEndElement(bool isString);
        }

        private readonly struct JsonMarkupWriter(XmlWriter writer) : IJsonXmlWriter
        {
            public void WriteStartElement(string name, bool root) => writer.WriteStartElement(name, FnNamespace);
            public void WriteAttributeString(string name, string value) => writer.WriteAttributeString(name, value);
            public void WriteString(string value) => writer.WriteString(value);
            public void WriteEndElement(bool isString) => writer.WriteEndElement();
        }

        private readonly struct JsonTreeWriter(XPathDocumentBuilder builder, string baseUri) : IJsonXmlWriter
        {
            public void WriteStartElement(string name, bool root)
            {
                builder.WriteStartElement("", name, FnNamespace, baseUri);
                if (root) builder.WriteNamespaceDeclaration("", FnNamespace);
            }

            public void WriteAttributeString(string name, string value) => builder.WriteAttributeString("", name, "", value);

            public void WriteString(string value)
            {
                // Preserve the node kind reported by the XML reader.
                if (value.Length != 0 && XmlCharType.IsOnlyWhitespace(value))
                    builder.WriteWhitespace(value);
                else
                    builder.WriteString(value);
            }

            // serialize() preserves explicit end tags even for empty JSON strings.
            public void WriteEndElement(bool isString) => builder.WriteEndElement(allowShortcutTag: !isString);
        }

        private static void WriteJsonXml<TWriter>(TWriter w, JsonValue v, (string Value, string Raw)? key, JsonOptions o, bool root)
            where TWriter : struct, IJsonXmlWriter
        {
            string name = v switch
            {
                JsonObject => "map",
                JsonArray => "array",
                JsonString => "string",
                JsonNumber => "number",
                JsonBoolean => "boolean",
                _ => "null",
            };
            w.WriteStartElement(name, root);
            if (key is var (k, raw))
            {
                string written = o.Escape ? raw : k;
                w.WriteAttributeString("key", written);
                if (o.Escape && written.Contains('\\'))
                {
                    w.WriteAttributeString("escaped-key", "true");
                }
            }
            switch (v)
            {
                case JsonObject obj:
                {
                    var seen = o.Duplicates == "retain" ? null : new HashSet<string>(System.StringComparer.Ordinal);
                    foreach (var (mk, mraw, member) in obj.Members)
                    {
                        if (seen != null && !seen.Add(mk))
                        {
                            if (o.Duplicates == "reject")
                            {
                                throw new XdmException("FOJS0003", $"The JSON object has the key '{mk}' twice");
                            }
                            if (o.Duplicates == "use-first")
                            {
                                continue;
                            }
                        }
                        WriteJsonXml(w, member, (mk, mraw), o, root: false);
                    }
                    break;
                }
                case JsonArray array:
                    foreach (JsonValue member in array.Members)
                    {
                        WriteJsonXml(w, member, null, o, root: false);
                    }
                    break;
                case JsonString s:
                    if (o.Escape && s.Raw.Contains('\\'))
                    {
                        w.WriteAttributeString("escaped", "true");
                        w.WriteString(s.Raw);
                    }
                    else
                    {
                        w.WriteString(o.Escape ? s.Raw : s.Value);
                    }
                    break;
                case JsonNumber n:
                    w.WriteString(n.Lexical);
                    break;
                case JsonBoolean b:
                    w.WriteString(b.Value ? "true" : "false");
                    break;
            }
            w.WriteEndElement(v is JsonString);
        }

        // ---------------------------------------------------------------- xml-to-json

        internal static bool IsXmlToJsonError(XdmException error) => error.Name == null && error.ValidationSource == null
            && error.Code is "XPTY0004" or "FOJS0005" or "FOJS0006" or "FOJS0007";

        private static string XmlToJson(XPathNavigator node, MapItem? options)
        {
            JsonOptions o = Options(options, toXml: false);
            if (node is not Xsl3.Streaming.StreamedNavigator source || node.NodeType is not (XPathNodeType.Root or XPathNodeType.Element))
                return ConvertXmlToJson(node, o);
            using (source.Document.BeginConsumption(source.PositionNode))
            {
                try { return ConvertXmlToJson(node, o); }
                catch (XdmException error) when (IsXmlToJsonError(error))
                {
                    source.Document.CompleteConsumption(source.PositionNode);
                    throw;
                }
            }
        }

        private static string ConvertXmlToJson(XPathNavigator node, JsonOptions o)
        {
            XPathNavigator n = node.Clone();
            var sb = new StringBuilder();
            if (n.NodeType == XPathNodeType.Root)
            {
                bool found = false;
                ExceptionDispatchInfo? failure = null;
                if (n.MoveToFirstChild())
                {
                    do
                    {
                        if (n.NodeType == XPathNodeType.Element)
                        {
                            if (found) throw Invalid("the document has more than one element");
                            found = true;
                            // Convert while this child is readable. Document structure still
                            // takes precedence over conversion errors, as in the grounded path.
                            try { WriteJson(sb, n.Clone(), o.Indent, 0); }
                            catch (XdmException error) when (IsXmlToJsonError(error))
                            { failure = ExceptionDispatchInfo.Capture(error); }
                        }
                        else if (n.NodeType is XPathNodeType.Text && n.Value.Trim().Length > 0)
                        {
                            throw Invalid("the document has text outside its element");
                        }
                    }
                    while (n.MoveToNext());
                }
                if (!found) throw Invalid("the document has no element");
                failure?.Throw();
            }
            else
            {
                if (n.NodeType != XPathNodeType.Element) throw Invalid($"a {n.NodeType} node can't be converted");
                WriteJson(sb, n, o.Indent, 0);
            }
            return sb.ToString();
        }

        private static XdmException Invalid(string message) => new("FOJS0006", $"xml-to-json: {message}");

        private static void WriteJson(StringBuilder sb, XPathNavigator e, bool indent, int depth, bool onlyKey = false)
        {
            if (e.NamespaceURI != FnNamespace)
            {
                throw Invalid($"the element {e.Name} isn't in the namespace {FnNamespace}");
            }
            // Attributes: key and escaped-key belong to map members, escaped to strings; others must be in a namespace.
            string? escapedAttr = null;
            // Restore the element before traversing its children. The caller also uses this
            // cursor to advance to the next sibling, including on forward-only input.
            string elementName = e.LocalName;
            if (!onlyKey && e.MoveToFirstAttribute())
            {
                do
                {
                    if (e.NamespaceURI.Length > 0 && e.NamespaceURI != FnNamespace)
                    {
                        continue;
                    }
                    switch (e.LocalName)
                    {
                        case "key" or "escaped-key" when e.NamespaceURI.Length == 0:
                            break;
                        case "escaped" when e.NamespaceURI.Length == 0 && elementName == "string":
                            escapedAttr = e.Value;
                            break;
                        default:
                            throw Invalid($"the attribute {e.Name} isn't allowed on {elementName}");
                    }
                }
                while (e.MoveToNextAttribute());
                e.MoveToParent();
            }
            switch (elementName)
            {
                case "map":
                {
                    sb.Append('{');
                    var keys = new HashSet<string>(System.StringComparer.Ordinal);
                    bool first = true;
                    foreach (XPathNavigator child in Children(e))
                    {
                        // Most members carry only a key. In that case a single lookup also
                        // proves there are no escaped flags or other attributes to validate.
                        string? key = (child as CompactNavigator)?.SoleAttribute("key", "");
                        bool keyOnly = key != null;
                        bool keyEscaped = false;
                        if (key == null)
                        {
                            if (!child.MoveToAttribute("key", ""))
                            {
                                throw Invalid("a member of a map has no key attribute");
                            }
                            key = child.Value;
                            child.MoveToParent();
                            keyEscaped = Boolean(child.GetAttribute("escaped-key", ""), "escaped-key");
                        }
                        string normal = keyEscaped ? Unescape(key) : key;
                        if (!keys.Add(normal))
                        {
                            throw Invalid($"the map has the key '{normal}' twice");
                        }
                        if (!first) sb.Append(',');
                        first = false;
                        NewLine(sb, indent, depth + 1);
                        sb.Append('"');
                        AppendJsonString(sb, key, keyEscaped);
                        sb.Append("\":");
                        if (indent) sb.Append(' ');
                        WriteJson(sb, child, indent, depth + 1, keyOnly);
                    }
                    if (!first) NewLine(sb, indent, depth);
                    sb.Append('}');
                    break;
                }
                case "array":
                {
                    sb.Append('[');
                    bool first = true;
                    foreach (XPathNavigator child in Children(e))
                    {
                        if (child.MoveToAttribute("key", ""))
                        {
                            throw Invalid("a member of an array has a key attribute");
                        }
                        if (!first) sb.Append(',');
                        first = false;
                        NewLine(sb, indent, depth + 1);
                        WriteJson(sb, child, indent, depth + 1);
                    }
                    if (!first) NewLine(sb, indent, depth);
                    sb.Append(']');
                    break;
                }
                case "string":
                {
                    string value = ScalarText(e);
                    bool escaped = escapedAttr != null && Boolean(escapedAttr, "escaped");
                    sb.Append('"');
                    AppendJsonString(sb, value, escaped);
                    sb.Append('"');
                    break;
                }
                case "number":
                {
                    string value = ScalarText(e);
                    string v = value.Trim();
                    if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) || double.IsNaN(d) || double.IsInfinity(d) ||
                        !Casting.IsCastable(AtomicValue.OfString(value), AtomicTypes.Double))
                    {
                        throw Invalid($"'{value}' is not a JSON number");
                    }
                    sb.Append(Lexical.DoubleToString(d));
                    break;
                }
                case "boolean":
                {
                    string value = ScalarText(e);
                    string v = value.Trim();
                    sb.Append(v switch
                    {
                        "true" or "1" => "true",
                        "false" or "0" => "false",
                        _ => throw Invalid($"'{value}' is not a boolean"),
                    });
                    break;
                }
                case "null":
                    if (ScalarText(e).Length > 0)
                    {
                        throw Invalid("null must be empty");
                    }
                    sb.Append("null");
                    break;
                default:
                    throw Invalid($"{e.LocalName} is not an element of the JSON representation");
            }
        }

        private static void NewLine(StringBuilder sb, bool indent, int depth)
        {
            if (indent)
            {
                sb.Append('\n').Append(' ', depth * 2);
            }
        }

        private static bool Boolean(string value, string name) => value.Trim() switch
        {
            "" or "false" or "0" => false,
            "true" or "1" => true,
            _ => throw Invalid($"{name}=\"{value}\" is not a boolean"),
        };

        private static string ScalarText(XPathNavigator e)
        {
            if (e is CompactNavigator compact && compact.SimpleElementText() is string textOnly) return textOnly;
            string first = "";
            StringBuilder? value = null;
            XPathNavigator c = e.Clone();
            if (c.MoveToFirstChild())
            {
                do
                {
                    if (c.NodeType == XPathNodeType.Element)
                    {
                        throw Invalid($"{e.LocalName} can't have element children");
                    }
                    if (c.NodeType is XPathNodeType.Text or XPathNodeType.Whitespace or XPathNodeType.SignificantWhitespace)
                    {
                        string text = c.Value;
                        if (first.Length == 0) first = text;
                        else (value ??= new StringBuilder(first)).Append(text);
                    }
                }
                while (c.MoveToNext());
            }
            return value?.ToString() ?? first;
        }

        // The element children of a map or array; text other than whitespace is an error.
        private static IEnumerable<XPathNavigator> Children(XPathNavigator e)
        {
            XPathNavigator c = e.Clone();
            if (!c.MoveToFirstChild())
            {
                yield break;
            }
            do
            {
                switch (c.NodeType)
                {
                    case XPathNodeType.Element:
                        // WriteJson restores the attribute cursor and uses separate cursors for children.
                        yield return c;
                        break;
                    case XPathNodeType.Text when c.Value.Trim().Length > 0:
                        throw Invalid($"{e.LocalName} can't have text content");
                }
            }
            while (c.MoveToNext());
        }

        // A string for JSON output: the quotation mark, backslash, solidus and control characters are escaped.
        private static void AppendJsonString(StringBuilder sb, string s, bool escaped)
        {
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                // In escaped strings preserve valid JSON escapes and reject malformed ones (FOJS0007).
                if (escaped && ch == '\\')
                {
                    if (i + 1 >= s.Length)
                    {
                        throw new XdmException("FOJS0007", "xml-to-json: an escape is incomplete");
                    }
                    char e = s[i + 1];
                    if (e == 'u')
                    {
                        if (i + 6 > s.Length || !int.TryParse(s.AsSpan(i + 2, 4), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _))
                        {
                            throw new XdmException("FOJS0007", "xml-to-json: \\u needs four hexadecimal digits");
                        }
                        sb.Append(s, i, 6);
                        i += 5;
                        continue;
                    }
                    if (e is not ('"' or '\\' or '/' or 'b' or 'f' or 'n' or 'r' or 't'))
                    {
                        throw new XdmException("FOJS0007", $"xml-to-json: '\\{e}' is not a JSON escape");
                    }
                    sb.Append('\\').Append(e);
                    i++;
                    continue;
                }
                switch (ch)
                {
                    case '"': sb.Append("\\\""); break;
                    case '/': sb.Append("\\/"); break;
                    default: AppendEscaped(sb, ch); break;
                }
            }
        }

        private static string Unescape(string s)
        {
            // A quotation mark is escaped for the parser unless the text escapes it already (\" stays \").
            var quoted = new System.Text.StringBuilder(s.Length + 8).Append('"');
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    quoted.Append(s, i, 2);
                    i++;
                }
                else
                {
                    quoted.Append(s[i] == '"' ? "\\\"" : s[i].ToString());
                }
            }
            var parser = new JsonParser(quoted.Append('"').ToString(), true);
            try
            {
                return ((JsonString)parser.Parse()).Value;
            }
            catch (XdmException)
            {
                throw new XdmException("FOJS0007", $"xml-to-json: '{s}' has an invalid escape");
            }
        }
    }
}
