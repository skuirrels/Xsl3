// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System.IO;
using System.Numerics;
using System.Reflection;
using System.Xml;
using Xsl3.Runtime;
using Xsl3.Xdm;
using Xsl3.XPath31;
using Xunit;

namespace Xsl3.Tests;

public class MapConstructorHostTests
{
    [Theory]
    [InlineData("map{$key:1, 'same':2}")]
    [InlineData("(function(){map{$key:1, 'same':2}})()")]
    [InlineData("map{'outer':map{$key:1, 'same':2}}")]
    public void XsltMapConstructorsUseTheXsltDuplicateKeyError(string expression)
    {
        string body = "<xsl:sequence select=\"" + expression + "\"/>";
        Assert.Equal("caught", Run(body, false));
        Assert.Equal("caught", Run(body, true));
    }

#if NET9_0_OR_GREATER
    [Fact]
    public void SavedStylesheetsRetainTheXsltDuplicateKeyContract() =>
        Assert.Equal("caught", Run("<xsl:sequence select=\"map{$key:1, 'same':2}\"/>", true, saved: true));
#endif

    [Fact]
    public void DynamicEvaluationRetainsTheXsltDuplicateKeyContract() =>
        Assert.Equal("caught", Run("<xsl:evaluate xpath=\"&quot;map{'same':1, 'same':2}&quot;\"/>", true));

    [Fact]
    public void AMapConstructorFailureInsideAForkKeepsItsErrorCode() =>
        Assert.Equal("caught", Run("<xsl:fork><xsl:sequence select=\"map{$key:1, 'same':count(doc/row)}\"/></xsl:fork>", true));

    [Fact]
    public void StandaloneXPathRetainsItsDuplicateKeyError()
    {
        var expression = XPath31Compiler.Compile("map{'same':1, 'same':2}", new XPathStaticContext());
        Assert.Equal("XQDY0137", Assert.Throws<XdmException>(() => expression.Evaluate()).Code);
    }

    [Fact]
    public void PublishedMapKeepsItsOwnOrderAndValuesAfterBuilderReuse()
    {
        var builder = new MapItem.Builder("XQDY0137");
        var a = AtomicValue.OfString("a");
        var b = AtomicValue.OfString("b");
        builder.Add(b, Sequences.One(AtomicValue.OfInteger(1)));
        MapItem original = builder.Build();
        builder.Add(a, Sequences.One(AtomicValue.OfInteger(2)));
        MapItem expanded = builder.Build();
        MapItem replaced = expanded.Put(b, Sequences.One(AtomicValue.OfInteger(3)));
        Assert.Equal("{\"b\":1}", Json(original));
        Assert.Equal("{\"b\":1,\"a\":2}", Json(expanded));
        Assert.Equal("{\"b\":3,\"a\":2}", Json(replaced));
        Assert.Equal("{\"a\":2}", Json(replaced.Remove(b)));
        Assert.Equal("XQDY0137", Assert.Throws<XdmException>(() =>
            builder.Add(AtomicValue.OfUntyped("b"), Sequences.Empty)).Code);
    }

    [Fact]
    public void MixedKeysCheckForDuplicateJsonNamesEvenAfterAnUpdate()
    {
        var builder = new MapItem.Builder("XQDY0137");
        builder.Add(AtomicValue.OfString("1"), Sequences.One(AtomicValue.OfString("text")));
        MapItem original = builder.Build();
        var number = AtomicValue.OfInteger(1);
        var value = Sequences.One(AtomicValue.OfString("number"));
        builder.Add(number, value);
        foreach (var map in new[] { builder.Build(), original.Put(number, value) })
        {
            Assert.Equal("SERE0022", Assert.Throws<XdmException>(() => Json(map)).Code);
            Assert.Equal("{\"1\":\"text\",\"1\":\"number\"}", Json(map, allowDuplicates: true));
        }
    }

    private static string Json(MapItem map, bool allowDuplicates = false)
    {
        using var output = new StringWriter();
        ItemSerializer.Write(Sequences.One(map), new OutputExtras { RawMethod = "json", AllowDuplicateNames = allowDuplicates }, output);
        return output.ToString();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void DecimalLimitsAgreeForMapKeysComparisonAndCasts(int sign)
    {
        decimal limit = sign > 0 ? decimal.MaxValue : decimal.MinValue;
        var integer = AtomicValue.OfInteger(new BigInteger(limit));
        var outside = AtomicValue.OfInteger(integer.Integer + sign);
        var boundary = AtomicValue.OfDecimal(limit);
        var map = MapItem.Empty.Put(integer, Sequences.One(integer));
        Assert.Same(integer, Assert.Single(map.Get(boundary)!));
        Assert.Null(map.Get(outside));
        Assert.Equal(0, Comparison.CompareNumeric(integer, boundary));
        Assert.Equal(sign, Comparison.CompareNumeric(outside, boundary));
        Assert.Equal(limit, Assert.IsType<DecimalValue>(Casting.Cast(integer, AtomicTypes.Decimal)).Decimal);
        Assert.Equal("FOCA0001", Assert.Throws<XdmException>(() => Casting.Cast(outside, AtomicTypes.Decimal)).Code);
    }

    private static string Run(string body, bool forward, bool saved = false)
    {
        string stylesheet = $$"""
            <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:err="http://www.w3.org/2005/xqt-errors">
              <xsl:mode streamable="yes"/><xsl:output method="text"/>
              <xsl:param name="key" select="'same'"/>
              <xsl:template match="/"><xsl:try>{{body}}<xsl:catch errors="err:XTDE3365">caught</xsl:catch></xsl:try></xsl:template>
            </xsl:stylesheet>
            """;
        var transform = new XslCompiledTransform();
        var settings = new XsltSettings { StreamedExecution = forward, EnableEvaluate = true, StreamingBufferCapacity = 1 };
        if (saved)
        {
#if NET9_0_OR_GREATER
            using var assembly = new MemoryStream();
            transform.CompileToAssembly(XmlReader.Create(new StringReader(stylesheet)), settings, null, "MapHost", "Saved.MapHost", assembly);
            transform.Load(Assembly.Load(assembly.ToArray()).GetType("Saved.MapHost", true)!);
#endif
        }
        else transform.Load(XmlReader.Create(new StringReader(stylesheet)), settings, null);
        using var input = XmlReader.Create(new StringReader("<doc><row/></doc>"));
        using var output = new StringWriter();
        transform.Transform(input, null, output);
        return output.ToString();
    }
}
