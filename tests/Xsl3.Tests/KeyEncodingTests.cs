// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Schema;
using System.Xml.XPath;
using Xsl3.IlGen;
using Xsl3.Qil;
using Xsl3.Runtime;
using Xsl3.Tree;
using Xsl3.XPath31.Functions;
using Xunit;

namespace Xsl3.Tests;

public sealed class KeyEncodingTests
{
    [Fact]
    public void StandaloneIntegerArithmeticStillAtomizesArraysAndRejectsMultipleItems()
    {
        using var input = XmlReader.Create(new StringReader("<doc n='  +127 '/>"));
        Assert.Equal("12|129|true|XPTY0004", Run("""
            <xsl:template match="/doc" xmlns:xs="http://www.w3.org/2001/XMLSchema"
              xmlns:err="http://www.w3.org/2005/xqt-errors">
              <xsl:value-of select="xs:integer(@n) idiv 10, xs:integer(@n) + [2],
                empty(xs:integer(@n) * ())" separator="|"/>
              <xsl:text>|</xsl:text>
              <xsl:try>
                <xsl:value-of select="xs:integer(@n) + [1,2]"/>
                <xsl:catch><xsl:value-of select="local-name-from-QName($err:code)"/></xsl:catch>
              </xsl:try>
            </xsl:template>
            """, input));
    }

    [Fact]
    public void CountingAConditionalOutsideKeyStillChecksTheRoot()
    {
        using var input = XmlReader.Create(new StringReader("<doc/>"));
        Assert.Equal("XPDY0050", Run("""
            <xsl:template match="/doc" xmlns:err="http://www.w3.org/2005/xqt-errors">
              <xsl:variable name="el" as="element()"><e/></xsl:variable>
              <xsl:for-each select="$el">
                <xsl:try>
                  <xsl:value-of select="count(if (self::e) then (/) else ())"/>
                  <xsl:catch><xsl:value-of select="local-name-from-QName($err:code)"/></xsl:catch>
                </xsl:try>
              </xsl:for-each>
            </xsl:template>
            """, input));
    }

    [Theory]
    [InlineData("count(sum(n ! (1 idiv 0)))", "FOAR0001")]
    [InlineData("exists(sum(n ! (1 idiv 0)))", "FOAR0001")]
    [InlineData("empty(sum(n ! (xs:date('2001-01-01') + xs:dayTimeDuration('P1D'))))", "FORG0006")]
    public void InspectingSumCardinalityStillRaisesErrors(string select, string expected)
    {
        using var input = XmlReader.Create(new StringReader("<doc><n>1</n><n>2</n></doc>"));
        Assert.Equal(expected, Run($$"""
            <xsl:template match="/doc" xmlns:xs="http://www.w3.org/2001/XMLSchema"
              xmlns:err="http://www.w3.org/2005/xqt-errors">
              <xsl:try>
                <xsl:value-of select="{{select}}"/>
                <xsl:catch><xsl:value-of select="local-name-from-QName($err:code)"/></xsl:catch>
              </xsl:try>
            </xsl:template>
            """, input));
    }

    [Fact]
    public void NamespaceLookupsUseDocumentOrderForSingleAndRepeatedValues()
    {
        var doc = new XmlDocument();
        using var input = XmlReader.Create(new StringReader(
            "<doc xmlns:p='urn:p' xmlns:q='urn:q'><n xmlns:r='urn:r' xmlns:s='urn:s'/></doc>"));
        doc.Load(input);
        using var stylesheet = XmlReader.Create(new StringReader("""
            <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
              <xsl:output method="text"/>
              <xsl:key name="k" match="namespace-node()" use="'a'"/>
              <xsl:template match="/doc">
                <xsl:value-of select="string-join(key('k','a') ! name(.), ','),
                  string-join(key('k',('a','a')) ! name(.), ',')" separator="|"/>
              </xsl:template>
            </xsl:stylesheet>
            """));
        var transform = new XslCompiledTransform();
        transform.Load(stylesheet, new XsltSettings { StreamedExecution = false }, null);
        using var output = new StringWriter();
        transform.Transform(doc, null, output);
        string[] sequences = output.ToString().Split('|');
        Assert.Equal(2, sequences.Length);
        Assert.Equal(8, sequences[0].Split(',').Length);
        Assert.Equal(sequences[1], sequences[0]);
    }

