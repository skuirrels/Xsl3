// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System.IO;
using System.Xml;
using System.Xml.Schema;
using Xunit;

namespace Xsl3.Tests;

public sealed class KeyEncodingTests
{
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

    private static string Run(string body, XmlReader input, bool schemaAware = false)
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
        transform.Transform(input, null, output);
        return output.ToString();
    }
}
