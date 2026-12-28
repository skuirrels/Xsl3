# Getting started with Xsl3

Xsl3 runs XSLT 1.0, 2.0 and 3.0 stylesheets and XPath 3.1 on .NET 8 and .NET 10. It has two APIs:

- **`XslCompiledTransform`**, the API of `System.Xml.Xsl`. Existing code moves over with a `using` change, and XSLT 1.0
  stylesheets give byte-identical output ([docs/migration.md](migration.md)).
- **The XSLT 3.0 API**: `XsltCompiler`, `XsltExecutable` and `Xslt30Transformer`, with XDM values. Use it to start a
  stylesheet at a named template, a mode or a function, to pass and receive maps, arrays and sequences, and to handle
  messages and secondary results.

```
dotnet add package Xsl3 --prerelease
```

## Compile once, run many times

```csharp
using Xsl3;
using Xsl3.Xdm;

var compiler = new XsltCompiler();
XsltExecutable report = compiler.Compile(new Uri("file:///styles/report.xsl"));
```

An `XsltExecutable` is immutable and thread-safe: compile it once and keep it. A compile error is an
`XsltStaticException`; its `Errors` list every error with its code, module, line and column.

Each run uses an `Xslt30Transformer`. Transformers are cheap; use one per thread.

```csharp
Xslt30Transformer transformer = report.CreateTransformer();
transformer.StylesheetParameters[new QName("title")] = new XdmAtomicValue("Quarterly report");

using FileStream input = File.OpenRead("orders.xml");
XdmNode orders = XdmNode.Load(input, "file:///data/orders.xml");
using FileStream output = File.Create("report.html");
transformer.ApplyTemplates(orders, output); // serialized as the stylesheet's xsl:output says
```

## Entry points

| Call | Starts with |
|---|---|
| `ApplyTemplates(selection, …)` | templates applied to any sequence, in the default mode or a named one (`Xslt30Transformer.UnnamedMode` for `#unnamed`) |
| `CallTemplate(name, …)` | a named template; `null` is `xsl:initial-template` |
| `CallFunction(name, args)` | a public stylesheet function |

`ApplyTemplates` and `CallTemplate` write to a `Stream`, `TextWriter` or `XmlWriter`, or return the result sequence as
an `XdmValue` when called without a destination. Initial template and mode parameters, tunnel ones too, are
dictionaries of `QName` to `XdmValue`:

```csharp
XdmValue rows = transformer.CallTemplate(new QName("rows"),
    parameters: new Dictionary<QName, XdmValue> { [new QName("limit")] = new XdmAtomicValue(10L) },
    tunnelParameters: new Dictionary<QName, XdmValue> { [new QName("currency")] = new XdmAtomicValue("EUR") });

var totals = (XdmMap)transformer.CallFunction(new QName("urn:report", "totals"), rows);
foreach (var (key, value) in totals.Entries)
{
    Console.WriteLine($"{key}: {value}");
}
```

`GlobalContextItem` sets the context item of global variables, and of a named template or function the run starts
with. Applying templates to a single `XdmNode` makes that node the global context item too when none is supplied
explicitly. The reader, stream and URI `ApplyTemplates` overloads keep their initial selection separate:
set `GlobalContextItem` explicitly if global variables require a context node. That node remains grounded even
when the initial selection streams.

## Values

| Type | Holds |
|---|---|
| `XdmValue` | a sequence of items; `XdmValue.MakeValue(object)` converts .NET values |
| `XdmNode` | a node; `XdmNode.Load` parses into Xsl3's compact tree, `new XdmNode(navigator)` wraps any `XPathNavigator` |
| `XdmAtomicValue` | an atomic value, with its type (`TypeName`) and .NET form (`Value`); `new XdmAtomicValue("2026-10-21", xs:date)` constructs any built-in type |
| `XdmMap`, `XdmArray` | maps and arrays, immutable |
| `XdmFunctionItem` | a function item (its name and arity) |

## Handlers and settings

```csharp
transformer.MessageHandler = text => logger.LogInformation("{Message}", text);
transformer.TraceHandler = (value, label) => logger.LogDebug("{Label}: {Value}", label, value);
transformer.BaseOutputUri = new Uri("file:///out/report/main.html");
transformer.ResultDocumentHandler = uri => new StreamWriter(Path.Combine("out", Path.GetFileName(uri.LocalPath)));
transformer.CancellationToken = cancellation.Token;
```

