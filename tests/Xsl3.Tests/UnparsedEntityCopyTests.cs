// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System;
using System.IO;
using System.Xml;
using Xsl3.Xdm;
using Xunit;

namespace Xsl3.Tests;

public sealed class UnparsedEntityCopyTests
{
    private static XmlReader Source(string fileName) => XmlReader.Create(new StringReader($"""
        <!DOCTYPE doc [
          <!NOTATION png SYSTEM 'image/png'>
          <!ENTITY picture PUBLIC 'example-image' '{fileName}' NDATA png>
          <!ENTITY parsed 'text'>
        ]>
        <doc/>
        """), new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse }, "https://example.test/input/document.xml");

    [Theory]
    [InlineData("<xsl:copy><xsl:sequence select='node()'/></xsl:copy>", true)]
    [InlineData("<xsl:copy-of select='.'/>", true)]
    [InlineData("<xsl:copy-of select='.' validation='preserve'/>", true)]
    [InlineData("<xsl:copy><xsl:sequence select='node()'/></xsl:copy>", false)]
    [InlineData("<xsl:copy-of select='.'/>", false)]
    [InlineData("<xsl:copy-of select='.' validation='preserve'/>", false)]
    public void DocumentCopiesKeepUriAndPublicId(string copy, bool legacy)
    {
        using var style = XmlReader.Create(new StringReader($"""
            <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
              <xsl:output method="text"/>
              <xsl:template match="/">
                <xsl:variable name="copy" as="document-node()">{copy}</xsl:variable>
                <xsl:variable name="new" as="document-node()"><xsl:document><xsl:sequence select="$copy/*"/></xsl:document></xsl:variable>
                <xsl:value-of select="not($copy is .),
                    unparsed-entity-uri('picture', $copy/*), unparsed-entity-public-id('picture', $copy),
                    unparsed-entity-uri('parsed', $copy) = '', unparsed-entity-uri('picture', $new) = ''"/>
              </xsl:template>
            </xsl:stylesheet>
            """));
        using var input = Source("image.png");
        using var result = new StringWriter();
        var settings = new XsltSettings { StreamedExecution = false };
        if (legacy)
        {
            var transform = new XslCompiledTransform();
            transform.Load(style, settings, null);
            transform.Transform(input, null, result);
        }
        else
        {
            XdmNode document = XdmNode.Load(input);
            input.Close();
            var compiler = new XsltCompiler { Settings = settings };
            compiler.Compile(style).CreateTransformer().ApplyTemplates(document, result);
        }
        Assert.Equal("true https://example.test/input/image.png example-image true true", result.ToString());
    }

    [Fact]
    public void CopiesOfDocumentsWithTheSameBaseUriKeepTheirOwnDeclarations()
    {
        using var style = new StringReader("""
            <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
              <xsl:output method="text"/>
              <xsl:param name="other" as="document-node()"/>
              <xsl:template match="/">
                <xsl:variable name="one" as="document-node()"><xsl:copy-of select="."/></xsl:variable>
                <xsl:variable name="two" as="document-node()"><xsl:copy-of select="$other"/></xsl:variable>
                <xsl:variable name="copyOfCopy" as="document-node()"><xsl:copy-of select="$one"/></xsl:variable>
                <xsl:for-each select="($copyOfCopy, $two)">
                  <xsl:value-of select="unparsed-entity-uri('picture'), '|'" separator=""/>
                </xsl:for-each>
              </xsl:template>
            </xsl:stylesheet>
            """);
        var compiler = new XsltCompiler { Settings = new XsltSettings { StreamedExecution = false } };
        var transform = compiler.Compile(style).CreateTransformer();
        using var first = Source("first.png");
        using var second = Source("second.png");
        transform.StylesheetParameters[new QName("other")] = XdmNode.Load(second);
        using var output = new StringWriter();
        transform.ApplyTemplates(XdmNode.Load(first), output);
        Assert.Equal("https://example.test/input/first.png|https://example.test/input/second.png|", output.ToString());
    }
}
