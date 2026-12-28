// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using Xsl3.Streaming;
using Xunit;

namespace Xsl3.Tests;

[Collection("Process-wide state")]
public class StreamingForkThresholdTests
{
    private const string Fork = "<xsl:fork><xsl:sequence><a><xsl:value-of select='count(doc/row)'/></a></xsl:sequence>"
        + "<xsl:sequence><b><xsl:value-of select='sum(doc/row)'/></b></xsl:sequence></xsl:fork>";
    private const string Sheet = "<xsl:stylesheet version='3.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform'>"
        + "<xsl:mode streamable='yes'/><xsl:output omit-xml-declaration='yes'/>"
        + "<xsl:template match='/'><out>" + Fork + "</out></xsl:template></xsl:stylesheet>";
    private const string Result = "<out><a>2</a><b>7</b></out>";

    private static byte[] Input(int size)
    {
        const string xml = "<doc><row>3</row><row>4</row></doc>";
        return Encoding.UTF8.GetBytes(xml.PadRight(size));
    }

    private static XsltExecutable Compile(XsltSettings? settings = null, string sheet = Sheet) =>
        new XsltCompiler { Settings = settings ?? new() }.Compile(new StringReader(sheet));

    private static void Check(bool forward, Action execute)
    {
        using var capture = new StreamingExecutionCapture();
        execute();
        var source = Assert.Single(Assert.Single(capture.Snapshot().Executions).Sources, s => s.Kind == "Initial");
        Assert.Equal(forward, source.ActualForward);
    }

    private static void Run(XsltExecutable executable, Stream input, bool forward)
    {
        using var output = new StringWriter();
        Check(forward, () => executable.CreateTransformer().ApplyTemplates(input, null, output));
        Assert.Equal(Result, output.ToString());
        Assert.True(input.CanRead);
    }

    private static bool Automatic(bool forward) => Environment.GetEnvironmentVariable("XSL3_STREAM_STRICT") switch
    {
        "1" => true, "0" => false, _ => forward,
    };