What a stylesheet can reach is off unless `XsltSettings` turns it on: `document()` and `doc()`
(`EnableDocumentFunction`), `xsl:evaluate` (`EnableEvaluate`), secondary result files (`EnableResultDocument`, confined
to the base output URI's directory), environment variables (`EnableEnvironmentVariables`). `Timeout`,
`MaxRecursionDepth` and `MaxOutputBytes` bound a run. Set them on `XsltCompiler.Settings`.

<a id="experimental-streaming"></a>
## Streaming XML

Declare a streamable mode in the stylesheet. For example, save this as `report.xsl`
to copy a document as its elements arrive.

```xml
<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
  <xsl:mode streamable="yes" on-no-match="shallow-copy"/>
</xsl:stylesheet>
```

Pass a forward source and write directly to a destination. A caller-owned reader stays open.

```csharp
var compiler = new XsltCompiler();
var executable = compiler.Compile(new Uri(Path.GetFullPath("report.xsl")));
using var reader = XmlReader.Create("input.xml");
executable.CreateTransformer().ApplyTemplates(reader, Console.Out);
```

The legacy API also accepts an `XmlReader` through `XslCompiledTransform.Transform`.
Existing XDM trees remain trees. The initial selection does not supply a global context
item in a streamed initial mode. Supply a separate grounded global context when required.
Writing to a stream avoids accumulating the complete result in memory.

| Setting at compilation | Effect on eligible input |
|---|---|
| Default (`Streamability = Strict`, `StreamedExecution = null`, `AutoStreaming = false`) | Read forward. Reject non-guaranteed declarations with `XTSE3430`. |
| `Streamability = Fallback`, `StreamedExecution = null`, `AutoStreaming = false` | Allow fallback and use trees. |
| `AutoStreaming = true`, `StreamedExecution = null` | Select the initial input representation per call using the byte threshold. |
| `StreamedExecution = true` or `false` | Request forward input or force trees for this stylesheet. Static checks still apply. |

When Fallback and a forward override are both enabled, a source document that
fails the streamability check uses a tree. An eligible sibling can still stream.

With both per-stylesheet overrides unset, the process switch `XSL3_STREAM_STRICT=1` or `0` overrides the
default with forward or tree execution respectively. Saved stylesheets retain the compiled
choice. The system property `xsl:supports-streaming` reports processor capability.

The default fork buffer holds up to 512 logical events. Set `StreamingBufferCapacity = 64`
before compilation to retain the earlier limit. Large nodes, explicit snapshots, retained
values and buffered output can each consume additional memory. A total computed at the end
of the document cannot be emitted early. See the [measurements and limits](plan/p7-production-evidence.md).

### Automatic streaming by input size

Set `AutoStreaming` before compiling a stylesheet with a streamable initial mode.
For example, reuse the report stylesheet above with a file stream.

```csharp
var compiler = new XsltCompiler();
compiler.Settings.AutoStreaming = true;
compiler.Settings.AutoStreamingThresholdBytes = 100_000_000; // optional, decimal MB
var report = compiler.Compile(new Uri(Path.GetFullPath("report.xsl")));
using var input = File.OpenRead("input.xml");
report.CreateTransformer().ApplyTemplates(input, baseUri: new Uri(input.Name), destination: Console.Out);
```

The threshold must be a positive `long`. The provisional default is 100 MB
(100,000,000 bytes). Setting just the threshold leaves automatic selection off.

| Initial input | Selection for an eligible mode |
|---|---|
| Seekable XML stream | Use a tree when `Length - Position` is below the threshold. Stream at equality or above. Count encoded bytes, including any remaining BOM. |
| `ApplyTemplates(Uri)` or legacy `Transform(string, ...)` | Measure the stream opened for the input, if available. A URI fragment selected by the 3.0 API has unknown size. |
| `XmlReader`, pipe, non-seekable decompressor or unavailable size | Keep forward execution. Reader base URIs and compressed file sizes cannot establish the XML byte count. |
| Existing XDM or XPath tree | Keep the tree. |

Supply decompressed XML through a stream such as `GZipStream`. The selector never
opens a second input, reads ahead, seeks or buffers data to discover a size.
It uses the same stream the parser receives. A caller-owned input stays open.
A small input takes memory for the tree and can delay the first output until parsing
finishes. A large or unknown input can emit partial output before an error.

Explicit `StreamedExecution = true` or `false` takes priority over auto. For the
initial input, auto takes priority over `XSL3_STREAM_STRICT` and the execution
defaults of Strict and Fallback. Strict still rejects invalid declarations with
`XTSE3430`. Ineligible modes use trees. The threshold does not apply to
`xsl:source-document` or external merge sources.

Both sizes use one forward-capable compiled entry. The initial source stays
separate from the global context item even when small. No error triggers a retry.
A saved stylesheet retains its compiled policy and threshold, including when
loaded under NativeAOT. Recompile to opt in or change the cutoff.

## Errors

A dynamic error is an `XsltDynamicException` with the error's `Code` (a `QName`: `err:XTDE0640`, a stylesheet's own
from `fn:error`, or `Q{http://xsl3/err}cancelled`, `recursion-limit`, `output-limit`, `extension-error`), its
`Description` and `ErrorObject`. Its `StylesheetStack` lists the templates and functions that were running, innermost
first. Without tracing it is read from the .NET stack and leaves out functions that were inlined or tail-called; with
`XsltSettings.EnableTracing` it is complete, and an `IXsltTraceListener` sees each start and end.

## Extension functions

```csharp
compiler.RegisterExtensionFunction(new QName("urn:acme", "vat"), 1,
    args => new XdmAtomicValue((decimal)((XdmAtomicValue)args[0][0]).Value * 1.2m));
```

A stylesheet calls it as `acme:vat($price)`, and `function-available('acme:vat', 1)` is true. An exception it throws is
`Q{http://xsl3/err}extension-error`, which `xsl:try` can catch.

## Packages and static parameters

```csharp
compiler.Packages.Add(new Uri("file:///styles/common.xsl")); // its xsl:package name and package-version
compiler.StaticParameters[new QName("debug")] = new XdmAtomicValue(false);
```

## Ahead of time and NativeAOT

`XslCompiledTransform.CompileToAssembly` saves a compiled stylesheet as an assembly, and `Load(Type, XsltSettings)` loads
it without compiling, which works under NativeAOT. The `Xsl3.Build` targets do this at build time for
`<XsltStylesheet Include="report.xsl" TypeName="Stylesheets.Report" />` items; see `src/Xsl3.Build/README.md` and
`samples/Xsl3.AotSample`. A compiled stylesheet runs only on the version of Xsl3 that compiled it; `Load(Type)` refuses
another.

## The command line

`src/Xsl3.Cli` is the `xsl3` tool: `xsl3 transform`, `xsl3 compile` and `xsl3 explain` (the optimized QIL a
stylesheet compiles to).
