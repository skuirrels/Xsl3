from pathlib import Path
p=Path("tests/Xsl3.Tests/StreamingProbe.cs")
t=p.read_text()
def sub(s,old,new):
 assert s.count(old)==1,old
 return s.replace(old,new)
t=sub(t,"    internal static Result Run(", """    // One warmup and one measured invocation per single-use benchmark process.
    private static long s_transformAllocatedBytes;

    internal static Result Run(""")
t=sub(t,'        long start = Stopwatch.GetTimestamp();','''        long allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);
        long start = Stopwatch.GetTimestamp();''')
t=sub(t,'            long end = Stopwatch.GetTimestamp();','''            long end = Stopwatch.GetTimestamp();
            s_transformAllocatedBytes = GC.GetTotalAllocatedBytes(precise: true) - allocatedBefore;''')
p.write_text(t)
p=Path("tests/Xsl3.Tests/StreamingProbe.Report.cs")
p.write_text(sub(p.read_text(),'        DoubleProperty(text, nameof(Result.ElapsedMs), result.ElapsedMs);','''        IntegerProperty(text, "TransformAllocatedBytes", s_transformAllocatedBytes);
        DoubleProperty(text, nameof(Result.ElapsedMs), result.ElapsedMs);'''))
from pathlib import Path
p=Path("tests/Xsl3.Tests/StreamingProbe.cs")
s=p.read_text()
a=s.index('            Result result = Run(args[0]')
b=s.index('        }\n        catch',a)
s=s[:a]+'''            bool forward = args[1] == "stream";
            Invocation invoke = CreateInvocation(args[0], forward);
            foreach (long size in new long[] { 1_000, 10_000, 50_000, 100_000, 250_000, 500_000, 1_000_000, 5_000_000, 10_000_000 })
            {
                Result result = Run(args[0], forward, size, limit, invoke);
                Console.WriteLine(SerializeReport(result));
                if (result.Status != "ok") return 2;
            }
            return 0;
'''+s[b:]
s=s.replace('internal static Result Run(string workload, bool forward, long bytes, long limit)','private static Result Run(string workload, bool forward, long bytes, long limit, Invocation invoke)')
a=s.index('        Invocation invoke = CreateInvocation(workload, forward);')
b=s.index('        GC.Collect()',a)
s=s[:a]+'''        Execute(invoke, workload, bytes);
        Execute(invoke, workload, bytes);
'''+s[b:]
p.write_text(s)
p=Path("tests/Xsl3.Tests/StreamingProbe.cs")
s=p.read_text().replace("1_000, 10_000, 50_000, 100_000, 250_000, 500_000, 1_000_000, 5_000_000, 10_000_000","1_000, 10_000, 50_000, 99_999, 100_001, 100_000, 250_000, 1_000_000, 5_000_000")
s=s.replace("                Result result = Run(args[0], forward, size, limit, invoke);","""                Execute(invoke, args[0], size);
                Execute(invoke, args[0], size);
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
                for (int i = 0; i < (size <= 250_000 ? 9 : 3); i++)
                {
                Result result = Run(args[0], forward, size, limit, invoke);""")
s=s.replace("if (result.Status != \"ok\") return 2;",'if (result.Status != "ok") return 2;\n                }')
s=s.replace("""        Execute(invoke, workload, bytes);
        Execute(invoke, workload, bytes);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();""","")
s=s.replace("GC.GetTotalMemory(forceFullCollection: true)","GC.GetTotalMemory(false)")
s=sub(s,"delegate void Invocation(XmlReader input","delegate void Invocation(Stream input")
s=sub(s,"long ReadBytes() => (principal?.ReadBytes ?? 0) + resolver.Streams.Values.Sum(s => s.ReadBytes);","""using var reader = new MemoryStream(checked((int)bytes));
        principal!.CopyTo(reader);
        reader.Position = 0;
        long ReadBytes() => reader.Position;""")
s=sub(s,"        using var reader = XmlReader.Create((Stream?)principal ?? launch!, new XmlReaderSettings { CloseInput = false });","")
p.write_text(s)
p=Path("bench/Xsl3.Benchmarks/Streaming.Engine.cs")
p.write_text(sub(p.read_text(),"transformer.ApplyTemplates(input, output);","transformer.ApplyTemplates(input, null, output);"))
p=Path("bench/Xsl3.Benchmarks/Streaming.cs")
p.write_text(sub(p.read_text(),'if (args.Length == 4 && args[1] is "tree" or "stream")','if (Environment.GetEnvironmentVariable("FORCE_PATH") == "1")'))
