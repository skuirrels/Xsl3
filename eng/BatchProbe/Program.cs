using System.Diagnostics;
using System.Xml;
using System.Xml.XPath;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using System.Globalization;
using Xsl3.Benchmarks;
using S = Saxon.Api;
using Stock = System.Xml.Xsl.XslCompiledTransform;
using Engine = Xsl3.XslCompiledTransform;

CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
string engine=args[0];
var processor=engine=="saxon"?new S.Processor(false):null;
string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
string U(string s)=>Hash(Encoding.UTF8.GetBytes(s));
XmlReader Reader(string text,string uri="file:///input.xml")=>XmlReader.Create(new StringReader(text),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit},uri);
Console.Error.WriteLine($"{engine} {Environment.Version} {processor?.ProductVersion}");
while((args[1]!="worker" ? args[1] : Console.ReadLine()) is string spec){
 var f=spec.Split(':'); int n=int.Parse(f[0]); string name=f[1]; bool parsed=f[2]=="tree";
 var file="bench/corpus/xslt30/micro/"+name+".xsl";
 if(!File.Exists(file)) file=args[2]+"/"+name+".xsl";
var xml=Corpus.Orders(n);
string json=JsonSerializer.Serialize(Enumerable.Range(1,n).Select(i=>new {id=i,name="tést & <"+i+"> \"雪\"\n", amount=i+0.125m,paid=i%2==0,items=new object?[]{i%7,null,"ok"}}),new JsonSerializerOptions{Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping});

 string sheet=File.ReadAllText(file);
 string uri=new Uri(Path.GetFullPath(file)).AbsoluteUri;
 string source=name=="json-to-xml"?"<doc/>":xml;
 string? param=name=="json-to-xml"?json:null;
 string inputHash=U(source+"\0"+param);
 var xsl3=default(Engine);var saxon=default(S.XsltExecutable);
 using(var sr=Reader(sheet,uri)){
   if(engine=="saxon")saxon=processor!.NewXsltCompiler().Compile(sr);
   else {xsl3=new Engine();xsl3.Load(sr);}
 }
  IXPathNavigable? tree=null;S.XdmNode? saxTree=null;
  using(var r=Reader(source)){
   if(engine=="saxon"){
     var b=processor!.NewDocumentBuilder();b.BaseUri=new Uri("file:///input.xml");
     saxTree=b.Build(r);
   } else tree=Xsl3.Tree.CompactDocument.Load(r,XmlSpace.Preserve);
  }
  var parameters=param==null?null:new Xsl3.XsltArgumentList();
  parameters?.AddParam("s","",param!);
  var saxParams=param!=null&&engine=="saxon"?new Dictionary<S.QName,S.XdmValue>{{new S.QName("s"),new S.XdmAtomicValue(param)}}:null;
  void Run(Stream output,bool parsed){
   using var input=parsed?null:Reader(source);
if(xsl3!=null){
    if(parsed)xsl3.Transform(tree!,parameters,output);else xsl3.Transform(input!,parameters,output);
   } else{
    var t=saxon!.Load30();
    if(saxParams!=null)t.SetStylesheetParameters(saxParams);
    var ser=processor!.NewSerializer(output);
    if(parsed)t.ApplyTemplates(saxTree!,ser);else t.ApplyTemplates(input!,ser);
   }
  }

 string Check(){using var buf=new MemoryStream();Run(buf,parsed);return Hash(buf.ToArray());}
 string hash=Check();
 var sw=Stopwatch.StartNew();
 do{Run(Stream.Null,parsed);}while(sw.ElapsedMilliseconds<1400);
 if(args.Length>1 && args[1]!="worker"){
   sw.Restart();
   do{Run(Stream.Null,parsed);}while(sw.ElapsedMilliseconds<9000);
   break;
 }
 Console.WriteLine(hash);
 for(int round=0;round<int.Parse(args[3]);round++){
   if(Console.ReadLine()!="next") throw new Exception();
   var ms=new List<double>(1024);var alloc=new List<long>(1024);
   sw.Restart();
   do{
    long b=GC.GetTotalAllocatedBytes(true);long tick=Stopwatch.GetTimestamp();
    Run(Stream.Null,parsed);
    var elapsed=Stopwatch.GetElapsedTime(tick).TotalMilliseconds;
    alloc.Add(GC.GetTotalAllocatedBytes(true)-b);ms.Add(elapsed);
   }while(sw.ElapsedMilliseconds<350||ms.Count<6);
   Console.WriteLine(JsonSerializer.Serialize(new{spec,hash,version=engine,round,ms,alloc,inputHash,sheetHash=U(sheet)}));
 }
 if(Check()!=hash)throw new Exception(spec);
 Console.WriteLine(hash);
}
