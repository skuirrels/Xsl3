// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Xml;
using Xunit;

namespace Xsl3.Tests;

public sealed class StreamedShallowCopyTests
{
    private static string Sheet(string rules) => $$"""
        <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:p="urn:product">
          <xsl:mode streamable="yes" on-no-match="shallow-copy"/>
          <xsl:output omit-xml-declaration="yes"/>
          <xsl:template match="/"><xsl:apply-templates select="*"/></xsl:template>
          {{rules}}
        </xsl:stylesheet>
        """;

    private static string Rule(string match, string attributes, string mode = "#all") => $$"""
        <xsl:template match="{{match}}" mode="{{mode}}">
          <xsl:copy>
            <xsl:copy-of select="@*"/>
            {{attributes}}
            <xsl:apply-templates mode="#current"/>
          </xsl:copy>
        </xsl:template>
        """;

    private const string Mark = "<xsl:attribute name='label'>updated</xsl:attribute>";

    private static string Run(string rules, string xml, bool forward, bool modern = true, bool? savedPlan = null)
    {
        var settings = new XsltSettings { StreamedExecution = forward };
        using var style = XmlReader.Create(new StringReader(Sheet(rules)));
        using var source = XmlReader.Create(new StringReader(xml));
        using var output = new StringWriter();
        if (modern)
            new XsltCompiler { Settings = settings }.Compile(style).CreateTransformer().ApplyTemplates(source, output);
        else
        {
            var transform = new XslCompiledTransform();
#if NET9_0_OR_GREATER
            if (savedPlan.HasValue)
            {
                using var assembly = new MemoryStream();
                transform.CompileToAssembly(style, settings, null, "FusedCopy", "Saved.Copy", assembly);
                assembly.Position = 0;
                using var pe = new PEReader(assembly);
                var metadata = pe.GetMetadataReader();
                Assert.Equal(savedPlan.Value, metadata.MemberReferences.Select(metadata.GetMemberReference)
                    .Any(member => metadata.GetString(member.Name) == nameof(Runtime.XmlQueryOutput.StartStreamedCopy)));
                transform.Load(Assembly.Load(assembly.ToArray()).GetType("Saved.Copy", true)!);
            }
            else
#endif
                transform.Load(style, settings, null);
            transform.Transform(source, null, output);
        }
        return output.ToString();
    }

    [Theory]
    [InlineData("<catalog a='0'><item/><item label='old' b='2'>pre<![CDATA[<&]]><!--note--><?pi a?><item/>post</item><tail/></catalog>")]
    [InlineData("<catalog xmlns:p='urn:product'><p:item xml:id='  a  ' p:amount='2'><item xmlns='urn:other'/><item/></p:item></catalog>")]
    [InlineData("<catalog xmlns='urn:product'><item xmlns=''><item xmlns='urn:product'/></item><item/></catalog>")]
    [InlineData("<catalog><item a='1'/> &#xD; <item xml:space='preserve'>  </item></catalog>")]
    public void NestedRulesAndNamespaceFixupMatchTreeOutput(string xml)
    {
        string rules = Rule("item", Mark) + Rule("p:item", Mark + "<xsl:attribute name='category'>stock</xsl:attribute>");
        string expected = Run(rules, xml, false);
        Assert.Contains("updated", expected);
        Assert.Equal(expected, Run(rules, xml, true));
        Assert.Equal(expected, Run(rules, xml, true, false));
#if NET9_0_OR_GREATER
        Assert.Equal(expected, Run(rules, xml, true, false, savedPlan: true));
#endif
    }

    [Theory]
    [InlineData("<xsl:template match='item[@active]'><active/></xsl:template>")]
    [InlineData("<xsl:template match='@active'><xsl:attribute name='enabled'>true</xsl:attribute></xsl:template>")]
    [InlineData("<xsl:template match='text()'>replacement</xsl:template>")]
    [InlineData("<xsl:template match='item'><xsl:copy><xsl:copy-of select='@*'/><xsl:attribute name='dynamic' select='@active'/><xsl:apply-templates/></xsl:copy></xsl:template>")]
    [InlineData("<xsl:template match='*' priority='-1'><wrapped><xsl:apply-templates/></wrapped></xsl:template>")]
    public void OtherMatchesKeepFullDispatch(string rule)
    {
        const string xml = "<catalog><item active='y'>item</item><tail/></catalog>";
        string expected = Run(rule, xml, false);
        Assert.Equal(expected, Run(rule, xml, true));
#if NET9_0_OR_GREATER
        Assert.Equal(expected, Run(rule, xml, true, false, savedPlan: false));
#endif
    }

    [Fact]
    public void RepeatedDepthChangesKeepSiblingHeadersAndTextIndependent()
    {
        const string group = "<section xmlns:p='urn:product' xml:lang='en'><p:item label='old' p:n='1'/>" +
            "<item>before<![CDATA[<&]]><inner><deep xml:space='preserve'>  </deep></inner>after</item>" +
            "<!--note--><?pi here?><empty/></section>" +
            "<section xmlns:p='urn:other'><p:item/><item/><item attr='new'>end</item></section>";
        string input = "<catalog>" + string.Concat(Enumerable.Repeat(group, 32)) + "</catalog>";
        string rules = Rule("item", Mark) + Rule("p:item", Mark);
        string expected = Run(rules, input, false);
        Assert.Equal(expected, Run(rules, input, true));
        Assert.Equal(expected, Run(rules, input, true, modern: false));
    }

