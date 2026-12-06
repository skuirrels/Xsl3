// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System;
using System.Globalization;
using System.IO;
using System.Xml;
using Xsl3.Runtime;
using Xunit;

namespace Xsl3.Tests;

public class XmlStringSortKeyTests
{
    [Theory]
    [InlineData(false, "empty prefix first second high")]
    [InlineData(true, "high first second prefix empty")]
    public void ByteKeysSortUnsignedPrefixesAndKeepDocumentOrder(bool descending, string expected)
    {
        XmlSortKey[] keys =
        [
            new XmlStringSortKey([0x80, 0x01, 0x02], descending) { Priority = 0 },
            new XmlStringSortKey([0x80, 0xF0], descending) { Priority = 1 },
            new XmlStringSortKey([0x80, 0x01], descending) { Priority = 2 },
            new XmlStringSortKey([0x80, 0x01, 0x02], descending) { Priority = 3 },
            new XmlStringSortKey([], descending) { Priority = 4 },
        ];
        string[] names = ["first", "high", "prefix", "second", "empty"];

        Array.Sort(keys, names);

        Assert.Equal(expected, string.Join(" ", names));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, -1)]
    public void MissingKeyRetainsItsCollationOrder(bool descending, int expected)
    {
        var collation = XmlCollation.Create($"http://collations.microsoft.com/en?descendingOrder={(descending ? "1" : "0")}");
        var present = new XmlStringSortKey([0x80], descending);
        var missing = new XmlEmptySortKey(collation);

        Assert.Equal(expected, Math.Sign(present.CompareTo(missing)));
        Assert.Equal(-expected, Math.Sign(missing.CompareTo(present)));
    }

    [Fact]
    public void MixedRepresentationsAreRejectedInBothDirections()
    {
        SortKey platformKey = CultureInfo.InvariantCulture.CompareInfo.GetSortKey("text");
        var platform = new XmlStringSortKey(platformKey, false);
        var bytes = new XmlStringSortKey(platformKey.KeyData, false);

        Assert.Throws<ArgumentException>("obj", () => bytes.CompareTo(platform));
        Assert.Throws<ArgumentException>("obj", () => platform.CompareTo(bytes));
    }

    [Theory]
    [InlineData(false, "2 1 4 0 3")]
    [InlineData(true, "0 3 4 1 2")]
    public void ByteKeysFromPlatformCollationKeepSwedishOrder(bool descending, string expected)
    {
        CompareInfo compare = CultureInfo.GetCultureInfo("sv-SE").CompareInfo;
        string[] values = ["ä", "b", "a", "ä", "z"];
        var keys = new XmlSortKey[values.Length];
        var positions = new int[values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            keys[i] = new XmlStringSortKey(compare.GetSortKey(values[i]).KeyData, descending) { Priority = i };
            positions[i] = i;
        }

        Array.Sort(keys, positions);

        Assert.Equal(expected, string.Join(" ", positions));
    }

    [Theory]
    [InlineData("ascending", "empty a b z first second")]
    [InlineData("descending", "first second z b a empty")]
    public void StylesheetSortUsesSwedishOrderAndStableTies(string order, string expected)
    {
        string stylesheet = $$"""
            <xsl:stylesheet version="1.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
              <xsl:output method="text"/>
              <xsl:template match="/rows">
                <xsl:for-each select="item">
                  <xsl:sort select="@key" lang="sv-SE" order="{{order}}" case-order="lower-first"/>
                  <xsl:if test="position() > 1"><xsl:text> </xsl:text></xsl:if>
                  <xsl:value-of select="@id"/>
                </xsl:for-each>
              </xsl:template>
            </xsl:stylesheet>
            """;
        using var sheet = XmlReader.Create(new StringReader(stylesheet));
        using var source = XmlReader.Create(new StringReader("""
            <rows>
              <item key="ä" id="first"/><item key="b" id="b"/><item id="empty"/>
              <item key="a" id="a"/><item key="ä" id="second"/><item key="z" id="z"/>
            </rows>
            """));
        using var output = new StringWriter();
        var transform = new XslCompiledTransform();
        transform.Load(sheet);
        transform.Transform(source, null, output);

        Assert.Equal(expected, output.ToString());
    }
}
