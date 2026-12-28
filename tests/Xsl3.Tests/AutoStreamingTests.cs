// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading.Tasks;
using System.Xml;
using Xsl3.Streaming;
using Xsl3.Xdm;
using Xunit;

namespace Xsl3.Tests;

public sealed class AutoStreamingTests
{
    private const string Xml = "<doc><n>é</n><n>2</n></doc>";
    private const string Sheet = """
        <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
          <xsl:mode streamable="yes"/>
          <xsl:output method="text"/>
          <xsl:template match="/"><xsl:value-of select="count(doc/n)"/></xsl:template>
        </xsl:stylesheet>
        """;

    private static XsltSettings Auto(long threshold) => new() { AutoStreaming = true, AutoStreamingThresholdBytes = threshold };
    private static XsltExecutable Compile(XsltSettings settings, string sheet = Sheet) =>
        new XsltCompiler { Settings = settings }.Compile(new StringReader(sheet));

    private static void CheckSource(bool forward, Action run)
    {
        using var capture = new StreamingExecutionCapture();
        run();
        var execution = Assert.Single(capture.Snapshot().Executions);
        Assert.True(execution.BodyCompleted);
        var source = Assert.Single(execution.Sources);
        Assert.Equal(forward, source.RequestedForward);
        Assert.Equal(forward, source.ActualForward);
    }

