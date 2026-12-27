// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System.IO;
using System.Security;
using System.Xml;
using System.Xml.XPath;
using Xsl3.XPath31.Functions;
using Xsl3.Xdm;
using Xunit;

namespace Xsl3.Tests;

public class JsonConversionTests
{
    private const string BaseUri = "https://example.org/tests/convert.xsl";

    [Theory]
    [InlineData("😀")]
    [InlineData(@"\uD83D\uDE00")]
    public void LiteralAndEscapedPairsAreOneCharacterInKeysAndValues(string pair)
    {
        string json = $$"""{"a{{pair}}":"x{{pair}}y"}""";
        Assert.Equal("x😀y", Run("parse-json($s)('a😀')", json));
        Assert.Equal("a😀|x😀y", Run("json-to-xml($s)/*/* ! (@key, string(.))", json));
        Assert.Equal("a😀|x😀y", Run("json-to-xml($s, map{'validate':true()})/*/* ! (@key, string(.))", json, schema: true));
        Assert.Equal("x😀y", Run("parse-json(xml-to-json(json-to-xml($s, map{'escape':true()})))('a😀')", json));
    }

    [Fact]
    public void EscapedStringsRetainBothSpellingAndDecodedDuplicateKeys()
    {
        const string json = """{"a\tb":"line\n\uD83D\uDE00"}""";
        // Check the decoded LF before the text serializer applies platform line endings.
        const string decoded = "108|105|110|101|10|128512"; // line + LF + U+1F600
        Assert.Equal(decoded, Run("string-to-codepoints(parse-json($s)('a' || codepoints-to-string(9) || 'b'))", json));
        Assert.Equal(@"line\n😀", Run(@"parse-json($s,map{'escape':true()})('a\tb')", json));
        Assert.Equal(decoded, Run("string-to-codepoints(json-to-xml($s)/*/*)", json));
        const string duplicate = """{"a\tb":1,"a\u0009b":2}""";
        Assert.Equal("FOJS0003", Assert.Throws<XdmException>(() =>
            Run("json-to-xml($s,map{'escape':true(),'duplicates':'reject'})", duplicate)).Code);
    }

    [Fact]
    public void MixedPairSpellingsAreDuplicateKeys()
    {
        const string json = """{"😀":1,"\uD83D\uDE00":2}""";
        Assert.Equal("FOJS0003", Assert.Throws<XdmException>(() => Run("json-to-xml($s,map{'duplicates':'reject'})", json)).Code);
        Assert.Equal("1", Run("json-to-xml($s,map{'duplicates':'use-first'})", json));
        Assert.Equal("2", Run("count(json-to-xml($s)/*/*)", json));
    }

    [Fact]
    public void FallbackOnlyRunsForInvalidCharacters()
    {
        const string options = "map{'fallback':function($bad){'!'}}";
        foreach (string json in new[] { "\"😀\\uD800x\\uDC00😀\"", "\"😀\uD800x\uDC00😀\"" })
        {
            Assert.Equal("😀!x!😀", Run($"parse-json($s,{options})", json));
            Assert.Equal("😀!x!😀", Run($"json-to-xml($s,{options})", json));
        }
    }

    [Theory]
    [InlineData(@" \t\n\r", XPathNodeType.Whitespace)]
    [InlineData(@" \t\u00a0", XPathNodeType.Text)]
    [InlineData(@" \t<>&", XPathNodeType.Text)]
    public void StringNodeKindMatchesXmlReader(string encoded, XPathNodeType expected)
    {
        var context = new FunctionContext(0, (_, _) => 0);
        var convert = FunctionLibrary.Find(QName.Ns.Fn, "json-to-xml", 1)!;
        foreach (int padding in new[] { 0, 50000 })
        {
            var value = AtomicValue.OfString(new string(' ', padding) + "\"" + encoded + "\"");
            var node = Assert.IsAssignableFrom<XPathNavigator>(Assert.Single(convert.Invoke(context, [Sequences.One(value)])));
            Assert.True(node.MoveToFirstChild());
            Assert.True(node.MoveToFirstChild());
            Assert.Equal(expected, node.NodeType);
        }
    }

    [Fact]
    public void SmallAndLargeTreesPreserveSerializationTypesAndUris()
    {
        const string json = """{"k\t\n\r":[""," \n\t","\r\n","<&","a😀b",null,{},[],false,-2.50e3]}""";
        foreach (string options in new[] { "", ",map{'escape':true()}", ",map{'validate':true()}" })
        {
            string expression = "json-to-xml($s" + options + ") ! (serialize(.), base-uri(.), base-uri(/*/*/*[1]), " +
                "empty(document-uri(.)), namespace-uri-for-prefix('', /*/*/*[1]), xml-to-json(.))";
            string expected = Run(expression, json, schema: true);
            // JSON whitespace changes the input size without changing the value.
            foreach (int size in new[] { 42499, 42500, 100000 })
                Assert.Equal(expected, Run(expression, json.PadRight(size), schema: true));
        }
    }