    [Fact]
    public void RemainingBytesSelectPerInvocationWithoutChangingTheCompiledMode()
    {
        var settings = new XsltSettings();
        Assert.Equal(100_000, settings.StreamingForkThresholdBytes);
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.StreamingForkThresholdBytes = -1);
        var executable = Compile(settings);
        settings.StreamingForkThresholdBytes = 0;
        foreach (int size in new[] { 99_999, 100_000, 100_001, 50 })
        {
            using var input = new MemoryStream(Input(size));
            Run(executable, input, Automatic(size >= 100_000));
        }
        using var positioned = new MemoryStream(Input(100_010));
        positioned.Position = 100_010 - 90;
        positioned.Write(Input(90));
        positioned.Position -= 90;
        Run(executable, positioned, Automatic(false));
    }

    [Theory]
    [InlineData(0, 70, null, true)]
    [InlineData(70, 70, null, true)]
    [InlineData(71, 70, null, false)]
    [InlineData(500, 70, true, true)]
    [InlineData(1, 70, false, false)]
    public void ExplicitChoicesOverrideAutomaticSizing(int threshold, int size, bool? choice, bool forward)
    {
        using var input = new MemoryStream(Input(size));
        Run(Compile(new() { StreamedExecution = choice, StreamingForkThresholdBytes = threshold }), input, choice ?? Automatic(forward));
    }

    [Fact]
    public void OpaqueInputsRemainForwardAndBorrowed()
    {
        var executable = Compile();
        using var nonseekable = new UnknownInput(false);
        Run(executable, nonseekable, Automatic(true));
        Assert.Equal(0, nonseekable.Probes);
        using var unavailable = new UnknownInput(true);
        Run(executable, unavailable, Automatic(true));
        Assert.Equal(Environment.GetEnvironmentVariable("XSL3_STREAM_STRICT") is "0" or "1" ? 0 : 1, unavailable.Probes);
        using var reader = XmlReader.Create(new MemoryStream(Input(50)));
        using var output = new StringWriter();
        Check(Automatic(true), () => executable.CreateTransformer().ApplyTemplates(reader, output));
        Assert.Equal(Result, output.ToString());
        Assert.NotEqual(ReadState.Closed, reader.ReadState);
    }

    private sealed class UnknownInput(bool seekable) : MemoryStream(Input(50))
    {
        internal int Probes;
        public override bool CanSeek => seekable;
        public override long Position { get { Probes++; throw new IOException(); } set => throw new NotSupportedException(); }
    }

    [Fact]
    public void OtherModesDoNotGroundTheSelectedInput()
    {
        string sheet = Sheet.Replace("<xsl:template match='/'>", "<xsl:mode name='other' streamable='yes'/>"
            + "<xsl:template match='/'><xsl:value-of select='count(doc/row)'/></xsl:template><xsl:template mode='other' match='/'>");
        using var input = new UnknownInput(true);
        using var output = new StringWriter();
        Check(Automatic(true), () => Compile(sheet: sheet).CreateTransformer().ApplyTemplates(input, null, output));
        Assert.Equal("2", output.ToString());
        Assert.Equal(0, input.Probes);
    }

    [Fact]
    public void AlternativeRulesAndConditionalForksKeepTheForwardPath()
    {
        foreach (string sheet in new[] {
            Sheet.Replace("</xsl:stylesheet>", "<xsl:template match='other'/></xsl:stylesheet>"),
            Sheet.Replace(Fork, "<xsl:if test='true()'>" + Fork + "</xsl:if>"),
        })
        {
            using var input = new MemoryStream(Input(70));
            Run(Compile(sheet: sheet), input, Automatic(true));
        }
    }

    [Fact]
    public void AtomicProngsKeepTheirSequenceSpacing()
    {
        string sheet = Sheet.Replace(Fork, "<xsl:fork><xsl:sequence select='count(doc/row)'/><xsl:sequence select='sum(doc/row)'/></xsl:fork>");
        using var input = new MemoryStream(Input(70));
        using var output = new StringWriter();
        Check(Automatic(false), () => Compile(sheet: sheet).CreateTransformer().ApplyTemplates(input, null, output));
        Assert.Equal("<out>2 7</out>", output.ToString());
    }

    [Fact]
    public void DebugAndNamedModeUseTheSelectedRootRule()
    {
        var sheet = Sheet.Replace("<xsl:mode ", "<xsl:mode name='named' ").Replace("match='/'", "match='/' mode='named'");
        var executable = Compile(new() { IncludeDebugInformation = true }, sheet);
        using var input = new MemoryStream(Input(70));
        using var output = new StringWriter();
        Check(Automatic(false), () => executable.CreateTransformer().ApplyTemplates(input, null, output, new Xdm.QName("named")));
        Assert.Equal(Result, output.ToString());
    }

    [Fact]
    public void SmallForkPropagatesTheProngErrorAndLeavesInputOpen()
    {
        string sheet = Sheet.Replace("sum(doc/row)", "error(QName(&quot;urn:test&quot;, &quot;failed&quot;))");
        using var input = new MemoryStream(Input(70));
        using var output = new StringWriter();
        var transformer = Compile(sheet: sheet).CreateTransformer();
        var error = Assert.Throws<XsltDynamicException>(() => transformer.ApplyTemplates(input, null, output));
        Assert.Equal("failed", error.Code.LocalName);
        Assert.True(input.CanRead);
    }

    [Fact]
    public void SmallRawResultsPreserveOrder()
    {
        using var input = new MemoryStream(Input(100));
        var transformer = Compile(sheet: Sheet.Replace("<out>", "").Replace("</out>", "")).CreateTransformer();
        Check(Automatic(false), () => Assert.Equal("<a>2</a> <b>7</b>", transformer.ApplyTemplates(input).ToString()));
    }

    [Fact]
    public void CanonicalForkPreservesBothResultDocuments()
    {
        var executable = Compile(new() { EnableResultDocument = true }, StreamingProbe.Stylesheet("fork"));
        var transformer = executable.CreateTransformer();
        var outputs = new Dictionary<string, StringWriter>();
        transformer.ResultDocumentHandler = uri => outputs[uri.AbsoluteUri] = new StringWriter();
        using var input = new MemoryStream(Encoding.UTF8.GetBytes("<doc><row id='4' amount='2'><value>7</value></row></doc>"));
        using var output = new StringWriter();
        Check(Automatic(false), () => transformer.ApplyTemplates(input, null, output));
        Assert.Equal("", output.ToString());
        Assert.Equal("4" + Environment.NewLine, outputs["http://stream-probe.test/first"].ToString());
        Assert.Equal("9" + Environment.NewLine, outputs["http://stream-probe.test/second"].ToString());
    }
}
