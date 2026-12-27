// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Schema;
using Xsl3.Tree;
using Xunit;

namespace Xsl3.Tests;

public sealed class KeyEncodingTests
{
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
