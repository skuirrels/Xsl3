using System.Diagnostics;
using System.Xml;
using System.Xml.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Security.Cryptography;
using Xsl3;
string ver=typeof(XslCompiledTransform).Assembly.GetName().Version!.ToString();
XslCompiledTransform Make(string expr,bool xml=false,bool stream=false,bool schema=false){
  string mode=stream?"<xsl:mode streamable='yes'/>":"";
  string sheet=$"""
  <xsl:stylesheet xmlns:xsl="http://www.w3.org/1999/XSL/Transform" version="3.0">
    {mode}<xsl:param name="s"/><xsl:output method="{(xml?"xml":"text")}" indent="no" omit-xml-declaration="yes" encoding="utf-8" byte-order-mark="no"/>
    <xsl:template match="/"><xsl:sequence select="{System.Security.SecurityElement.Escape(expr)}"/></xsl:template>
  </xsl:stylesheet>
  """;
  var t=new XslCompiledTransform();
  using var style=XmlReader.Create(new StringReader(sheet));
  t.Load(style,new XsltSettings{StreamedExecution=stream,SchemaAware=schema},null);
  return t;
}
void Apply(XslCompiledTransform t,string source,string? json,Stream sink){
 using var input=XmlReader.Create(new StringReader(source));
 XsltArgumentList? arg=null;
 if(json!=null){arg=new();arg.AddParam("s","",json);}
 t.Transform(input,arg,sink);
}
byte[] Collect(XslCompiledTransform t,string source,string? json){
 using var buf=new MemoryStream();Apply(t,source,json,buf);return buf.ToArray();
}
string Str(byte[] data)=>Encoding.UTF8.GetString(data).TrimStart('\uFEFF');
var toXML=Make("json-to-xml($s)",true);
var toJSON=Make("xml-to-json(.)");var standard=toJSON;
var forward=Make("xml-to-json(.)",stream:true);
var escape=Make("json-to-xml($s, map{'escape':true()})",true);
var validate=Make("json-to-xml($s, map{'validate':true()})",true,schema:true);
var indent=Make("xml-to-json(., map{'indent':true()})");
var identity=Make(".",true);
if(args.Length>0){
int n=200;
if(args[0]=="generate"){
 var json=JsonSerializer.Serialize(Enumerable.Range(1,n).Select(i=>new {id=i,name="tést & <"+i+"> \"雪\"\n",amount=i+0.125m,paid=i%2==0,items=new object?[]{i%7,null,"ok"}}),new JsonSerializerOptions{Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping});
 var xml=Str(Collect(toXML,"<root/>",json));
 File.WriteAllText(args[1],xml);
 return;
}
string source=File.ReadAllText(args[1]);
var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)));
double precedingMs=0;
if(args[0]=="after-both")toJSON=forward;
if(args[0]=="mixed" || args[0]=="after-both"){
 var json=JsonSerializer.Serialize(Enumerable.Range(1,n).Select(i=>new {id=i,name="tést & <"+i+"> \"雪\"\n",amount=i+0.125m,paid=i%2==0,items=new object?[]{i%7,null,"ok"}}),new JsonSerializerOptions{Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping});
 var prior=Stopwatch.GetTimestamp();
 for(int i=0;i<451;i++)Apply(toXML,"<root/>",json,Stream.Null);
 precedingMs=Stopwatch.GetElapsedTime(prior).TotalMilliseconds;
 if(args[0]=="after-both"){for(int i=0;i<451;i++)Apply(standard,source,null,Stream.Null);precedingMs=Stopwatch.GetElapsedTime(prior).TotalMilliseconds;}
}
byte[] check=Collect(toJSON,source,null);
List<double> ms=new(2500);
List<long> mem=new(2500);
for(int i=0;i<2500;i++){
 long before=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
 Apply(toJSON,source,null,Stream.Null);
 double time=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
 long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
 ms.Add(time);mem.Add(bytes);
}
if(!check.AsSpan().SequenceEqual(Collect(toJSON,source,null)))throw new Exception("unstable");
Console.WriteLine(JsonSerializer.Serialize(new{runtime=Environment.Version.ToString(),hash,output=Convert.ToHexString(SHA256.HashData(check)),precedingMs,ms,mem}));

return;
}
foreach(int n in new[]{200,10000}){
 var json=JsonSerializer.Serialize(Enumerable.Range(1,n).Select(i=>new {id=i,name="tést & <"+i+"> \"雪\"\n",amount=i+0.125m,paid=i%2==0,items=new object?[]{i%7,null,"ok"}}),new JsonSerializerOptions{Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping});
 var xml=Str(Collect(toXML,"<root/>",json));
 if(XDocument.Parse(xml).Root!.Elements().Count()!=n)throw new Exception("count");
 foreach(var (label,t) in new[]{("json2xml",toXML),("xml2json",toJSON),("forward",forward),("escape",escape),("validate",validate),("indent",indent),("identity",identity)}){
  if(n==200 && (t==escape||t==validate||t==indent||t==identity))continue;
  bool fromJSON=t==toXML||t==escape||t==validate;
  string source=fromJSON?"<root/>":xml;
  string? param=fromJSON?json:null;
  byte[] check=Collect(t,source,param);
  var output=fromJSON||t==identity?Str(Collect(toJSON,Str(check),null)):Str(check);
  if(!JsonNode.DeepEquals(JsonNode.Parse(json),JsonNode.Parse(output)))throw new Exception("roundtrip "+label);
  int samples=n==200?101:15;
  for(int i=0;i<(n==200?350:15);i++)Apply(t,source,param,Stream.Null);
  List<double> ms=new(); List<long> mem=new();
  for(int i=0;i<samples;i++){
   long before=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
   Apply(t,source,param,Stream.Null);
   double time=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
   long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
   ms.Add(time);mem.Add(bytes);
  }
  if(!check.AsSpan().SequenceEqual(Collect(t,source,param)))throw new Exception("unstable");
  Console.WriteLine(JsonSerializer.Serialize(new{ver,runtime=Environment.Version.ToString(),n,label,sourceHash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(param??source))),input=Encoding.UTF8.GetByteCount(param??source),size=check.Length,hash=Convert.ToHexString(SHA256.HashData(check)),ms=ms.Order().ElementAt(samples/2),bytes=mem.Order().ElementAt(samples/2)}));
 }
}
