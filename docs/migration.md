# Moving from System.Xml.Xsl

Xsl3 keeps the API of `System.Xml.Xsl.XslCompiledTransform`. For XSLT 1.0 it produces the same output as stock .NET,
byte for byte: `tests/Xsl3.Differential` checks that across the 1.0 corpus on every change.

## The change

```diff
- using System.Xml.Xsl;
+ using Xsl3;
```

`XslCompiledTransform`, `XsltArgumentList`, `XsltSettings`, `XsltException`, `XsltCompileException` and
`XsltMessageEncounteredEventArgs` have the same members. Also change:

- `catch (System.Xml.Xsl.XsltException)` to `catch (Xsl3.XsltException)`: Xsl3's exceptions are its own types.
- `XslTransform` (obsolete since .NET 2.0) isn't provided; move to `XslCompiledTransform`.
- `System.Xml.Xsl.XsltContext` stays where it is: it belongs to `System.Xml`'s XPath 1.0 engine, not to XSLT.

`msxsl:script` throws `PlatformNotSupportedException`, as it does on .NET (Core). Extension objects
(`XsltArgumentList.AddExtensionObject`) work as before; `XsltSettings.EnableExtensionFunctions = false` turns them off.

[docs/divergences.md](divergences.md) lists every known difference from stock; there are a few, all fixes of stock
bugs.

## What you gain without changing stylesheets

