using System.Diagnostics;
using System.Text.Json;
using System.Security.Cryptography;
string Hash(Action<Stream> run){using var s=new MemoryStream();run(s);return Convert.ToHexString(SHA256.HashData(s.GetBuffer().AsSpan(0,(int)s.Length)));}
string version=args[0]; int round=int.Parse(args[1]);
foreach(var spec in args.Skip(2)){
 var run=Probe.Create(spec,version=="stock");
 string hash=Hash(run);
 var sw=Stopwatch.StartNew();
 do{run(Stream.Null);}while(sw.ElapsedMilliseconds<1100);
 var ms=new List<double>(1024);var alloc=new List<long>(1024);
 sw.Restart();
 do{
  long b=GC.GetTotalAllocatedBytes(true);long tick=Stopwatch.GetTimestamp();
  run(Stream.Null);
  var elapsed=Stopwatch.GetElapsedTime(tick).TotalMilliseconds;
  alloc.Add(GC.GetTotalAllocatedBytes(true)-b);ms.Add(elapsed);
 }while(sw.ElapsedMilliseconds<1050||ms.Count<15);
 if(Hash(run)!=hash)throw new Exception(spec);
 Console.WriteLine(JsonSerializer.Serialize(new{spec,hash,version,round,ms,alloc}));
}