    [Fact]
    public void IdenticalKeysInDifferentDocumentsUseSeparateIndexes()
    {
        using var input = XmlReader.Create(new StringReader("<doc><row id='x'>first</row></doc>"));
        var arguments = new XsltArgumentList();
        arguments.AddParam("other", "", CompactDocument.Load(
            new StringReader("<doc><row id='x'>second</row></doc>")).CreateNavigator());
        Assert.Equal("first|first|second|first|second", Run("""
            <xsl:param name="other"/>
            <xsl:key name="k" match="row" use="@id"/>
            <xsl:template match="/doc">
              <xsl:value-of select="key('k','x'), key('k','x',row), key('k','x',$other),
                key('k','x'), key('k','x',$other)" separator="|"/>
            </xsl:template>
            """, input, arguments: arguments));
    }

    [Fact]
    public void ArithmeticSumsPreserveEmptyZeroDurationsAndErrors()
    {
        using var input = XmlReader.Create(new StringReader("<doc><n>2</n><n>3</n></doc>"));
        Assert.Equal("0|true|P5D|FORG0006|FOAR0002", Run("""
            <xsl:template match="/doc" xmlns:xs="http://www.w3.org/2001/XMLSchema"
              xmlns:err="http://www.w3.org/2005/xqt-errors">
              <xsl:value-of select="sum(absent ! (xs:decimal(.) * 2)),
                sum(absent ! (xs:decimal(.) * 2)) instance of xs:integer,
                sum(n ! (xs:dayTimeDuration('P1D') * xs:integer(.)))" separator="|"/>
              <xsl:text>|</xsl:text>
              <xsl:try>
                <xsl:value-of select="sum(n ! (xs:date('2001-01-01') + xs:dayTimeDuration('P1D')))"/>
                <xsl:catch><xsl:value-of select="local-name-from-QName($err:code)"/></xsl:catch>
              </xsl:try>
              <xsl:text>|</xsl:text>
              <xsl:try>
                <xsl:value-of select="sum(n ! (xs:decimal('50000000000000000000000000000') + xs:integer(.)))"/>
                <xsl:catch><xsl:value-of select="local-name-from-QName($err:code)"/></xsl:catch>
              </xsl:try>
            </xsl:template>
            """, input));
    }

    [Fact]
    public void ASharedKeyConversionCannotBeOverwrittenByItsConsumer()
    {
        var data = new XmlQueryStaticData(new XmlWriterSettings(), Array.Empty<WhitespaceRule>(),
            new StaticDataManager()) { Xslt2 = true };
        var library = new XmlQueryRuntime(data, XslCompiledTransform.AbsentInput, XmlResolver.ThrowingResolver,
            null, new XmlCachedSequenceWriter()).XsltFunctions;
        var node = CompactDocument.Load(new StringReader("<doc>item</doc>")).CreateNavigator();
        Assert.True(node.MoveToFirstChild());
        XPathItem[] values = { node };
        for (int i = 0; i < 800; i++) library.X31KeyValues(values, Collation.CodepointUri, false);

        var first = library.X31KeyValues(values, Collation.CodepointUri, false);
        var second = library.X31KeyValues(values, Collation.CodepointUri, false);
        Assert.Same(first, second);
        XPathItem original = Assert.Single(first);
        Assert.Throws<NotSupportedException>(() => first[0] = node);
        Assert.Throws<NotSupportedException>(() => first.Clear());
        Assert.Same(original, Assert.Single(second));
    }

    [Fact]
    public void RepeatedLookupsPreserveOrderAcrossSortsUnionsAndSubtrees()
    {
        using var input = XmlReader.Create(new StringReader("""
            <doc lookup="either">
              <group><row id="b"><k>x</k><k>x</k></row><row id="a"><k>x</k><k>y</k></row></group>
              <group><row id="c"><k>y</k></row><row id="d"><k>x</k></row></group>
            </doc>
            """));
        Assert.Equal("abd|bad|3|2|0|0|4|bacd|bad|3", Run("""
            <xsl:key name="one" match="row" use="k"/>
            <xsl:key name="either" match="row" use="k"/>
            <xsl:key name="either" match="row" use="k[1]"/>
            <xsl:template match="/doc">
              <xsl:for-each select="key('one', 'x')">
                <xsl:sort select="@id"/><xsl:value-of select="@id"/>
              </xsl:for-each>
              <xsl:text>|</xsl:text>
              <xsl:value-of select="string-join(key('one', 'x')/@id, ''),
                count(key('one', 'x')), count(key('one', 'x', group[1])),
                count(key('one', ())), count(key('one', 'missing')),
                count(key('one', ('y','x','x'))), string-join(key('one', ('y','x','x'))/@id, ''),
                string-join(key('either', 'x')/@id, ''), count(key(@lookup, 'x'))" separator="|"/>
            </xsl:template>
            """, input));
    }

