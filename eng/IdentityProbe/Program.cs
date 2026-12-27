using System.Diagnostics;
using System.Xml;
using System.Xml.XPath;
using System.Text.Json;
using System.Security.Cryptography;
using Xsl3.Benchmarks;
using Stock = System.Xml.Xsl.XslCompiledTransform;
using Engine = Xsl3.XslCompiledTransform;
public static class Probe
{
public static Action<Stream> Create(string spec, bool stock)
{
 var f=spec.Split(':'); int n=int.Parse(f[0]);string name=f[1]; bool tree=f[2]=="tree";
 var xml=Corpus.Orders(n);
 XmlReader Reader()=>XmlReader.Create(new StringReader(xml),new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit},"file:///input.xml");
 using var data=Reader();
 var doc=new XPathDocument(data,XmlSpace.Preserve);
 var sheet=File.ReadAllText($"bench/corpus/xslt10/{name}.xsl");
 using var sr=XmlReader.Create(new StringReader(sheet));
 Action<Stream> run;
 if(stock){
  var t=new Stock();t.Load(sr);
  if(tree)run=s=>t.Transform(doc,null,s);else run=s=>{using var r=Reader();t.Transform(r,null,s);};
 }else{
  var t=new Engine();t.Load(sr);
  if(tree)run=s=>t.Transform(doc,null,s);else run=s=>{using var r=Reader();t.Transform(r,null,s);};
 }
 return run;
}
}