    [Fact]
    public void LargeTreeRetainsDuplicateAndFallbackPolicies()
    {
        string json = """{"a":"\u0001","a":"x"}""".PadRight(50000);
        Assert.Equal("FOJS0003", Assert.Throws<XdmException>(() => Run("json-to-xml($s,map{'duplicates':'reject'})", json)).Code);
        Assert.Equal("!", Run("json-to-xml($s,map{'duplicates':'use-first','fallback':function($c){'!'}})", json));
        Assert.Equal("2", Run("count(json-to-xml($s)/*/*)", json));
    }

    [Fact]
    public void SerializedEmptyStringsKeepExplicitEndTags()
    {
        const string ns = "http://www.w3.org/2005/xpath-functions";
        Assert.Equal($"<string xmlns=\"{ns}\"></string>", Run("serialize(json-to-xml($s))", "\"\""));
        Assert.Equal($"<map xmlns=\"{ns}\"><string key=\"\"></string></map>",
            Run("serialize(json-to-xml($s))", """{"":""}"""));
    }

    [Fact]
    public void EscapedKeysAndValuesSurviveTheDirectTreeWriter()
    {
        const string json = """{"a\u0001":"b\u0001","plain":"café","quote":"\"\\\n"}""";
        const string call = "json-to-xml($s,map{'escape':true()})";
        Assert.Equal("true|true|0", Run(call + "/* ! (*[1]/@escaped-key, *[1]/@escaped, count(*[2]/@escaped))", json));
        Assert.Equal(json, Run("xml-to-json(" + call + ")", json));
    }

    [Theory]
    [InlineData("\"plain")]
    [InlineData("\"trailing\\")]
    [InlineData("\"before\u0001after\"")]
    public void StringScanKeepsSyntaxErrors(string json)
    {
        Assert.Equal("FOJS0001", Assert.Throws<XdmException>(() => Run("json-to-xml($s)", json)).Code);
    }

    [Fact]
    public void DocumentRetainsBaseUriNamespaceAndCharacterReferences()
    {
        const string json = """{"x\t\n\r":"\r\n\t","empty":"","plain":"a<&"}""";
        const string call = "json-to-xml($s)";
        Assert.Equal(BaseUri + "|" + BaseUri + "|true|http://www.w3.org/2005/xpath-functions",
            Run(call + " ! (base-uri(.), base-uri(/*/*[1]), empty(document-uri(.)), namespace-uri-for-prefix('', /*/*[1]))", json));
        Assert.Equal("120|9|10|13|13|10|9|0|a<&", Run(call + "/* ! (string-to-codepoints(*[1]/@key), string-to-codepoints(*[1]), count(*[2]/text()), string(*[3]))", json));
    }

    [Theory]
    [InlineData("<string key='k' extra='1'>text</string>")]
    [InlineData("<string extra='1' key='k'>text</string>")]
    [InlineData("<string xmlns:m='urn:meta' m:key='k'>text</string>")]
    [InlineData("<string key='k'><null/></string>")]
    [InlineData("<number key='k'>1<null/>2</number>")]
    [InlineData("<null key='k'> </null>")]
    [InlineData("<null key=''/><null key=''/>")]
    public void SimpleMemberChecksDoNotBypassValidation(string contents)
    {
        string xml = $"<map xmlns='http://www.w3.org/2005/xpath-functions'>{contents}</map>";
        foreach (bool forward in new[] { false, true })
        {
            Assert.Equal("FOJS0006", Assert.Throws<XdmException>(() => Run("xml-to-json(.)", "", xml, forward)).Code);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ConversionPreservesPositionAcrossMembers(bool forward)
    {
        const string xml = """
            <map xmlns="http://www.w3.org/2005/xpath-functions" xmlns:m="urn:meta">
              <string key="" m:attr="v">a<!--c-->b</string>
              <array key="n"><map><number key="id">1</number></map><null/></array>
              <string key="a\u002fb" escaped-key="true" escaped="true">q\t</string>
            </map>
            """;
        Assert.Equal("""{"":"ab","n":[{"id":1},null],"a\u002fb":"q\t"}""", Run("xml-to-json(.)", "", xml, forward));
    }

    private static string Run(string expr, string json, string xml = "<root/>", bool forward = false, bool schema = false)
    {
        string sheet = $$"""
            <xsl:stylesheet xmlns:xsl="http://www.w3.org/1999/XSL/Transform" version="3.0">
              {{(forward ? "<xsl:mode streamable='yes'/>" : "")}}
              <xsl:param name="s"/>
              <xsl:output method="text"/>
              <xsl:template match="/"><xsl:value-of select="{{SecurityElement.Escape(expr)}}" separator="|"/></xsl:template>
            </xsl:stylesheet>
            """;
        var transform = new XslCompiledTransform();
        using var source = XmlReader.Create(new StringReader(sheet), null, BaseUri);
        transform.Load(source, new XsltSettings { StreamedExecution = forward, SchemaAware = schema }, null);
        using var input = XmlReader.Create(new StringReader(xml));
        using var output = new StringWriter();
        var args = new XsltArgumentList();
        args.AddParam("s", "", json);
        transform.Transform(input, args, output);
        return output.ToString();
    }
}