    [Fact]
    public void KeyAndNumericConversionsStayDistinctAfterRepeatedHitsAndErrors()
    {
        const int count = 800;
        var xml = new StringBuilder("<doc><item id='+007'/><item id='7'/>");
        for (int i = 0; i < count; i++) xml.Append("<row ref='+007' qty='2'/>");
        xml.Append("<bad>2.5</bad></doc>");
        using var input = XmlReader.Create(new StringReader(xml.ToString()));
        string result = Run("""
            <xsl:key name="k" match="item" use="@id"/>
            <xsl:template match="/doc" xmlns:xs="http://www.w3.org/2001/XMLSchema"
              xmlns:err="http://www.w3.org/2005/xqt-errors">
              <xsl:value-of select="sum(row ! (xs:decimal(key('k', @ref)/@id) * xs:integer(@qty)))"/>
              <xsl:variable name="number" select="xs:integer(row[1]/@ref)"/>
              <xsl:text>|</xsl:text>
              <xsl:value-of select="key('k', row[1]/@ref)/@id, xs:decimal(row[1]/@ref) instance of xs:integer,
                $number instance of xs:integer, $number, xs:decimal(bad)" separator="|"/>
              <xsl:text>|</xsl:text>
              <xsl:try>
                <xsl:value-of select="xs:integer(bad)"/>
                <xsl:catch><xsl:value-of select="local-name-from-QName($err:code)"/></xsl:catch>
              </xsl:try>
              <xsl:text>|</xsl:text><xsl:value-of select="xs:decimal(bad)"/>
            </xsl:template>
            """, input);
        Assert.Equal(System.FormattableString.Invariant($"{count * 7 * 2}|+007|false|true|7|2.5|FORG0001|2.5"), result);
    }

    [Fact]
    public void TheSameStoredTextCanBeAKeyAndADecimal()
    {
        const string lexical = "  +0012.50  ";
        const int rows = 800;
        var xml = new StringBuilder($"<doc><price id='{lexical}'/>");
        for (int i = 0; i < rows; i++) xml.Append($"<row ref='{lexical}'/>");
        xml.Append("<bad>12e2</bad><overflow>9999999999999999999999999999999999999</overflow></doc>");
        using var input = XmlReader.Create(new StringReader(xml.ToString()));
        string result = Run("""
            <xsl:key name="prices" match="price" use="@id"/>
            <xsl:template match="/doc" xmlns:xs="http://www.w3.org/2001/XMLSchema"
              xmlns:err="http://www.w3.org/2005/xqt-errors">
              <xsl:value-of select="sum(row ! xs:decimal(key('prices', @ref)/@id))"/>
              <xsl:text>|</xsl:text>
              <xsl:value-of select="count(key('prices', row[last()]/@ref))"/>
              <xsl:for-each select="bad | overflow">
                <xsl:text>|</xsl:text>
                <xsl:try>
                  <xsl:value-of select="xs:decimal(.)"/>
                  <xsl:catch><xsl:value-of select="local-name-from-QName($err:code)"/></xsl:catch>
                </xsl:try>
              </xsl:for-each>
            </xsl:template>
            """, input);
        Assert.Equal(System.FormattableString.Invariant($"{rows * 12.5m:0}|1|FORG0001|FOCA0001"), result);
    }

