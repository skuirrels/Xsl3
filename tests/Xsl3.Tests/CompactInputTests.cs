// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System.IO;
using System.Text;
using System.Xml;
using System.Xml.XPath;
using Xsl3.Tree;
using Xunit;

namespace Xsl3.Tests;

public sealed class CompactInputTests
{
    private static CompactDocument Load(string xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml));
        var document = CompactDocument.Load(reader, XmlSpace.Preserve);
        Assert.True(reader.EOF);
        return document;
    }

    private sealed class ShortReadReader(XmlNode node) : XmlNodeReader(node)
    {
        public override bool CanReadValueChunk => true;
        private int _offset;
        public override bool Read()
        {
            _offset = 0;
            return base.Read();
        }

        public override int ReadValueChunk(char[] buffer, int index, int count)
        {
            if (count == 0 || _offset >= Value.Length) return 0;
            buffer[index] = Value[_offset++];
            return 1;
        }
    }

    [Fact]
    public void CustomReadersCanReturnOneCharacterAtATime()
    {
        var input = new XmlDocument();
        input.LoadXml("<r>whole text</r>");
        using var reader = new ShortReadReader(input);
        Assert.Equal(input.InnerText, CompactDocument.Load(reader, XmlSpace.Preserve).CreateNavigator().Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(32)]
    [InlineData(126)]
    [InlineData(127)]
    [InlineData(128)]
    [InlineData(129)]
    [InlineData(4095)]
    [InlineData(65536)]
    public void SplitCharactersAndReferencesInAttributesAndText(int length)
    {
        string start = new('x', length);
        string encoded = start + "🦊&amp;&#xD;&#x9;" + start + "&#x1F41D;";
        string expected = start + "🦊&\r\t" + start + "🐝";
        var nav = Load($"<r first='{encoded}' next='ok'>{encoded}<e/></r>").CreateNavigator();
        Assert.True(nav.MoveToFirstChild());
        Assert.Equal(expected, nav.GetAttribute("first", ""));
        Assert.Equal("ok", nav.GetAttribute("next", ""));
        Assert.True(nav.MoveToFirstChild());
        Assert.Equal(expected, nav.Value);
        Assert.True(nav.MoveToNext());
        Assert.True(nav.IsEmptyElement);
    }

    [Fact]
    public void EmptyAttributeAndLongIndentationAcrossReaderBuffers()
    {
        string indent = "\n" + new string(' ', 10000);
        var xml = $"<r a='' b='x'>{indent}<child/>{indent}</r>";
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using var reader = XmlReader.Create(input);
        var nav = CompactDocument.Load(reader, XmlSpace.Preserve).CreateNavigator();
        Assert.True(nav.MoveToChild("r", ""));
        Assert.True(nav.MoveToAttribute("a", ""));
        Assert.Equal("", nav.Value);
        Assert.True(nav.MoveToParent());
        Assert.Equal("x", nav.GetAttribute("b", ""));
        Assert.True(nav.MoveToFirstChild());
        Assert.Equal(indent, nav.Value);
        Assert.True(nav.MoveToNext());
        Assert.True(nav.MoveToNext());
        Assert.Equal(indent, nav.Value);
    }

    [Fact]
    public void WithNoDeclarationsOnlyAllIncludesTheImplicitXmlNamespace()
    {
        var element = Load("<r><nested><leaf/></nested></r>").CreateNavigator().SelectSingleNode("//leaf")!;
        var nav = element.Clone();
        Assert.False(nav.MoveToFirstNamespace(XPathNamespaceScope.Local));
        Assert.False(nav.MoveToFirstNamespace(XPathNamespaceScope.ExcludeXml));
        Assert.True(nav.IsSamePosition(element));
        Assert.True(nav.MoveToFirstNamespace(XPathNamespaceScope.All));
        Assert.Equal("xml", nav.LocalName);
        Assert.Equal("http://www.w3.org/XML/1998/namespace", nav.Value);
        Assert.False(nav.MoveToNextNamespace(XPathNamespaceScope.All));
    }

    [Fact]
    public void NamesSharingSlotsRemainDistinctAcrossPrefixesAndNavigatorClones()
    {
        const string xml = "<r xmlns:a='u' xmlns:b='v' xmlns:c='u'><aa a:x='one' b:x='two' x='three' ab='four' aa='five'/><ab/><a:x/><b:x/><c:x/></r>";
        var nav = Load(xml).CreateNavigator();
        Assert.True(nav.MoveToChild("r", ""));
        Assert.True(nav.MoveToChild("aa", ""));
        var clone = nav.Clone();
        Assert.Equal("one", nav.GetAttribute("x", "u"));
        Assert.Equal("two", nav.GetAttribute("x", "v"));
        Assert.Equal("three", nav.GetAttribute("x", ""));
        Assert.Equal("four", nav.GetAttribute("ab", ""));
        Assert.True(nav.MoveToAttribute("aa", ""));
        Assert.Equal("five", nav.Value);
        Assert.False(clone.MoveToAttribute("ac", ""));
        Assert.True(clone.MoveToNext("ab", ""));
        Assert.True(clone.MoveToNext("x", "u"));
        Assert.Equal("a:x", clone.Name);
        Assert.True(clone.MoveToNext("x", "u"));
        Assert.Equal("c:x", clone.Name);
        Assert.Equal("five", nav.Value);
    }

    [Fact]
    public void AdjacentTextIsMergedBeforeInterning()
    {
        var doc = Load("<r a='before&amp;after'>before<![CDATA[&]]>after<!--c--><?p i?></r>");
        Assert.Equal(new[] { "before&after", "c", "i" }, doc._values);
        var nav = doc.CreateNavigator().SelectSingleNode("/r")!;
        string attribute = nav.GetAttribute("a", "");
        Assert.True(nav.MoveToFirstChild());
        Assert.Same(attribute, nav.Value);
        Assert.True(nav.MoveToNext());
        Assert.Equal(XPathNodeType.Comment, nav.NodeType);
        Assert.True(nav.MoveToNext());
        Assert.Equal(XPathNodeType.ProcessingInstruction, nav.NodeType);
    }

    [Fact]
    public void EmptyElementsRetainNamespacesIdsAndWhitespaceWithEqualLengths()
    {
        const string xml = "<?xml version='1.0'?>\n<r xmlns:a='u' xmlns:b='v'>  <a:x a:n='1' n='2' xml:id='  i  '/>\n\t<b:x b:n='3'/><x xml:space='preserve'>  </x></r>\n";
        var nav = Load(xml).CreateNavigator();
        Assert.True(nav.MoveToChild("r", ""));
        Assert.True(nav.MoveToChild("x", "u"));
        Assert.Equal("i", nav.GetAttribute("id", "http://www.w3.org/XML/1998/namespace"));
        Assert.Equal("a:x", nav.Name);
        Assert.Equal("1", nav.GetAttribute("n", "u"));
        Assert.Equal("2", nav.GetAttribute("n", ""));
        Assert.True(nav.MoveToNext());
        Assert.Equal("\n\t", nav.Value);
        Assert.True(nav.MoveToNext());
        Assert.Equal("b:x", nav.Name);
        Assert.Equal("3", nav.GetAttribute("n", "v"));
        Assert.True(nav.MoveToNext());
        Assert.True(nav.MoveToFirstChild());
        Assert.Equal(XPathNodeType.SignificantWhitespace, nav.NodeType);
        nav.MoveToRoot();
        Assert.Equal("  \n\t  ", nav.Value);
    }

    [Theory]
    [InlineData(1024)]
    [InlineData(8192)]
    [InlineData(65537)]
    public void FinishedTreesOwnColumnsAfterFailuresAndReuse(int count)
    {
        string Input(char marker, bool complete)
        {
            var xml = new StringBuilder("<r>");
            for (int i = 0; i < count; i++)
                xml.Append(System.FormattableString.Invariant($"<v a='{marker}{i}' b='b' c='c' d='d'>{i}</v>"));
            if (complete) xml.Append("</r>");
            return xml.ToString();
        }

        var first = Load(Input('a', true));
        Assert.Throws<XmlException>(() => Load(Input('b', false)));
        var last = Load(Input('c', true));
        var index = (count - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var (doc, marker) in new[] { (first, "a"), (last, "c") })
        {
            var row = doc.CreateNavigator().SelectSingleNode("/r/v[last()]")!;
            Assert.Equal(marker + index, row.GetAttribute("a", ""));
            Assert.Equal("d", row.GetAttribute("d", ""));
            Assert.Equal(index, row.Value);
            Assert.True(row.MoveToParent());
            Assert.Equal("r", row.Name);
        }
    }
}
