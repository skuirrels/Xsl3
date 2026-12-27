// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System.IO;
using System.Text;
using System.Xml;
using System.Xml.XPath;
using Xsl3.Runtime;
using Xunit;
using Stock = System.Xml.Xsl.XslCompiledTransform;

namespace Xsl3.Tests;

public sealed class PreparsedCopyTests
{
    private const string Identity = """
        <xsl:stylesheet version="1.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
          <xsl:template match="@*|node()">
            <xsl:copy><xsl:apply-templates select="@*|node()"/></xsl:copy>
          </xsl:template>
        </xsl:stylesheet>
        """;

    private static XPathDocument Parse(string xml)
    {
        using var input = XmlReader.Create(new StringReader(xml));
        return new XPathDocument(input, XmlSpace.Preserve);
    }

    private static void Compare(string stylesheet, string xml)
    {
        XPathDocument input = Parse(xml);
        var stock = new Stock();
        var candidate = new XslCompiledTransform();
        using (var reader = XmlReader.Create(new StringReader(stylesheet))) stock.Load(reader);
        using (var reader = XmlReader.Create(new StringReader(stylesheet))) candidate.Load(reader);

        using var expected = new MemoryStream();
        using var actual = new MemoryStream();
        stock.Transform(input, null, expected);
        candidate.Transform(input, null, actual);
        Assert.Equal(expected.ToArray(), actual.ToArray());
    }

    [Fact]
    public void CopyPreservesMixedContentAndNamespaceResets()
    {
        Compare(Identity, """
            <r><a x="&amp;" y="&#xD;" z=""/><b/>before<!--c--><?p i?>after
              <parent xmlns="urn:p" xmlns:q="urn:q">
                <child xmlns="" a="one" q:a="two"><q:inner/></child>
              </parent><end/>
            </r>
            """);
    }

    [Fact]
    public void UnqualifiedAttributeCopiesRespectDuplicateReplacement()
    {
        Compare("""
            <xsl:stylesheet version="1.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
              <xsl:template match="/">
                <out a="old"><xsl:for-each select="r/*/@*"><xsl:copy/></xsl:for-each></out>
              </xsl:template>
            </xsl:stylesheet>
            """, """<r><x a="one" b="two"/><y a="last" b=""/></r>""");
    }

    [Fact]
    public void ShortAndMultibyteNamesAcrossWriterBuffers()
    {
        var xml = new StringBuilder("<r>");
        for (int i = 0; i < 500; i++)
        {
            xml.Append("<abcdefghijklmno a雪='😀'><abcdefghijklmnop/><naïve>雪</naïve></abcdefghijklmno>");
        }
        Compare(Identity, xml.Append("</r>").ToString());
    }

    [Fact]
    public void AttributeContentIteratorStopsAtTheLastAttributeAndCanBeReused()
    {
        var nav = Parse("<r><a x='1' y='2'/><b z='3'>text<c/></b><d/></r>").CreateNavigator();
        Assert.True(nav.MoveToFirstChild());
        Assert.True(nav.MoveToFirstChild());
        var iterator = new AttributeContentIterator();
        iterator.Create(nav);
        Assert.True(iterator.MoveNext());
        Assert.Equal("x", iterator.Current.Name);
        Assert.True(iterator.MoveNext());
        Assert.Equal("y", iterator.Current.Name);
        Assert.False(iterator.MoveNext());
        Assert.False(iterator.MoveNext());
        Assert.Equal("a", nav.Name);

        Assert.True(nav.MoveToNext());
        iterator.Create(nav);
        Assert.True(iterator.MoveNext());
        Assert.Equal("z", iterator.Current.Name);
        Assert.True(iterator.MoveNext());
        Assert.Equal(XPathNodeType.Text, iterator.Current.NodeType);
        Assert.True(iterator.MoveNext());
        Assert.Equal("c", iterator.Current.Name);
        Assert.False(iterator.MoveNext());
        Assert.True(nav.MoveToNext());
        iterator.Create(nav);
        Assert.False(iterator.MoveNext());
    }
}