    [Fact]
    public void RepeatedKeysSurviveValueIndexCollisionsAndDocumentChanges()
    {
        var xml = new StringBuilder("<doc>");
        const int count = 4100;
        for (int i = 0; i < count; i++)
            xml.Append(System.FormattableString.Invariant($"<row id='k{i}'><key>k{i}</key></row>"));
        xml.Append("<row id='ab'><key>a<t/>b</key></row></doc>");
        using var input = XmlReader.Create(new StringReader(xml.ToString()));

        // The secondary documents each start value numbering from zero.
        // Alternating them must never reuse an atom for a different string.
        var arguments = new XsltArgumentList();
        arguments.AddParam("a", "", CompactDocument.Load(new StringReader("<q>k0</q>")).CreateNavigator());
        arguments.AddParam("b", "", CompactDocument.Load(new StringReader("<q>k1</q>")).CreateNavigator());
        string result = Run("""
            <xsl:param name="a"/>
            <xsl:param name="b"/>
            <xsl:key name="by-id" match="row" use="@id"/>
            <xsl:template match="/doc">
              <xsl:value-of select="count(row[key('by-id', key) is .])"/>
              <xsl:text>|</xsl:text>
              <xsl:value-of select="key('by-id', $a/q)/@id, key('by-id', $b/q)/@id,
                key('by-id', $a/q/text())/@id, key('by-id', row[last()]/key)/@id"/>
            </xsl:template>
            """, input, arguments: arguments);
        Assert.Equal(System.FormattableString.Invariant($"{count + 1}|k0 k1 k0 ab"), result);
    }

    [Fact]
    public void CodepointKeysKeepOrderAndDistinguishMissingEmptyAndNumericValues()
    {
        using var input = XmlReader.Create(new StringReader("""
            <doc>
              <row id="one"><k>Alpha</k></row>
              <row id="two"><k>Beta</k><k>Alpha</k></row>
              <row id="three"><k>Alpha</k></row>
              <row id="numeric-string"><k>1</k></row>
              <row id="empty"><k/></row>
              <row id="missing"/>
              <query>Alpha</query>
            </doc>
            """));

        Assert.Equal("one two three|empty|0:numeric-string|one two three|one two three|two", Run("""
            <xsl:key name="ordinary" match="row" use="k"/>
            <xsl:key name="collated" match="row" use="k"
              collation="http://www.w3.org/2005/xpath-functions/collation/html-ascii-case-insensitive"/>
            <xsl:key name="composite" match="row" use="k" composite="yes"/>
            <xsl:template match="/doc">
              <xsl:value-of select="key('ordinary', query)/@id"/><xsl:text>|</xsl:text>
              <xsl:value-of select="key('ordinary', '')/@id"/><xsl:text>|</xsl:text>
              <xsl:value-of select="count(key('ordinary', 1))"/><xsl:text>:</xsl:text>
              <xsl:value-of select="key('ordinary', '1')/@id"/><xsl:text>|</xsl:text>
              <xsl:value-of select="key('ordinary', (query, 'Beta', query))/@id"/><xsl:text>|</xsl:text>
              <xsl:value-of select="key('collated', 'alpha')/@id"/><xsl:text>|</xsl:text>
              <xsl:value-of select="key('composite', ('Beta', 'Alpha'))/@id"/>
            </xsl:template>
            """, input));
    }

    [Fact]
    public void SchemaTypedKeyNodesKeepListAndNilledAtomization()
    {
        const string schema = """
            <xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">
              <xs:simpleType name="integers"><xs:list itemType="xs:integer"/></xs:simpleType>
              <xs:element name="doc"><xs:complexType><xs:sequence>
                <xs:element name="value" type="integers" nillable="true" maxOccurs="unbounded"/>
              </xs:sequence></xs:complexType></xs:element>
            </xs:schema>
            """;
        var schemas = new XmlSchemaSet();
        using (var definition = XmlReader.Create(new StringReader(schema)))
        {
            schemas.Add(null, definition);
        }

        using var input = XmlReader.Create(new StringReader("""
            <doc xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
              <value>1 2</value><value xsi:nil="true"/>
            </doc>
            """), new XmlReaderSettings { ValidationType = ValidationType.Schema, Schemas = schemas });
        Assert.Equal("1|0|0|1|0", Run("""
            <xsl:key name="typed" match="value" use="."/>
            <xsl:template match="/doc">
              <xsl:value-of select="count(key('typed', 2)), count(key('typed', '2')), count(key('typed', '')),
                count(key('typed', value[1])), count(key('typed', value[2]))" separator="|"/>
            </xsl:template>
            """, input, schemaAware: true));
    }

    private static string Run(string body, XmlReader input, bool schemaAware = false, XsltArgumentList? arguments = null)
    {
        using var stylesheet = XmlReader.Create(new StringReader($$"""
            <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
              <xsl:output method="text"/>
              {{body}}
            </xsl:stylesheet>
            """));
        var transform = new XslCompiledTransform();
        transform.Load(stylesheet, new XsltSettings { StreamedExecution = false, SchemaAware = schemaAware }, null);
        using var output = new StringWriter();
        transform.Transform(input, arguments, output);
        return output.ToString();
    }
}