    [Fact]
    public void OnlyExplicitOptInEnablesThePositiveByteThreshold()
    {
        var settings = XsltSettings.Default;
        Assert.False(settings.AutoStreaming);
        Assert.Equal(100_000_000L, settings.AutoStreamingThresholdBytes);
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.AutoStreamingThresholdBytes = 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.AutoStreamingThresholdBytes = -1);
        settings.AutoStreamingThresholdBytes = long.MaxValue;
        var transform = Compile(settings).CreateTransformer();
        using var input = new ProbeStream();
        CheckSource(Environment.GetEnvironmentVariable("XSL3_STREAM_STRICT") != "0",
            () => Assert.Equal("2", transform.ApplyTemplates(input).ToString()));
        Assert.Equal(0, input.Probes);
    }

    [Fact]
    public void SameExecutableUsesRemainingEncodedBytesBelowAtAndAboveThreshold()
    {
        long threshold = Encoding.UTF8.GetByteCount(Xml) + 1;
        var settings = Auto(threshold);
        var executable = Compile(settings);
        settings.AutoStreaming = false;
        settings.AutoStreamingThresholdBytes = 1;
        var transform = executable.CreateTransformer();
        foreach (int padding in new[] { 0, 1, 2, 0 })
        {
            using var input = new MemoryStream(Encoding.UTF8.GetBytes("prefix" + Xml + new string(' ', padding))) { Position = 6 };
            using var output = new StringWriter();
            CheckSource(padding >= 1, () => transform.ApplyTemplates(input, null, output));
            Assert.Equal("2", output.ToString());
            Assert.Equal(input.Length, input.Position);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ForcedExecutionWinsWithoutProbing(bool forward)
    {
        var settings = Auto(forward ? long.MaxValue : 1);
        settings.StreamedExecution = forward;
        var transform = Compile(settings).CreateTransformer();
        using var input = new ProbeStream();
        CheckSource(forward, () => Assert.Equal("2", transform.ApplyTemplates(input).ToString()));
        Assert.Equal(0, input.Probes);
    }

    [Fact]
    public void AnalysisAndEntryModeStillGateSelection()
    {
        string rejected = Sheet.Replace("count(doc/n)", "count(doc/n), count(doc/n)");
        var settings = Auto(1);
        var error = Assert.Throws<XsltStaticException>(() => Compile(settings, rejected));
        Assert.Contains(error.Errors, e => e.Code?.LocalName == "XTSE3430");
        settings.Streamability = XsltStreamabilityMode.Fallback;
        foreach (string sheet in new[] { rejected, Sheet.Replace("streamable=\"yes\"", "streamable=\"no\"") })
        {
            var transform = Compile(settings, sheet).CreateTransformer();
            using var input = new ProbeStream();
            CheckSource(false, () => Assert.Equal(sheet == rejected ? "2 2" : "2", transform.ApplyTemplates(input).ToString()));
            Assert.Equal(0, input.Probes);
        }
        var eligible = Compile(settings).CreateTransformer();
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Xml));
        CheckSource(true, () => Assert.Equal("2", eligible.ApplyTemplates(stream).ToString()));
        var tree = XdmNode.Load(new StringReader(Xml));
        CheckSource(false, () => Assert.Equal("2", eligible.ApplyTemplates(tree).ToString()));
    }

    [Fact]
    public void UnknownLengthsStayForwardWithoutSeekingOrConsultingBaseUri()
    {
        var transform = Compile(Auto(long.MaxValue)).CreateTransformer();
        using var input = new ProbeStream(seekable: false);
        CheckSource(true, () => Assert.Equal("2", transform.ApplyTemplates(input, new Uri("urn:input")).ToString()));
        Assert.Equal(0, input.Probes);
        using var unsupported = new ProbeStream();
        CheckSource(true, () => Assert.Equal("2", transform.ApplyTemplates(unsupported).ToString()));
        Assert.Equal(1, unsupported.Probes);
        using var reader = XmlReader.Create(new StringReader("<outer>" + Xml + "<next/></outer>"), null, "file:///missing.xml");
        Assert.True(reader.ReadToFollowing("doc"));
        CheckSource(true, () => Assert.Equal("2", transform.ApplyTemplates(reader).ToString()));
        Assert.True(reader.Read());
        Assert.Equal("next", reader.LocalName);

        using var buffer = new MemoryStream();
        using (var zip = new GZipStream(buffer, CompressionMode.Compress, leaveOpen: true))
            zip.Write(Encoding.UTF8.GetBytes(Xml));
        buffer.Position = 0;
        using var compressed = new GZipStream(buffer, CompressionMode.Decompress);
        CheckSource(true, () => Assert.Equal("2", transform.ApplyTemplates(compressed).ToString()));
        Assert.True(compressed.CanRead);
    }

    [Fact]
    public void ValidationAndRequiredGlobalContextPrecedeMetadataAndResolution()
    {
        var transform = Compile(Auto(1), Sheet.Replace("<xsl:output", "<xsl:global-context-item use='required'/><xsl:output")).CreateTransformer();
        using var input = new ProbeStream();
        Assert.Throws<ArgumentNullException>(() => transform.ApplyTemplates(input, null, (TextWriter)null!));
        Assert.Throws<ArgumentException>(() => transform.ApplyTemplates(input, new Uri("relative", UriKind.Relative)));
        Assert.Contains("XTDE3086", Assert.Throws<XsltDynamicException>(() => transform.ApplyTemplates(input)).Message);
        Assert.Equal(0, input.Probes);
        Assert.Equal(0, input.Offset);
        var resolver = new Resolver();
        transform.DocumentResolver = resolver;
        Assert.Contains("XTDE3086", Assert.Throws<XsltDynamicException>(() => transform.ApplyTemplates(new Uri("urn:input"))).Message);
        Assert.Null(resolver.Opened);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(long.MaxValue, false)]
    public void UriMeasuresTheSingleResolverResultAndPreservesGlobalContext(long threshold, bool forward)
    {
        var transform = Compile(Auto(threshold), Sheet.Replace("<xsl:output", "<xsl:variable name='g' select='name(/*)'/><xsl:output")
            .Replace("count(doc/n)", "$g, count(doc/n)")).CreateTransformer();
        transform.GlobalContextItem = XdmNode.Load(new StringReader("<global/>"));
        var resolver = new Resolver();
        transform.DocumentResolver = resolver;
        CheckSource(forward, () => Assert.Equal("global 2", transform.ApplyTemplates(new Uri("file:///missing.xml")).ToString()));
        Assert.False(resolver.Opened!.CanRead);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(long.MaxValue)]
    public void MalformedInputReportsTheSameReadError(long threshold)
    {
        var transform = Compile(Auto(threshold)).CreateTransformer();
        using var input = new MemoryStream(Encoding.UTF8.GetBytes("<doc><n></doc>"));
        Assert.Equal("FODC0002", Assert.Throws<XsltDynamicException>(() => transform.ApplyTemplates(input)).Code.LocalName);
        Assert.True(input.CanRead);
    }

    [Theory]
    [InlineData("identity")]
    [InlineData("accumulator")]
    [InlineData("adjacent")]
    [InlineData("iterate")]
    public void BothRepresentationsMatchExplicitOutputBytes(string workload)
    {
        string sheet = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "streaming-corpus", workload + ".xsl"));
        byte[] rows = Encoding.UTF8.GetBytes("<doc><row group='a' amount='1'/><row group='a' amount='2'/><row group='b' amount='3'/></doc>");
        byte[] Run(XsltSettings settings, bool forward)
        {
            var transform = Compile(settings, sheet).CreateTransformer();
            using var input = new MemoryStream(rows);
            using var output = new MemoryStream();
            CheckSource(forward, () => transform.ApplyTemplates(input, null, output));
            return output.ToArray();
        }
        byte[] expected = Run(new() { StreamedExecution = false }, false);
        Assert.NotEmpty(expected);
        Assert.Equal(expected, Run(Auto(rows.Length + 1), false));
        Assert.Equal(expected, Run(Auto(rows.Length), true));
    }

    [Fact]
    public async Task ConcurrentCallsKeepTheirOwnSelection()
    {
        var executable = Compile(Auto(Encoding.UTF8.GetByteCount(Xml) + 1));
        Task Run(bool forward) => Task.Run(() =>
        {
            var transform = executable.CreateTransformer();
            using var input = new MemoryStream(Encoding.UTF8.GetBytes(forward ? Xml + " " : Xml));
            CheckSource(forward, () => Assert.Equal("2", transform.ApplyTemplates(input).ToString()));
        });
        await Task.WhenAll(Run(true), Run(false), Run(false), Run(true));
    }

    [Theory]
    [InlineData(false)]