    [Fact]
    public void ClosedHeadersCanBeReusedAcrossWidthsWithoutLeakingAttributes()
    {
        string wide = string.Concat(Enumerable.Range(0, 64).Select(i => $" a{i}='{i}'"));
        string xml = $"<catalog root='keep'><item a='parent' b='2'><item x='child' y='3'/></item>" +
            "<item xmlns:p='urn:product' p:name='first'/><item xml:id='  next  '/>" +
            "<item xmlns:p='urn:other'/><item/><item label='replace' v='4'/>" +
            $"<item{wide}/><!--gap--><item last='5' final='6'/></catalog>";
        string rules = Rule("item", Mark);
        string expected = Run(rules, xml, false);
        Assert.Equal(expected, Run(rules, xml, true));
        Assert.Equal(expected, Run(rules, xml, true, modern: false));
#if NET9_0_OR_GREATER
        Assert.Equal(expected, Run(rules, xml, true, modern: false, savedPlan: true));
#endif
    }

    [Theory]
    [InlineData("<![CDATA[]]>")]
    [InlineData("  <![CDATA[content]]>")]
    public void SkippedOrPromotedCopyTextDoesNotCaptureReaderMetadata(string content)
    {
        string xml = $"<catalog><item xml:lang='en'><start/>{content}</item><tail/></catalog>";
        string rules = Rule("item", Mark);
        var compiler = new XsltCompiler { Settings = new() { StreamedExecution = true } };
        using var reader = new MetadataReader(xml) { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var output = new StringWriter();
        compiler.Compile(new StringReader(Sheet(rules))).CreateTransformer().ApplyTemplates(reader, output);
        Assert.Equal(Run(rules, xml, false), output.ToString());
        Assert.True(reader.SawCData);
        Assert.Equal(0, reader.TextMetadataReads);
    }

    private sealed class MetadataReader(string xml) : XmlTextReader(new StringReader(xml))
    {
        internal bool SawCData { get; private set; }
        internal int TextMetadataReads { get; private set; }

        public override bool Read()
        {
            bool read = base.Read();
            SawCData |= NodeType == XmlNodeType.CDATA;
            return read;
        }

        private string Observe(string value)
        {
            if (NodeType is XmlNodeType.Whitespace or XmlNodeType.SignificantWhitespace or XmlNodeType.CDATA or XmlNodeType.Text)
                TextMetadataReads++;
            return value;
        }

        public override string XmlLang => Observe(base.XmlLang);
        public override string BaseURI => Observe(base.BaseURI);
    }

    [Fact]
    public void CopyAllocationsDoNotIncludeNewFramesOrAttributeArraysPerRow()
    {
        var executable = new XsltCompiler { Settings = new() { StreamedExecution = true } }
            .Compile(new StringReader(StreamingProbe.Stylesheet("identity")));
        long Measure(int bytes)
        {
            using var source = new StreamingProbe.GeneratedInput(bytes);
            using var reader = XmlReader.Create(source);
            var transformer = executable.CreateTransformer();
            long before = GC.GetAllocatedBytesForCurrentThread();
            transformer.ApplyTemplates(reader, Stream.Null);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(bytes, source.ReadBytes);
            return allocated;
        }

        Measure(64 * 1024);
        // The fixed P7 fixture allocated about 3.5 bytes per input byte with
        // frame reuse alone. Allow headroom over the measured 2.3 with header reuse.
        const int size = 1024 * 1024;
        Assert.InRange(Measure(size), 1, 3L * size);
    }

    [Fact]
    public void InvalidAttributeNameKeepsCompilerDiagnostic()
    {
        string rules = Rule("item", "<xsl:attribute name=''>x</xsl:attribute>");
        XsltStaticError Diagnostic(bool forward) => Assert.Throws<XsltStaticException>(
            () => Run(rules, "<doc><item/></doc>", forward)).Errors.First(e => !e.IsWarning);
        var tree = Diagnostic(false);
        var streamed = Diagnostic(true);
        Assert.Contains("XTDE0850", tree.ToString());
        Assert.True(tree.LineNumber > 0);
        Assert.Equal((tree.Code, tree.Message, tree.LineNumber, tree.ColumnNumber),
            (streamed.Code, streamed.Message, streamed.LineNumber, streamed.ColumnNumber));
    }

    [Fact]
    public void CachedAttributesPreserveLastValueAndSiblingPosition()
    {
        const string xml = "<catalog><item label='before'/><item/><tail/></catalog>";
        string rules = Rule("item", Mark + "<xsl:attribute name='label'>last</xsl:attribute>");
        string expected = Run(rules, xml, false);
        Assert.Contains("last", expected);
        Assert.Equal(expected, Run(rules, xml, true));
    }
}
