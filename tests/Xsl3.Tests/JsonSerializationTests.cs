// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Xml;
using System.Xml.XPath;
using Xsl3.Runtime;
using Xsl3.Xdm;
using Xunit;

namespace Xsl3.Tests;

public class JsonSerializationTests
{
    private static string Serialize(XPathItem item, OutputExtras? options = null)
    {
        using var output = new StringWriter();
        ItemSerializer.Write(Sequences.One(item), options ?? new OutputExtras { RawMethod = "json" }, output);
        return output.ToString();
    }

    [Fact]
    public void RunsOfTextRetainEscapesAndCharacterMapPrecedence()
    {
        var input = AtomicValue.OfString("🙂a\"/\\\b\f\n\r\t\u0000\u001f ~\u007f\u009f\u00a0z🙂");
        Assert.Equal("\"🙂a\\\"\\/\\\\\\b\\f\\n\\r\\t\\u0000\\u001F ~\\u007F\\u009F\u00a0z🙂\"", Serialize(input));
        var options = new OutputExtras
        {
            RawMethod = "json",
            CharacterMap = new Dictionary<int, string> { ['a'] = "", ['/'] = "/", ['"'] = "Q", ['z'] = @"\n" }
        };
        Assert.Equal("\"Qhello/🙂\\n\\n\"", Serialize(AtomicValue.OfString("\"ahello/🙂z\n"), options));
        Assert.Equal("\"\"", Serialize(AtomicValue.OfString("")));
    }

    [Fact]
    public void IntegerAndDecimalFormattingMatchesXPathLexicalForms()
    {
        foreach (var number in new[] { BigInteger.Zero, -BigInteger.Pow(10, 30), BigInteger.Pow(10, 32), BigInteger.Pow(10, 200) + 31 })
        {
            var value = AtomicValue.OfInteger(number);
            Assert.Equal(value.Value, Serialize(value));
        }
        foreach (decimal number in new[] { decimal.MinValue, decimal.MaxValue, -0.0000000000000000000000000001m, 12.3400m, -0.00m })
        {
            var value = AtomicValue.OfDecimal(number);
            Assert.Equal(value.Value, Serialize(value));
        }
    }

    [Fact]
    public void UpdatesAndRepeatedLookupsPreserveMemberOrderInNestedArrays()
    {
        var keys = Enumerable.Range(0, 24).Select(i => AtomicValue.OfString(FormattableString.Invariant($"key{i}"))).ToArray();
        MapItem map = MapItem.Empty;
        for (int i = 0; i < keys.Length; i++)
            map = map.Put(keys[i], Sequences.One(AtomicValue.OfInteger(i)));
        map = map.Put(keys[3], Sequences.One(AtomicValue.OfInteger(-1))).Remove(keys[1]).Put(keys[1], Sequences.Empty);
        var array = ArrayItem.Of(new[] { Sequences.One(map), Sequences.Empty });
        string expected = "[{" + string.Join(",", Enumerable.Range(0, keys.Length).Where(i => i != 1)
            .Select(i => FormattableString.Invariant($"\"key{i}\":{(i == 3 ? -1 : i)}"))) + ",\"key1\":null},null]";
        Assert.Equal(expected, Serialize(array));
        // Populate the persistent map's lookup cache, which can enumerate in hash order.
        foreach (var key in keys)
            Assert.True(map.ContainsKey(key));
        Assert.Equal(expected, Serialize(array));
    }

    [Fact]
    public void LargeResultsKeepUnicodeAndNormalizationAcrossWriterChunks()
    {
        string value = string.Concat(Enumerable.Repeat("e\u0301🙂a", 8000));
        Assert.Equal("\"" + value.Normalize() + "\"", Serialize(AtomicValue.OfString(value),
            new OutputExtras { RawMethod = "json", Normalization = NormalizationForm.FormC }));

        const string sheet = """
            <xsl:stylesheet xmlns:xsl="http://www.w3.org/1999/XSL/Transform" version="3.0">
              <xsl:output method="json" indent="no"/>
              <xsl:template match="/"><xsl:sequence select="map{'data':[string(doc), 1.25]}"/></xsl:template>
            </xsl:stylesheet>
            """;
        using var stylesheet = XmlReader.Create(new StringReader(sheet));
        var transform = new XslCompiledTransform();
        transform.Load(stylesheet);
        var input = new XPathDocument(new StringReader("<doc>" + value + "</doc>"));
        string expected = "{\"data\":[\"" + value + "\",1.25]}";
        using var stream = new MemoryStream();
        transform.Transform(input, null, stream);
        Assert.Equal(Encoding.UTF8.GetBytes(expected), stream.ToArray());
        using var text = new StringWriter();
        transform.Transform(input, null, text);
        Assert.Equal(expected, text.ToString());
        using var custom = new RecordingWriter();
        transform.Transform(input, null, custom);
        Assert.Equal(expected, Assert.Single(custom.Writes));
    }

    private sealed class RecordingWriter : StringWriter
    {
        public List<string?> Writes { get; } = new();
        public override void Write(string? value) => Writes.Add(value);
    }

    [Fact]
    public void ASerializationErrorDoesNotWriteAPartialArray()
    {
        var array = ArrayItem.Of(new[]
        {
            Sequences.One(AtomicValue.OfString(new string('a', 20000))),
            Sequences.One(AtomicValue.OfDouble(double.PositiveInfinity))
        });
        using var output = new StringWriter();
        var ex = Assert.Throws<XdmException>(() =>
            ItemSerializer.Write(Sequences.One(array), new OutputExtras { RawMethod = "json" }, output));
        Assert.Equal("SERE0020", ex.Code);
        Assert.Empty(output.ToString());
    }
}