#if NET9_0_OR_GREATER
    [InlineData(true)]
#endif
    public void LegacyPathsUseTheCompiledThresholdButBorrowedReadersRemainForward(bool saved)
    {
#if !NET9_0_OR_GREATER
        Assert.False(saved);
#endif
        var transform = new XslCompiledTransform();
        var settings = Auto(Encoding.UTF8.GetByteCount(Xml) + 1);
        using var sheet = XmlReader.Create(new StringReader(Sheet));
#if NET9_0_OR_GREATER
        if (saved)
        {
            using var assembly = new MemoryStream();
            transform.CompileToAssembly(sheet, settings, null, "Xsl3.Tests.Auto", "Saved.Auto", assembly);
            transform.Load(System.Reflection.Assembly.Load(assembly.ToArray()).GetType("Saved.Auto", throwOnError: true)!,
                new XsltSettings { StreamedExecution = false });
        }
        else
#endif
            transform.Load(sheet, settings, null);
        settings.AutoStreamingThresholdBytes = 1;
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, Xml);
            using var output = new StringWriter();
            CheckSource(false, () => transform.Transform(path, null, output));
            using (var reader = XmlReader.Create(path))
            {
                CheckSource(true, () => transform.Transform(reader, null, output));
                Assert.NotEqual(ReadState.Closed, reader.ReadState);
            }
            File.AppendAllText(path, " ");
            CheckSource(true, () => transform.Transform(new Uri(path).AbsoluteUri, null, output));
            Assert.Equal("222", output.ToString());
        }
        finally { File.Delete(path); }
    }

    private sealed class ProbeStream(bool seekable = true) : MemoryStream(Encoding.UTF8.GetBytes(Xml))
    {
        internal int Probes { get; private set; }
        public override bool CanSeek => seekable;
        // XmlReader itself consults Length on seekable streams for buffer sizing.
        // Position distinguishes the extra auto-selection probe from parser activity.
        internal long Offset => base.Position;
        public override long Position
        {
            get { Probes++; throw new NotSupportedException(); }
            set => throw new InvalidOperationException();
        }
        public override long Seek(long offset, SeekOrigin loc) => throw new InvalidOperationException();
    }

    private sealed class Resolver : XmlResolver
    {
        internal MemoryStream? Opened { get; private set; }
        public override object GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn)
        {
            Assert.Null(Opened);
            return Opened = new MemoryStream(Encoding.UTF8.GetBytes(Xml));
        }
    }
}