- **Speed.** XSLT 1.0 runs about 1.4× faster than stock on average ([docs/performance.md](performance.md)).
  `UseCompactTree = true`, set before `Load`, parses inputs into a tree that takes about 60% of `XPathDocument`'s memory;
  the visible differences are the strings `generate-id()` returns and the order between nodes from different
  documents (compact trees come in the order they were built, so the input comes before `document()`'s).
- **Limits.** `XsltSettings.Timeout`, `MaxRecursionDepth`, `MaxOutputBytes` and `XsltArgumentList.CancellationToken`
  stop runaway transformations with an error instead of hanging or crashing the process; `UseDedicatedThread` gives
  deeply recursive stylesheets a large stack.

## Streaming after 1.3.22

Newly compiled streamable stylesheets use forward input by default under Strict.
Ordinary stylesheets and pre-built trees keep their existing execution paths.
To retain tree execution, set `XsltSettings.StreamedExecution = false` before
compilation. A process that previously relied on leaving `XSL3_STREAM_STRICT`
unset can use `0` for the same tree control when the per-stylesheet setting is null.
The explicit per-stylesheet choice takes precedence.

Streamed initial selection and global context are independent. Check stylesheets
that refer to the initial document from globals. A forward transform can emit output
before encountering an error later in the input. Write to a temporary destination
when partial output is unacceptable. Saved stylesheets keep their compiled input mode
and fork capacity until recompiled. The new default is 512 events, previously 64.
See the [streaming guide](getting-started.md#streaming-xml).

## 1.3.2 experimental streaming checkpoint

Execution defaults to trees. To try forward execution for eligible stylesheets, set
`XSL3_STREAM_STRICT=1` before compiling or loading the stylesheet source. `Streamability = Strict`
controls static checking. Saved stylesheets preserve the execution mode and fork buffer capacity
selected at compile time. Supplied XDM trees remain trees, and caller-owned readers remain borrowed.

For the XSLT 3.0 API, set `Xslt30Transformer.GlobalContextItem` separately when global variables
require a context node. Reader, stream and URI `ApplyTemplates` overloads use a separate initial
selection, including in a non-streamable mode. The supplied global context node stays grounded.

See the [1.3.2 release notes](releases/1.3.2.md).

## 1.2.0: unions in streamable constructs

A union of two striding expressions is crawling (XSLT 3.0 §19.8.8.4), even for sibling child paths
such as `(/BOOKLIST/ITEM | /BOOKLIST/MAGAZINE)`. Earlier releases treated those as striding, an
extension the specification allows only when the user asks for one. `XsltStreamabilityMode.Strict` is
the default, so a streamable template, `xsl:source-document` or other declared construct that depended
on that, and compiled with 1.1.7, now raises XTSE3430 when it is compiled. Select `Fallback` to run it
unstreamed, or select both kinds of node in one step, for example `/BOOKLIST/*[self::ITEM or self::MAGAZINE]`,
which is striding. Update all three packages to 1.2.0 together and regenerate saved stylesheets.

## 1.1.7: bounded P7 runtime checkpoint

Default execution remains tree-based, as in the preceding published releases. `XsltSettings.Streamability`
controls static analysis; `Strict` does not enable experimental forward execution by itself.
The explicit development switch remains available for qualification, with `supports-streaming = no`.
The original streaming memory and throughput requirements remain unchanged and unmet.

Update all three packages to 1.1.7 together and regenerate saved stylesheets with the matching compiler.
The release includes accumulator/copy provenance, schema defaults and fork lifecycle corrections,
plus allocation reductions in dynamic calls, temporary trees and grouped state. See the
[release notes](releases/1.1.7.md) and [checkpoint boundary](plan/p7-runtime-checkpoint.md).

## 1.1.0: streamability declarations

Version 1.1.0 checks streamability declarations with `XsltSettings.Streamability = XsltStreamabilityMode.Strict`
by default. Rejected declarations can raise `XTSE3430`. To permit ordinary tree execution when analysis cannot
establish streamability, explicitly select `XsltStreamabilityMode.Fallback`. This setting controls analysis;
normal execution remains tree-based and streaming remains unsupported. See [release notes](releases/1.1.0.md).

## 1.1.1: backwards-compatible instructions in streamable content

Version 1.1.1 additionally applies §3.9.1 to instructions processed with XSLT 1.0 behavior inside declared-streamable
content, including otherwise motionless instructions. Strict analysis reports `XTSE3430`; remove the streamability
claim or explicitly select Fallback for tree execution, or update the instruction's version when the 2.0/3.0 semantics
are appropriate. See [1.1.1 release notes](releases/1.1.1.md). Ordinary non-streamable compatibility behavior is retained.

## 1.1.3: basic validation and schema availability

With `SchemaAware=false`, `validation="lax"` now compiles and strips annotations, as basic XSLT
processing requires. Explicit `strip` and basic `preserve` also strip annotations from source documents
in grounded and experimental forward execution, including inputs from validating readers.
Whitespace rules apply after stripping annotations, while `xml:space` and source identity metadata
are retained. Positioned 2.0+ provider readers use the shared scoped view before filtering.
Strict validation still requires schema-aware processing (`XTSE1660` otherwise).

With schema-awareness enabled, lax validation without declarations retains `xs:anyType` annotations;
it does not behave like the basic processor's strip policy. `XsltSettings.Schemas` remains the catalog
for `xsl:import-schema`; supplying a validating reader does not implicitly import declarations for a
separate strict-validation request. Existing supplied annotations can be preserved without an import.
Import the required schema before requesting explicit strict validation, or select preserve when the
caller intends to retain its provider's existing annotations.

Regenerate affected saved stylesheets to compile the corrected grounded strip path. Use matching
compiler/runtime packages; no public API or saved-format change is introduced. See the
[P7D close-out](plan/p7d-validation-contracts.md) and [1.1.3 release notes](releases/1.1.3.md).

## 1.1.2: positioned source-reader boundaries

Version 1.1.2 fixes experimental `xsl:source-document` execution when a resolver returns an `XmlReader`
positioned on an element: only that subtree is visible, and the borrowed reader remains open at its boundary.
Following siblings are no longer included. Positioned source and initial readers also retain inherited
namespace bindings used by QName values, while preserving validation and annotation policies.

No public API or saved-assembly format changes are introduced. Update `Xsl3`, `Xsl3.Build` and `Xsl3.Cli`
together and regenerate saved stylesheets with matching compiler/runtime versions. Runtime compilation
still requires dynamic code; NativeAOT uses saved stylesheets. Streaming remains unsupported and
`supports-streaming` remains `no`. See the [1.1.2 release notes](releases/1.1.2.md).

## Moving stylesheets to XSLT 3.0

Change `version="1.0"` to `version="3.0"` and the stylesheet runs on the XSLT 3.0 processor. Things to know:

- **XPath 2.0+ is stricter about types.** `'1' = 1` is a type error in 2.0 (it was true in 1.0); an empty
  sequence in arithmetic gives an empty sequence, not NaN; `xsl:value-of` outputs every item of a sequence, separated
  by spaces, not just the first. Regions marked `version="1.0"` keep the 1.0 rules (backwards-compatible mode), and
  `XsltSettings.VersionMode = XsltVersionMode.BackwardsCompatible` runs a whole `version="1.0"` stylesheet on the 3.0
  processor that way.
- **Parameters keep their .NET types.** In a 2.0+ stylesheet an `int` passed with `AddParam` is an `xs:integer`, a
  `DateTime` an `xs:dateTime`, a dictionary a map ([README](../README.md#parameters-of-xslt-20-and-30-stylesheets)). In
  1.0 every number was a double and a `DateTime` a string.
- **Reaching outside is opt-in.** `doc()`, `unparsed-text()` and `json-doc()` need `EnableDocumentFunction`, like
  `document()`; `xsl:result-document` writing files needs `EnableResultDocument` and a `BaseOutputUri`;
  `xsl:evaluate` needs `EnableEvaluate`.
- **Secondary result delivery.** Set `XsltArgumentList.ResultDocumentHandler` to receive serialized results
  from legacy `Transform` calls, including saved stylesheets under NativeAOT. It has the same URI/writer contract
  as `Xslt30Transformer.ResultDocumentHandler`: Xsl3 owns and disposes each returned writer on completion,
  errors and cancellation. A relative target can remain relative without a base output URI. Forward execution
  can write partial output before a later error. The handler is scoped to that invocation.
- **Result trees are sequences.** `TransformToItems` is internal; to get the result as values rather than markup, use
  the 3.0 API ([docs/getting-started.md](getting-started.md)), whose `CallTemplate`, `ApplyTemplates` and
  `CallFunction` return `XdmValue`s.
- **Grouping, sorting and keys.** `xsl:for-each-group` replaces Muenchian grouping, and `xsl:sort` sorts by code
  point unless a collation is named; the 3.0 rewrites of the classic 1.0 benchmarks run faster on Xsl3 than the 1.0
  originals do on stock.

## Ahead-of-time compilation

Stock `xsltc.exe` and `Load(Type)` exist for .NET Framework only. Xsl3's `CompileToAssembly` (on .NET 9+) and the
`Xsl3.Build` MSBuild targets save compiled stylesheets as assemblies that `Load(Type)` loads without compiling, also
under NativeAOT.


During P7 development, recompile saved stylesheets to receive the node-only `xsl:copy-of` content fix.
It preserves the compiler's node-only result information so a containing constructor can emit incrementally
instead of buffering its complete content. Existing saved assemblies remain load-compatible and keep their
previous emitted code; the namespace-scope runtime cache applies independently. This does not enable a
streaming-support claim or change the development switch and memory budgets. See
[copy-content evidence](streaming-copy-content-2026-10-24.md).

Overlapping descendant value consumption in development streamed execution can use temporary storage.
The source document owns two delete-on-close spill files and reuses them between sequential windows.
The OS temporary directory must be writable; Unix files are created owner-only. Cancellation and
source failures release the files with the document. Plain forward navigation retains its existing
position checks, and explicit `copy-of()`/`snapshot()` keeps its own grounding behavior. See
[value replay, bounds and remaining streaming requirements](streaming-value-replay-2026-10-25.md).
