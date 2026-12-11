using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using Xsl3;
const string sheet = """
<xsl:stylesheet xmlns:xsl="http://www.w3.org/1999/XSL/Transform" version="3.0">
<xsl:mode streamable="yes" on-no-match="shallow-copy"/><xsl:output omit-xml-declaration="yes"/>
</xsl:stylesheet>
""";
int depth = int.Parse(args[0]), elements = int.Parse(args[1]);
bool forward = args[2] == "stream";
var xml = new StringBuilder("<root xmlns='urn:default' xmlns:q='urn:fixed'>");
for (int g=0; g<elements/depth; g++) {
  for (int n=0;n<depth;n++) xml.Append($"<n xmlns:p='urn:{n}' q:id='{n}'>");
  xml.Append("payload");
  for (int n=0;n<depth;n++) xml.Append("</n>");
}
xml.Append("</root>");
string input = xml.ToString();
var unit = new XslCompiledTransform();
using var xsl = XmlReader.Create(new StringReader(sheet));
unit.Load(xsl, new XsltSettings { StreamedExecution = forward }, null);
string Measure(string input)
{
  using var src = XmlReader.Create(new StringReader(input));
  using var dest = new StringWriter();
  unit.Transform(src, null, dest);
  return dest.ToString();
}
Measure("<root xmlns:q='urn:fixed'><n q:id='1'>test</n></root>");
long start = Stopwatch.GetTimestamp(), allocated = GC.GetTotalAllocatedBytes(true);
string output = Measure(input);
var ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
long bytes = GC.GetTotalAllocatedBytes(true)-allocated;
Console.WriteLine($"{ms:F3}\t{bytes}\t{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(output)))}\t{output.Length}");
