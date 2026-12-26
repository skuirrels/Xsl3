using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml;
using Xsl3;
using Xsl3.Benchmarks;
using Xsl3.Tree;

if (args[0] == "gen")
{
    File.WriteAllText(args[2], Corpus.Orders(int.Parse(args[1]), 500));
    return;
}
string xml = File.ReadAllText(args[1]);
string mode = args[3];
bool profile = args[0] == "profile";
int repeats = int.Parse(args[4]);
XslCompiledTransform Compile()
{
    var transform = new XslCompiledTransform();
    using var sheet = XmlReader.Create(args[2]);
    transform.Load(sheet, new Xsl3.XsltSettings { StreamedExecution = false }, null);
    return transform;
}
var transform = Compile();
using var parseInput = XmlReader.Create(new StringReader(xml));
var parsed = mode == "parsed" ? CompactDocument.Load(parseInput, XmlSpace.Preserve) : null;
void Execute(Stream output)
{
    if (mode == "parsed")
        transform.Transform(parsed!, null, output);
    else
    {
        using var source = XmlReader.Create(new StringReader(xml));
        transform.Transform(source, null, output);
    }
}
string Fingerprint()
{
    using var output = new MemoryStream();
    Execute(output);
    return Convert.ToHexString(SHA256.HashData(output.GetBuffer().AsSpan(0, checked((int)output.Length))));
}
long cold = GC.GetAllocatedBytesForCurrentThread();
string fingerprint = Fingerprint();
cold = GC.GetAllocatedBytesForCurrentThread() - cold;
var compile = new double[5];
if (!profile)
{
    for (int i = 0; i < compile.Length; i++)
    {
        long begin = Stopwatch.GetTimestamp();
        GC.KeepAlive(Compile());
        compile[i] = Stopwatch.GetElapsedTime(begin).TotalMilliseconds;
    }
}
for (int i = 0; i < int.Parse(args[5]); i++) Execute(Stream.Null);
GC.Collect();
GC.WaitForPendingFinalizers();
GC.Collect();
var time = new double[repeats];
var allocated = new long[repeats];
TimeSpan paused = GC.GetTotalPauseDuration();
int[] collections = [GC.CollectionCount(0),GC.CollectionCount(1),GC.CollectionCount(2)];
if (profile) ProfileMarkers.Log.MeasureStart();
for (int i = 0; i < repeats; i++)
{
    long alloc = GC.GetAllocatedBytesForCurrentThread();
    long begin = Stopwatch.GetTimestamp();
    Execute(Stream.Null);
    long end = Stopwatch.GetTimestamp();
    allocated[i] = GC.GetAllocatedBytesForCurrentThread() - alloc;
    time[i] = Stopwatch.GetElapsedTime(begin, end).TotalMilliseconds;
}
if (profile) ProfileMarkers.Log.MeasureStop();
double pause=(GC.GetTotalPauseDuration()-paused).TotalMilliseconds/repeats;
for(int i=0;i<3;i++) collections[i]=GC.CollectionCount(i)-collections[i];
if (Fingerprint() != fingerprint) throw new InvalidOperationException("Output fingerprint changed");
Console.WriteLine(JsonSerializer.Serialize(new { pause, collections, cold, peak = Process.GetCurrentProcess().PeakWorkingSet64, runtime = RuntimeInformation.FrameworkDescription, fingerprint, compile, time, allocated }));

[EventSource(Name = "Xsl3-TreePerf")]
sealed class ProfileMarkers : EventSource
{
    internal static readonly ProfileMarkers Log = new();
    [Event(1)] public void MeasureStart() => WriteEvent(1);
    [Event(2)] public void MeasureStop() => WriteEvent(2);
}
