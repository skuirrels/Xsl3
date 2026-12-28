# Remaining scope: everything after P5

> **Streaming after 1.3.22**. See [qualification and measurements](p7-production-evidence.md)
> and the [handoff](p7-handoff.md) for the development branch. The original requirements
> remain in force. Earlier release and integration notes below describe historical revisions.

> **Historical handoff, 2026-11-05:** the owner resumed the full P7 objective: “continue with phase 7 until it's complete”.
> Phase A accounting shipped in 1.2.0, and extension review and further evidence shipped in 1.3.0.
> [PR #33](https://github.com/skuirrels/Xsl3/pull/33) merged at `8582a5b`; the next implementation is
> [S3-25 verifier coverage](p7-verifier-coverage.md). See [phase A](p7-phase-a.md) for remaining evidence gaps.
> Streaming remains unsupported and all original acceptance targets remain required. Older stopping points
> and progress entries below are historical.

> **P7H bounded implementation and local close-out complete:** the
> [Debug compiler source-line phase](p7h-debug-source-line-contracts.md) resolves the original
> bare-variable expressions for all six P7G contracts, with passing metadata, diagnostic,
> Release/Debug, saved/native, regression and performance gates. See the
> [close-out](../p7h-debug-source-lines-2026-10-29.md). [PR #26](https://github.com/skuirrels/Xsl3/pull/26)
> is merged with all required CI checks passing. Release version: 1.1.6;
> full P7 was outside that release and streaming remains unsupported.

> **P7G bounded implementation complete:** the [copied-attribute identity phase](p7g-attribute-identity-contracts.md)
> resolves DTD ID/IDREF/IDREFS × preserve/strip, with source, detached-copy and reconstructed-document
> controls and passing local regression/allocation gates. See the [close-out](../p7g-attribute-identity-2026-10-29.md).
> [PR #25](https://github.com/skuirrels/Xsl3/pull/25) merged and P7G shipped in 1.1.5;
> The [compiler finding](p7g-deferred.md) is resolved by P7H. P7G release: 1.1.5.

> **P7F complete:** the bounded [identity allocation phase](p7f-identity-allocation.md) reduces allocation
> 23.55% across all three original input sizes on Linux/macOS, with passing throughput and regression
> checks. Full memory failures remain visible in the [close-out](../p7f-identity-allocation-2026-10-29.md).
> [PR #23](https://github.com/skuirrels/Xsl3/pull/23) is merged; release 1.1.4 contains P7F. Full P7 and supported streaming remain deferred.

> **P7E closed as an audit:** the bounded [memory-budget diagnosis](p7e-memory-budget-diagnosis.md)
> reproduces all four 1.1.3 memory matrices and repeated identity cohorts. Linux remains 0/16 and macOS
> 13/16 at 20 MiB; both pass 16/16 at 200 MiB. No runtime change or patch release is proposed.
> See the [diagnostic report](../p7e-memory-diagnosis-2026-10-28.md). Full P7 remains deferred.

> **P7D completion:** the bounded [schema-validation contracts phase](p7d-validation-contracts.md)
> resolves six selected case dispositions and corrects basic lax/strip processing. Version 1.1.3 contains these
> corrections. No full-P7 scope or streaming feature claim is added.
>
> **2026-10-29 release boundary:** P7A closes the implemented foundations for 1.1.0; P7B closes bounded analysis for 1.1.1;
> P7C closes positioned source-reader correctness for 1.1.2; P7D closes schema-validation contracts for 1.1.3;
> P7E closes the diagnostic audit; P7F closes attribute-copy allocation reduction for 1.1.4.
> Full P7 runtime/performance work is deferred and streaming remains unsupported.
> Use the [P7F close-out](../p7f-identity-allocation-2026-10-29.md) for current scope and evidence; historical progress
> entries below do not expand this release. Release version: 1.1.6.
>
> [P7B analysis is closed](p7b-analysis-closeout.md#p7b-completion) under the owner's explicit reviewed-suite
> revision. Original raw results are retained; runtime, memory and throughput targets remain unchanged.
>
> **P7C completion:** the bounded [positioned source-reader phase](p7c-runtime-correctness.md) is merged,
> with Linux, Windows, NativeAOT and performance CI passing. Release 1.1.2 contains its runtime corrections.
> This does not resume the full P7 memory/throughput scope.

This is the brief for whoever carries Xsl3 from here: what is left of the SPEC.md roadmap once Phase 5
(`xsl:evaluate` and serialization completion, merged in skuirrels/Xsl3#1) is done. It covers:

- the end of Phase 4 (performance and code generation);
- the public API and settings the spec promises;
- the conformance long tail;
- Phases 6 (schema-awareness) and 7 (streaming);
- the test and release infrastructure, and the road to 1.0.

Read SPEC.md first. Section numbers below (§n) are SPEC.md's.

Each workstream says what exists today, what is left, how to know it's done, and what it touches, so that
several sessions can work in parallel without editing the same files. Measured numbers are from
2026-10-20/21 (Release, .NET 10). Re-measure before quoting them.

## Where things stand

| Gate | Now | Target |
|---|---|---|
| Upstream `XslCompiledTransform` tests (1.0 regression gate) | 1661 / 1661, .NET 8 and 10 | 100%, always |
| Differential, byte-for-byte against stock on the 1.0 corpus | 394 / 394 | 100%, always |
| W3C QT3 (XPath 3.1, F&O 3.1, higher-order functions claimed) | 21,884 passed, 0 failed (100%) | ≥ 99% on claimed features (Hardening, met) |
| W3C xslt30-test, 3.0 profile | 8,845 passed, 22 failed, 42 not run (99.8%), `schema_aware` claimed | ≥ 99% on claimed features (Hardening, met) |
| W3C xslt30-test, 2.0 profile | 4,588 passed, 9 failed (99.8%) | ≥ 99% (met) |
| P5 sets (`evaluate`, `output`, `character-map`, `result-document`, `disable-output-escaping`) | 454 / 457 (99.3%) | ≥ 98% (met) |
| XSLT 1.0 throughput against stock | 1.38× geometric mean, never slower | ≥ 1.2× (met), target 1.5× |
| 3.0 rewrites on Xsl3 against the 1.0 originals on stock (time ratio) | identity 0.86, sort 0.71, muenchian 0.97, string-recursion 0.77, key-join 0.95 (medians of three runs, 2026-10-21) | ≤ 1.0 on every pair (§19.6, met) |
| Compact tree memory | 59% of `XPathDocument` | ≤ 75% (met) |
| NuGet | 1.0.0-rc.1 (tagged 2026-10-21; 0.8.0-alpha before it) | 1.0 after P4 (§22 release plan) |

The xslt30-test catalogue has about 14,600 test cases. The 3.0 profile runs about 8,000 of them. Most of the
rest depend on features Xsl3 doesn't claim yet:

| Feature | Tests that need it | Workstream |
|---|---:|---|
| `streaming` | 2,983 | 7 (P7) |
| `schema_aware` | 933 | 6 (claimed 2026-10-21 with `XsltSettings.SchemaAware`) |
| `backwards_compatibility` | 122 | 4 (claimed 2026-10-21) |
| `XML_1.1` | 65 | 4 (decide, probably declare unsupported) |
| `xsl-stylesheet-processing-instruction` | 18 | 4 (claimed 2026-10-21) |
| `built_in_derived_types` | 10 | 6 |
| `XSD_1.1` | 8 | 6 (decision) |
| `streaming-fallback` | 7 | 7 |
| `enable_assertions` (`xsl:assert`), `sweep_and_posture` | (treated as unsatisfied by the runner) | 4, 7 |

`tests/Xsl3.W3C/Xslt30/Profile.cs` decides what is claimed. Claim a feature only when its tests pass.

## How to work

### Setup

- .NET 8 and .NET 10 SDKs (see `global.json`).
- `eng/fetch-w3c.sh` fetches the W3C suites into `external/`.
- Python 3 is handy for editing scripts; the earlier phases used it.

### Gates before every push to main

1. `dotnet build Xsl3.slnx -c Release`
2. `dotnet test tests/Xsl3.Tests -c Release`: net8.0 and net10.0.
   - `CompactTreeTests.TakesLessMemoryThanXPathDocument` is flaky under parallel runs (`GC.GetTotalMemory`).
     Fixing it is item 8.4.
3. `dotnet test tests/Xsl3.Upstream.Tests -c Release --filter "category!=failing"`: all pass.
4. `XSL3_UPDATE_BASELINES=1 dotnet test tests/Xsl3.W3C -c Release`, then `git diff tests/Xsl3.W3C/baselines`.
   - The diff may only remove lines. A test that newly fails is a regression, even if the pass count rose.
   - Some tests "pass" by raising an unexpected exception where an error is expected; the reports count
     "expected errors passed without a matching code" (`XSL3_XSLT30_CODES=file` lists them). When a change makes such a test produce a result
     instead, it is a real regression. P4 found twelve that had been passing only because .NET's
     `XmlWellFormedWriter` threw.
5. `XSL3_XSLT30_PROFILE=2.0 dotnet test tests/Xsl3.W3C -c Release -f net10.0 --filter "FullyQualifiedName~Xslt30Run"`:
   the 2.0 profile must not drop.
6. `dotnet test tests/Xsl3.Differential -c Release`: 394 / 394 (about 20 minutes per framework).

When iterating, `XSL3_XSLT30_SETS=set1,set2` and `XSL3_QT3_SETS=...` run chosen sets; `eng/xslt30-sets.sh`
wraps the first.

### Conventions

- Commit as the repository owner's git identity. No attribution lines in commit messages or PR descriptions.
- Push to main at milestones, or work on a branch and open a PR when another session is active in the same
  files.
- Ask the owner before force pushes, history rewrites, releases, tags or NuGet publishing. Deployment
  approvals for the Release workflow are the owner's to give; never approve them through the API.
- Report measured numbers, honestly, with how they were measured. The bench machine is noisy: quote medians
  of three or more runs and the spread.
- Every change to code inherited from upstream carries an `// Xsl3:` comment saying why (docs/internals.md).
  Performance changes are marked `Xsl3 (P4)`.
- Keep README.md (gates table, What's outstanding, Roadmap), docs/conformance.md (history rows),
  docs/performance.md and docs/nuget/README.md current with every milestone.
- XSLT 1.0 output must stay byte-identical to stock. Anything that could change it must keep 1.0 on the
  existing path, or be gated by `_qil.Xslt2`, `XmlQueryRuntime.IsXslt2` or similar.

### Tools

- `tools/Xsl3.Dev`:
  - `run <xsl> <xml>` transforms.
  - `XSL3_DEV_TIME=n` times n runs and prints the median.
  - `qil` and `qilopt` dump the QIL before and after the optimizer.
- `bench/Xsl3.Benchmarks`:
  - `pairs [orders] [names]` compares the 3.0 rewrites with stock on the 1.0 originals (`XSL3_PAIRS_DUMP=dir`
    keeps the outputs).
  - `quick`, `quick30` and `corpus <orders> <file>` are quicker checks.
  - BenchmarkDotNet suites: `Xslt10Transform`, `Xslt10Compile`, `InputParse`, `Xslt10EndToEnd`, and
    `Xsl3Profile`/`Xsl3Profile30` for EventPipe CPU sampling to speedscope files.

## Workstreams

The numbering is for reference, not order; the last section suggests an order. Sizes are rough: S is days,
M is one to three weeks, L is a month or more, XL is several months (SPEC §22's person-month estimates).

### 1. Phase 4 close-out: 2.0/3.0 speed

**State.** Unboxed ("typed") code generation for the hot XPath functions, the direct result writer,
one-pass shallow-copy, string-keyed grouping, native number sort keys and map lookup tables are done.
docs/performance.md has the history and the reasons. Four of the five rewritten pairs are under 1×.

1.1 **key-join under 1× reliably** (S). It measures 0.94–1.07×.
   - Profile with `Xsl3Profile30` (pairs/key-join).
   - What's left is the dynamic call `$products(string(@sku))` (`X31IsMap`/`X31MapLookup`), the
     `$product/@name` path over an `item*` variable (`X31Nodes` + `DocOrderDistinct`), and
     `format-number`.
   - A variable bound to a single map, or a single node, could keep a typed Let instead of `item*`.
     That is the general fix and also helps every other stylesheet.

1.2 **Direct writer differences** (S). P5 left three `output` failures that come from the 2.0+ direct
   result path (P4: `XslCompiledTransform.DirectPrincipalSettings`, which writes through Xsl3's raw writer
   without `PrincipalResult`):
   - `<a />` instead of `<a/>` (output-0285, output-0311);
   - the xhtml default method (output-0130).

   Fix them in the direct path or its conditions. The byte-comparison test
   `DirectPrincipalResultMatchesThePrincipalResultWriter` must stay green.

1.3 **More 2.0/3.0 benchmarks** (M). The rewritten pairs are only the five 1.0 benchmarks. §19.5 asks for:
   - micro stylesheets per feature (grouping, sorting, keys, regex, string functions, maps, `fold-left`,
     `xsl:iterate`, identity, deep recursion), at 1 KB, 1 MB and 100 MB;
   - XMark at several sizes;
   - real 2.0/3.0 stylesheets (DocBook xslTNG, TEI, SchXslt, XSpec). Check each licence first, and fetch
     them by script rather than committing them.

   §19.6 says the 3.0 versions must never be slower than stock 1.0 on any pair. Add pairs as they are
   written.

1.4 **Template dispatch tables** (§19.2, M). The 3.0 processor still uses upstream's `MatcherBuilder`
   (priority-ordered conditionals).
   - Build per-mode tables keyed by node kind and name: frozen dictionaries, or a perfect hash under 64
     names.
   - Put the wildcard and predicate rules in a fallback list.
   - This matters for stylesheets with many rules (DocBook, TEI); the five pairs barely exercise it.
   - Never for legacy 1.0 mode unless the differential tests stay byte-identical.

1.5 **Automatic indexing** (§19.3, M). Rewrite `E[K = V]` inside loops, where E is loop-invariant and rooted
   at a document, to a lazily built hash index. Guard it with a size threshold and an option. Add a pair or
   micro benchmark that shows the O(n²) → O(n) change.

1.6 **2.0/3.0 compile time and cold start** (S to M). Only 1.0 compile time is measured (`Xslt10Compile`,
   within noise of stock). Add 2.0/3.0 compile and first-transform benchmarks; §19.6 targets them against
   SaxonCS. The V2 loader and generator have never been profiled. The QIL optimizer's
   `inLoopCountsMany` change and the typed paths may have moved compile time.

1.7 **Performance and allocation gates in CI** (§19.1 item 2, §19.5; M).
   - A micro suite on every PR that fails on more than 5% slowdown or more than 5% more allocation.
   - The full corpus nightly.
   - GitHub-hosted runners are noisy, so this needs either a self-hosted runner or relative measurements
     (stock against Xsl3 in the same job).

1.8 **Other §19.4 items, as profiles justify them**:
   - `long` fast paths for `xs:integer` arithmetic. `IntegerValue` (`src/Xsl3/Xdm/AtomicValue.cs`) always
     holds a `BigInteger`, and its comment defers the fast path to P4;
   - `StringBuilder` pooling;
   - `IgnoreComments`/`IgnoreProcessingInstructions` when the stylesheet can't see them;
   - a per-document name index for `//name` (§14.1). There is none; descendant scans are range scans over
     expanded-name ids;
   - the name pool is per `XmlNameTable` (`src/Xsl3/Tree/NamePool.cs`), not per executable as §14.2 says.
     Only change it if profiles show re-mapping costs;
   - opt-in parallelism (`xsl3:threads`, parallel `xsl:fork`): open question 5 in §25.

**Touches.** `src/Xsl3/XPath31/XPath31Compiler.cs`, `src/Xsl3/Xsl/Xslt/QilGenerator.V2.cs`,
`src/Xsl3/Xsl/Runtime/XsltLibrary.*.cs`, `src/Xsl3/Xsl/IlGen/*`, `bench/`.

**Done when.** Every rewritten pair (the five, plus any added in 1.3) is ≤ 1.0× as a median of three runs,
and the gates in 1.7 run in CI.

### 2. Code generation sinks: Sink A, Sink B (`Xsl3.Build`), NativeAOT, Sink C

**State.**
- IL is still emitted as upstream's `DynamicMethod`s, in one shared module (`src/Xsl3/Xsl/IlGen/XmlILModule.cs`,
  marked `[RequiresDynamicCode]`; `XmlIlGenerator.cs` picks it in release builds). Debug builds use an
  `AssemblyBuilder` with `AssemblyBuilderAccess.Run` (not collectible) holding one type of static methods.
- A collectible assembly for tiered PGO was tried and dropped: it gave no measurable gain (docs/performance.md).
- Debug line mapping is a stub: the body of `GenerateHelper.MarkSequencePoint` is commented out, and
  `XsltSettings.IncludeDebugInformation` is internal.
- Function items, closures and maps work without new types: they are runtime-library objects and a compiled
  dispatcher function (docs/plan/p3-xslt30.md, decision 4).
- 2.0+ code reads its constants (cast targets, sequence types, collations, function definitions) from a
  process-wide `ConstantPool` by integer id, filled at compile time.
- There is no `PersistedAssemblyBuilder` use, no `Xsl3.Build` project and no interpreter.
- `Load(Type)` and `Load(MethodInfo, byte[], Type[])` exist from upstream.

2.1 **Plan first** (S). Write `docs/plan/p4-sink-b.md`. A proposal for this already exists as a session card
   ("Plan Sink B (Xsl3.Build) and NativeAOT"). The plan must answer:
   - How the `ConstantPool` and `XmlQueryStaticData` (`OutputExtras`, `ResultDocuments`, `Xslt2`,
     `CompactTree`, `Dispatcher`) survive being saved and loaded in another process. The pool's ids are
     process-local today.
   - Whether to keep `DynamicMethod` for the JIT path (Sink A as SPEC §12.1 describes it may no longer be
     needed, given decision 4) or move to a collectible `AssemblyBuilder`. Measure compile time and memory
     either way (§23 risk 4).
   - Every AOT and trim blocker. Publish a small app with `PublishAot=true` and list the warnings:
     `src/Xsl3/Bridges` uses `UnsafeAccessor` into System.Private.Xml, and there is reflection in the
     runtime library and the early-bound call machinery.

2.2 **Sink B: `Xsl3.Build`** (§12.2, L).
   - Emit to `PersistedAssemblyBuilder` (.NET 9+). For .NET 8 targets, the build task runs on the .NET 10 SDK.
   - Ship an MSBuild task for `<XsltStylesheet Include="…"/>` items.
   - At run time, `XslCompiledTransform.Load(typeof(...))` (and later `XsltExecutable.FromCompiledType`) loads
     the result with zero compile cost.
   - Package it as `Xsl3.Build`, a development dependency (§6.3).
   - Portable PDBs mapping IL to stylesheet lines (§21.3) belong here too.

2.3 **NativeAOT** (G7, L). Precompiled stylesheets run under NativeAOT with no `RequiresDynamicCode` or trim
   warnings. Add a CI job that publishes and runs an AOT sample, and a sampled W3C subset (about 10%, §20)
   through a compiled-assembly round trip.

2.4 **Sink C: QIL interpreter** (§12.3, XL, optional for 1.0). It is needed for:
   - `xsl:evaluate` under NativeAOT (P5 compiles `xsl:evaluate` through the JIT path);
   - runtime-compiled stylesheets under AOT;
   - `Backend = Interpreter` for one-shot transforms;
   - tiered execution, which is optional.

   It must pass the same W3C suites. Without it, `xsl:evaluate` and `Load(string)` must raise a clear error
   under AOT. *Decided (owner, 2026-10-22): 1.0 ships without it; the interpreter is a 1.x to-do (see "After 1.0").*

**Touches.** `src/Xsl3/Xsl/IlGen/XmlILModule.cs`, `XmlIlGenerator.cs`, `src/Xsl3/Xsl/Runtime/ConstantPool.cs`,
`XmlQueryStaticData.cs`, `src/Xsl3/Xslt/XslCompiledTransform.cs`, new `src/Xsl3.Build/`. Mostly separate from
workstream 1's files, except the IL generator.

**Done when.** A sample app using `Xsl3.Build` runs under NativeAOT with no warnings; the sampled W3C
round trip passes; the `Xsl3.Build` package is ready to publish (with the owner's go-ahead).

### 3. The SaxonCS comparison (G5, §19.5–19.6)

**State.** Measured for 1.0.0 (docs/performance.md, "Against SaxonCS-HE"): the micro suite is 1.22× SaxonCS-HE 13.1.0
at 1 MB (median; regex and iterate slower), start-up 1.11×, and 2.7× precompiled, so G5 isn't met. G5 asks for 2.0/3.0
to be faster than SaxonCS-HE on every benchmark, with a median of 2× or more, and cold start 2× or more (10× with Sink B).
Since 1.0.0 (main at f691818), Xsl3 wins all 13 at 1 MB, 1.33× at the median, and starts 1.14× faster from source and
2.7× precompiled. Left: TEI, DocBook and the 100 MB size on Saxon, and the 2× and 10× targets.

3.1 **Licence check first** (S). Confirm what licence the SaxonCS edition used carries, and whether it
   allows benchmarking and publishing results. Saxonica's .NET product has had commercial editions; check the
   current terms, record the version, and get the owner's agreement before installing anything.
3.2 **Harness** (M). Add a comparison engine to `bench/Xsl3.Benchmarks`, behind a build flag so that the
   default build doesn't need Saxon. Measure compile, first transform, steady state, allocation and peak
   working set, separately (§19.5).
3.3 **Report** (S). Write a docs/performance.md section with the pinned Saxon version, and keep it current
   per release (§23 risk 6).

Depends on 1.3 (the benchmarks) and, for cold start, on 2.2.

### 4. Public API, settings and limits

**State.** The public API is still `XslCompiledTransform`, `XsltArgumentList`, `XsltSettings` and
`XsltException`, plus:
- `XslCompiledTransform.UseCompactTree`;
- `XsltSettings.EnableEvaluate` (P5).

The test harness and `tools/Xsl3.Dev` reach the rest through `InternalsVisibleTo`: `InitialTemplate`,
`InitialMode`, `Packages`, `StaticParameters`, `XmlQueryRuntime.ResultDocumentHandler`, the base output URI.
None of the §7.2 API exists: `XsltCompiler`, `XsltExecutable`, `Xslt30Transformer`, `XdmValue` and friends,
the destinations. The only public XDM type is `Xsl3.Xdm.QName`.

Some of the machinery exists internally, as thread-statics on `XmlQueryRuntime` that only the W3C runner sets:
- **Cancellation:** `XmlQueryRuntime.Cancellation`, checked at function entry and mapped to
  `Q{http://xsl3/err}cancelled`.
- **Secondary results:** `XmlQueryRuntime.ResultDocumentHandler`. Without a handler, `xsl:result-document`
  with an `href` raises XTDE1480 ("Secondary results are not enabled"), which is secure by default but can't
  be turned on publicly.
- **Base output URI:** `XmlQueryRuntime.BaseOutputUri`.
- **Recursion guard:** at every function entry, `XmlQueryRuntime.EnterFunction` calls
  `RuntimeHelpers.EnsureSufficientExecutionStack`, and `XmlILCommand.Execute` maps the exception to
  `Q{http://xsl3/err}recursion-limit`. It is a stack probe, not a depth limit.

4.1 **Design the 3.0 API** (M). Write `docs/plan/api.md`. Start from §7.2, but check it against what the
   engine does today:
   - one `XmlILCommand` per load;
   - thread-safety of `XslCompiledTransform` after `Load`;
   - how 2.0+ results are delivered: `XmlILCommand.Evaluate` already returns raw items.

   Decide what is in 1.0. At least:
   - initial template, mode, function, and match selection (including none, so XTDE0044 can be raised);
   - stylesheet and static parameters as XDM values;
   - a package library;
   - result-document and message handlers;
   - a base output URI;
   - raw result delivery;
   - `XdmNode.Load` building a compact tree.

4.2 **Implement it** (L), with unit tests and the W3C runner moved onto the public API where it can be.
   The runner exercising the public API is the best test of it.

4.3 **`AddParam` CLR mappings** (§7.1, S to M).
   - Today every stylesheet, 2.0+ included, gets upstream's conversion (`XsltConvert.InferXsltType`,
     `XmlQueryRuntime.ChangeTypeXsltResult`):
     - every number type becomes `xs:double`, so an `int` parameter isn't an `xs:integer`;
     - `DateTime` becomes a string;
     - `BigInteger`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan`, `Uri`, `byte[]`, dictionaries and
       general `IEnumerable` are rejected.
   - For 2.0+ stylesheets, map them as §7.1 says: `long`/`int`/`BigInteger` to `xs:integer`, `decimal`,
     `float`, `DateTime`/`DateTimeOffset` to `xs:dateTime`, `DateOnly`, `TimeOnly`, `TimeSpan` to
     `xs:dayTimeDuration`, `Uri`, `byte[]`, `IReadOnlyDictionary<,>` to maps, `IEnumerable` to sequences, and
     `XdmValue` as is.
   - 1.0 stylesheets keep stock's conversions exactly.
   - The W3C runner converts every parameter to double, boolean, string or nodes before `AddParam`; switch it
     to typed values once they work.

4.4 **Settings, secure by default** (§21.1, M). Only `EnableDocumentFunction`, `EnableScript` and (since P5)
   `EnableEvaluate` exist. Add:
   - `EnableResultDocument`. It is off by default, so check what the Stream and URI overloads do with
     `xsl:result-document` today, and the default handler writing only under `BaseOutputUri`.
   - `EnableEnvironmentVariables`. Today `fn:environment-variable` always returns the empty sequence and
     `available-environment-variables` returns nothing (`MiscFunctions.cs`), which is safe but can't be enabled.
   - `EnableExtensionFunctions`. Extension objects are always honoured today, as upstream.
   - `MaxRecursionDepth`, a real depth counter next to the existing stack probe (§21.2).
   - A public `CancellationToken`, over the internal one; then `Timeout` and `MaxOutputBytes`.
   - `UseDedicatedThread`, a large-stack thread (§21.2).

   Each needs a test and a docs/divergences.md entry when it changes stock behaviour (for 1.0, defaults
   must equal stock).
4.5 **Error model** (§16.7, M):
   - `XsltDynamicException` with the error QName, value and a stylesheet stack trace (template and
     function frames with locations);
   - static errors collected and all reported, each with module, line and column;
   - .NET exceptions from extension functions wrapped as `Q{http://xsl3/err}extension-error` and catchable;
   - `OperationCanceledException` and `OutOfMemoryException` never caught.

4.6 **Missing XSLT 3.0 pieces** (README "What's outstanding" and the unclaimed features above). Each is S
   to M:
   - `xsl:assert` (`enable_assertions`, behind an option);
   - initial functions;
   - the `backwards_compatibility` feature: 122 tests. The compatibility feature is required (§4.2), and
     SPEC §4.3 describes `XsltVersionMode.BackwardsCompatible`;
   - `inherit-namespaces="no"`;
   - unparsed entities of document copies made with `xsl:copy` and `xsl:copy-of` (implemented for compact trees in 1.3.6);
   - memoized functions (`new-each-time="no"`, `cache`);
   - the `xsl-stylesheet-processing-instruction` feature;
   - XML 1.1 input: .NET's `XmlReader` doesn't support it. *Decided (owner, 2026-10-22): unsupported for now
     (docs/divergences.md).*

4.7 **Diagnostics** (§21.3, M):
   - debug mode with PDBs (shared with 2.2);
   - an optional `ITraceListener` for template enter and exit, compiled in only when asked for;
   - an `fn:trace` handler: today `fn:trace` returns its value and drops the label;
   - `xsl:message` already reaches `XsltArgumentList.XsltMessageEncountered`, as upstream; the 3.0 API
     needs its own handler, with `terminate` and the error code;
   - an `xsl3 explain` CLI that dumps optimized QIL and dispatch tables. `tools/Xsl3.Dev qilopt` is the
     seed of it, and §21.3 also implies a packaged CLI.

**Touches.** `src/Xsl3/Xslt/*`, new public types, `src/Xsl3/Xsl/XmlILCommand.cs`, `XmlQueryRuntime.cs`, the
W3C runner, `tools/`. 4.6 touches the loader and `QilGenerator.V2.cs`; coordinate it with workstream 1.

**Done when.** The 1.0 API surface is decided in docs/plan/api.md and implemented. The W3C runner uses no
internal entry points the public API could serve. The settings and limits exist, with tests, and the README's
"API" outstanding line is empty.

### 5. Conformance long tail (Hardening, claimed features)

**State.** The 3.0 profile is at 99.0% and QT3 at 99.7% (2026-10-21), meeting the Hardening exit (§22) of ≥ 99% on
claimed features. `tests/Xsl3.W3C/baselines/xslt30-run.txt` and `qt3-run.txt` list every failing test; re-count them
after P5.

5.1 **xslt30-test.** Before P5, the failures by set were:

   | Failures | Sets |
   |---:|---|
   | 30 | regex-classes |
   | 20 | error |
   | 19 | copy |
   | 12 | mode |
   | 9 each | base-uri, id, package |
   | 7 each | accumulator, function, math, namespace, next-match, transform, try |
   | 6 each | analyze-string, context-item, higher-order-functions, param, stream-available |

   P5 cleared `output`, `result-document`, `character-map` and `disable-output-escaping`.

   Work set by set, highest count first. Give each fix a unit test when the cause is general. Two known
   decisions:
   - regex-classes follow .NET's Unicode version rather than the suite's. Either map the Unicode 9 classes,
     or document the divergence and exclude the tests with a reason.
   - `fn:transform` (7 failures) is unimplemented.
5.2 **QT3.** The 138 failures: `fn-random-number-generator` 41, `fn-function-lookup` 19, `fn-idref` 14, the
   JSON functions about 20 (`parse-json` 8, `json-to-xml` 6, `xml-to-json` 3, `json-doc` 3),
   `op-same-key` 6, `prod-NamedFunctionRef` 6, `fn-serialize` 5, and a few in sorting and maps.
5.3 **Known gaps** listed in the README:
   - `xsl:next-match` between alternatives of one union pattern;
   - dynamic errors in non-predicate patterns;
   - XTDE1480 where it can only be seen dynamically (P5 covered templates in temporary output state);
   - static variables declared in modules imported after their use;
   - `doc()`/`document()` refusing DTDs;
   - `xsl:evaluate` re-parses documents it is given, so their node identity differs (P5's known gap).
5.4 **Errors without a matching code.** About 1,500 expected-error tests pass with a different error code
   or an exception. The spec requires the right code; work towards it set by set. The runner reports the
   count, and could report the list.
5.5 **docs/divergences.md, "From the W3C specifications"**, still says no 2.0/3.0 features are implemented.
   Write the real list: every intentional difference, including implementation-defined choices
   (`xsl:use-package` picks the highest version, `on-multiple-match` recovery and the like, which
   `Profile.cs` encodes).

**Touches.** All over the compiler and runtime: the main source of conflicts with workstream 1. Split by
area, and rebase often.

**Done when.** The 3.0 profile, the 2.0 profile and QT3 are each ≥ 99% on claimed features, and
docs/divergences.md is complete.

### 6. Phase 6: schema-awareness (§18; 3–5 person-months)

**State.** In progress since 2026-10-21 (owner's choice; docs/plan/p6-schema.md). `XsltSettings.SchemaAware` turns it
on; off, nothing changes (`xsl:import-schema` is XTSE1650). With it, `XSL3_XSLT30_PROFILE=sa` measures the tests that
need `schema_aware`: 827 passed, 17 failed (98.0%), from 79 passed and 697 not run. Done: `xsl:import-schema`
(location, inline, by namespace, built-in xml and fn schemas, XSD 1.1 conditional inclusion); schema atomic, list and
union types in sequence types, casts and constructor functions; `schema-element()`, `schema-attribute()`,
`element(N, T)` and `attribute(N, T)` in expressions and patterns; type annotations in the compact tree from a
validating reader, typed values, schema-normalized values; validation of constructed nodes (`validation`, `type` on
the constructors, `xsl:copy-of`, `xsl:document`, `xsl:result-document`, `xsl:source-document`), default attributes,
XTTE1510/1540/1550/1555/0950; `validation="preserve"` on `xsl:copy-of`; temporary trees keep their children's
annotations; `xsl:mode typed` (XTTE3100, XTTE3110); `input-type-annotations="strip"`; `default-validation="preserve"`;
json-to-xml `validate`; `nilled()`, typed IDs and IDREFs (`id()`, `element-with-id()`, `idref()`); typed grouping,
comparison and `xsl:value-of`; `xsl:evaluate schema-aware`; schema locations as hints; `[xsl:]default-validation` on
any element; the is-id property kept when annotations are stripped; the runner asserts on the result tree the engine
builds. `XsltSettings.SchemaAware` stays off by default (owner's decision, 2026-10-21). Open: schemas per package (one
compiled set serves all the packages of a compilation; no test depends on it, so it is left for 1.x), and the
remaining 2 failures, validation-0201 and -0202, whose expected XHTML is Saxon's serialization (no attributes the
XHTML schema defaults, no indentation before inline elements). Union types of the same members are taken as
identical across packages (override-v-005, override-f-031).

6.1 **Plan** (S): `docs/plan/p6-schema.md`.
   - Decide XSD 1.1 (§18 options a/b/c; open question 3). XSD 1.0 only is conformant. *Decided (owner,
     2026-10-22): option c, XSD 1.0 only for 1.0; XSD 1.1 is a 1.x to-do (see "After 1.0").*
   - Decide the package split: §6.3 has `Xsl3.Schema` as a separate package, so non-schema-aware users pay
     nothing.
6.2 **`xsl:import-schema`** into an `XmlSchemaSet`. Schema types in sequence types and patterns:
   `schema-element()`, `schema-attribute()`, `element(*, T)`, `attribute(*, T)`, `match="element(*, T)"`.
6.3 **Validation** of input and output: `validation` and `type` on constructors, `xsl:result-document`,
   `xsl:copy-of`, `xsl:copy`, `xsl:document`. Use `XmlSchemaValidator` while building the tree, and add a
   `typeAnnotation` column to the compact tree (`src/Xsl3/Tree`; §14.1 reserves it).
6.4 **Typed values** from annotations, including list and union types. The atomic type system
   (`src/Xsl3/Xdm`) already has every built-in type. The `built_in_derived_types` feature (10 tests) fits
   here.
6.5 **Zero cost without `xsl:import-schema`** (§18): check with the benchmarks that non-schema-aware
   stylesheets don't slow down.

**Done when.** The schema-aware test sets are ≥ 95% with XSD 1.0, and the feature is claimed in `Profile.cs`.

### 7. Phase 7: streaming (§17; 6–12 person-months)

**Current status** is recorded in the [streaming handoff](p7-handoff.md).
The [completion plan](p7-completion.md#requirements-and-evidence) retains the original gates.
P7A shipped in 1.1.0; [P7B is complete](p7b-analysis-closeout.md#p7b-completion) with reviewed
S1 1,000/0/0 and reviewed S2 155/0/0. Original raw profiles remain retained separately.
The following progress entries are historical and do not claim streaming support.

**State.** Started (2026-10-22): S1 adds internal U-types, expression analysis and separate
`strm` and `sandp` runner profiles. The analysis profile runs all 919 cases, including sets commented out of the
suite catalogue: 790 pass, 129 fail (documented in [the plan](p7-streaming.md#s1-first-increment)). This is not
the S1 exit or a streaming claim. The remaining expression rules are implemented (see the plan's
[S1 progress](p7-streaming.md#s1-expression-rules)). S2 has started with retained source declarations, an internal
construct/category analyser and XTSE3155. Compiler enforcement, strict/fallback settings and QIL verdict annotations
are now connected (see [S2 progress](p7-streaming.md#s2-compiler-enforcement)). The unstreamed development profile
is 2,689 passed, 22 failed and one not run; S2's exact error-code gate remains open.
`xsl:source-document`, `xsl:merge`, accumulators and `xsl:fork` work unstreamed;
`streamable="yes"` is checked during compilation. Normal execution still builds trees; S3 now includes a
shared-reader navigator, compact subtree grounding and forward source-document entry behind a development switch.
S4 adds reader/stream/URI initial-mode entry points and separate grounded global context. S5 has started with
inline `xsl:iterate`, streamed accumulator observers, forward adjacent/starting/ending groups and k-way merge; direct `head`, `tail` and `subsequence` calls also keep forward inputs as iterators.
Explicit subtree grounding retains replay data for overlapping scans and copied accumulator provenance
(see [runtime progress and limits](p7-streaming.md#s5-streamed-merge)). S6 now has a bounded event tee and
threaded prong lifecycle coordinator, with independent streamed XML views that preserve source identity and
schema metadata, source accumulator values and explicit copied-node provenance. Rules run once on the source;
post-descent lookups advance the requesting view through the tee. Shared global bindings now coordinate once-only
evaluation, failure publication, dependency cycles and cancellation between runtime instances. A shared document
pool now preserves document IDs, coordinates loads and URI claims, and shares copied accumulator provenance;
hosted `xsl:evaluate` uses that pool. Processor-created XML readers now track actual external DTD/entity reads
without changing the configured resolver policy. Prong runtimes now isolate execution state and propagate the
calling scope. Key builds now share publication, failure and cross-cache dependency tracking; stylesheet lowering,
output coordination and remaining function ownership work remain open. Grounded accumulator values now share
phases, failures, applicability and dependency tracking. Captured same-family bindings can now be projected onto
local source views; caller-side preparation also preserves retained attribute/namespace headers without source
frames. The compiler now emits isolated fork prongs with caller-thread first-output relay and ordered buffered
output. Fork group-by/sorted populations and captured forward groups now have explicit identity-preserving
buffers. Principal result documents now relay to the invoking thread, including serialization settings and raw
output buffering. Direct absorbing functions now support iterator-backed many-valued node parameters and
recursive calls. The result-tree audit corrects namespace origins and XSLT map error codes; strict fork coverage
is now 54/55, with the remaining fixture conflicting with the published sorted-fork exception. Shared forward
union/descendant paths, incremental EBV, iterator removal, cardinality assertions, ordered mixed paths and
exact position windows, streamed trace, parallel map entries, native node sets, positional header predicates,
forward XML-to-JSON conversion and deep equality now improve the strict selection to 2,046/45/1. The latest
increment fixes all five remaining deep-equal failures with no new failure IDs; that set is 35/35. Header
comparisons preserve the owning element, and proven crawling element selections use grounded descendant projection.
MapExpr coverage is 15/15. Insertion and trace coverage are 52/52 and 22/22. Trace diagnostics retain node
identity and run callbacks on the invoking thread. The known peer-union expected-error mismatch remains
visible. Remaining function paths and ownership work remain open. See
[runtime progress](p7-streaming.md#s4-forward-deep-equality-and-grounded-descendant-projection). The linked plan details execution and packaging
alternatives; the owner approved all six recommended decisions on 2026-10-22 (recorded in SPEC §17 and §6.3).

The complete strict development audit is now 2,661/50/1 (98.2%), with seven unmatched expected-error codes;
no accepted strict baseline was added. Incremental type checks and node/item function return conversions repair
six further cases, with no new failure IDs. Treat-as and try sets are 36/36 and 47/47; intersection and union
remain 64/64 and 73/74. Remaining analysis/runtime/error paths are incomplete. See
[type-check evidence](p7-streaming.md#s4-incremental-sequence-type-checks-and-node-return-contracts).
A repository-owned NativeAOT probe uses both public API paths and
now passes a complete local **33-child 2 GiB/200 MiB** matrix, including ancestor-set and incremental type-check
workloads, with source-frame and grounded-document ownership verified. The exact push/nightly budget jobs are configured, but no remote run is claimed. The
200 MiB/20 MiB push gate still fails. Analysis, remaining runtime/conformance paths, throughput/latency and the
streaming feature claim remain incomplete; the local memory result does not complete P7. See
[current evidence](p7-streaming.md#s7-copy-owned-streamed-provenance-and-complete-native-memory-matrix).

The S7 process benchmark set is now implemented in the existing benchmark project, with eleven shared
fixtures and checked-in corpus files. Its paired controller measures all seven canonical workloads at
decimal 1 MB, 100 MB and 1 GB, retaining first output, throughput, full-lifetime RSS and failed trials.
The exact 100 MB throughput target is enforced separately from descriptive Winner labels. CI covers both
controllers; a nightly benchmark job retains its report on failure. The implementation of this tooling does
not establish its throughput/latency exit or a remote CI pass. See [method](../streaming-benchmark.md) and
[latest S7 evidence](p7-streaming.md#s7-paired-process-benchmark-and-exact-push-rss-investigation).

Node-only streamed copy content now keeps its QIL node result, fixing complete containing-row buffering;
namespace scopes now reuse immutable frame-owned data. New emission, identity, retention and fork checks
pass, with Debug/Release units at 2,820/2,746. Main strict failure IDs remain 2,661/50/1; a broader exact
schema-aware comparison also retains nine pre-existing strict failures. A fresh native 33-child nightly
matrix passes and the exact push matrix still has eleven failures. See
[copy-content evidence](../streaming-copy-content-2026-10-24.md) and
[implementation](p7-streaming.md#s4-streamed-node-only-content-and-frame-owned-namespace-scopes).

Incremental selected-copy cardinality and original-focus result inference now repair ten more cases:
main strict is **2,664/47/1**, and full schema-aware strict is **842/2/2**, with no new failure IDs.
Debug/Release units pass **2,842/2,768**. The expanded twelve-workload NativeAOT nightly matrix passes
all **36 children**; the exact push matrix retains twelve measured failures. Selected-copy output starts
after 8,192 bytes even for the complete 2 GiB input. Remaining S1/runtime/error-code, throughput/latency,
push RSS and feature-claim requirements remain open. See
[selected-copy evidence](../streaming-copy-select-2026-10-24.md) and
[implementation](p7-streaming.md#s4-incremental-selected-copy-cardinality-and-original-focus-result-inference). The final 144-trial
process matrix has 72 valid streams, 57 valid tree trials and 15 tree OOM failures; the throughput target
remains incomplete. The final three-pair ordinary gate passes at geometric mean 1.027029 and maximum
allocation ratio 1.043896, with individual regressions retained for attribution. All source/artifact hashes
match. These results leave the full P7 goal active.

Forward conditional/complex-content construction now improves main strict to **2,668/43/1**, with no new
failure IDs and seven unmatched expected codes. Full Debug/Release units pass **2,886/2,808**. Fresh
saved NativeAOT conditional, ordering and compatibility cases pass. The probe has thirteen workloads.
The full P7 goal remains active; see [conditional-content evidence](../streaming-conditional-content-2026-10-24.md)
and [implementation](p7-streaming.md#s4-forward-conditional-sequences-and-complex-content). The corrected
thirteen-workload NativeAOT nightly matrix passes 39 children at exact 2 GiB / 200 MiB, while the complete
200 MiB / 20 MiB push matrix retains thirteen measured failures. The complete isolated 162-trial process matrix
retains 81 valid streams, 63 valid tree trials and 18 tree OOM failures; the throughput target remains
incomplete. The final three-pair ordinary gate passes at timing geometric mean **0.990893** and maximum
allocation ratio **1.044597**. Regex 1 KiB remains an individual observed regression (**1.127660**), and
all preceding attribution work remains open. All frozen source/artifact hashes match; full P7 remains
active.

Node-valued forward predicates now preserve a single descendant scan instead of creating an artificial
position demand. This repairs both remaining conditional temporary-document cases: main strict is
**2,670/41/1**, with seven unmatched expected codes and no new failure IDs. Debug/Release units pass
**2,913/2,832**. Prepared compiled pull calls reduce measured allocation for 10,000 calls of the same
identity body from **2,560,000 to 880,000 bytes**; native callbacks retain fresh mutable arguments.
Fresh saved NativeAOT predicate/document and retained compatibility probes pass. See
[node-predicate evidence](../streaming-node-predicates-2026-10-24.md) and
[implementation](p7-streaming.md#s4-node-valued-predicate-analysis-and-prepared-compiled-pull-calls).
The full P7 goal and its remaining strict, S1/runtime/error-code, exact push memory, throughput/latency,
remote CI and feature-claim requirements remain active. The current-source exact nightly matrix passes
39 children; the exact push matrix retains thirteen RSS failures. The isolated 100 MB process matrix
completes 54 trials with 27 valid streams, 24 valid tree trials and three tree merge OOM failures.
The throughput target remains incomplete; the preceding full three-size matrix belongs to its earlier source.
The final ordinary three-pair gate passes at timing geometric mean **0.982051** and maximum allocation
ratio **1.044672**. Dispatch compilation remains an individual observed regression (**1.098698**) requiring
attribution. No aggregate pass closes earlier outliers or any remaining P7 requirement.

Declaration-scoped atomic template argument handling now repairs si-call-template-002: main strict is
**2,671/40/1**, with seven unmatched expected codes and no new failure IDs. Full Debug/Release units
pass **2,956/2,868**. Debug focus, node-hook and dispatcher ABI faults are repaired, and deferred parameter
type errors retain their declaration namespace. Six fresh saved NativeAOT fixtures and all retained
compatibility probes pass. The fourteen-workload final native nightly matrix passes 42 children; the
complete exact push matrix retains fourteen RSS failures. See
[template-parameter evidence](../streaming-template-parameters-2026-10-24.md) and
[implementation](p7-streaming.md#s4-declaration-scoped-atomic-template-arguments-and-debug-focus).
The scoped arithmetic diagnostic is repaired by [atomic operand preparation and shared XPath focus analysis](../streaming-arithmetic-focus-2026-10-24.md).
Isolation retained the existing conservative template-focus policy. The full P7 runtime/S1/error-code,
exact push RSS, throughput/latency, remote CI and feature-claim work stays active.
The final 60-trial 100 MB matrix has 30 valid streams, 27 valid trees and three tree merge OOM failures;
the canonical target remains incomplete. The final ordinary three-pair gate passes at geometric mean
**0.998329** and maximum allocation ratio **1.045944**. Sorting compilation (**1.063126**) and 1 KiB regex
(**1.191489**) remain observed regressions requiring attribution; earlier outliers remain open.


The arithmetic/focus increment adds 55 net10 / 53 net8 regression cases: complete Debug/Release units
pass **3,011/2,921**. Eight conformance profiles have no new failure IDs; main strict remains
**2,671/40/1** and posture/sweep **790/129/0**. Twelve new normal/debug saved NativeAOT fixtures and all
retained compatibility probes pass without trim/AOT warnings. Atomic operand lifetimes, local XPath
focus, numeric-reference capture, scanning predicates and compatibility-mode first-item/empty rules
are covered. The conservative template-focus policy is retained after isolating the arithmetic cause.
The exact corrected native nightly matrix passes 42 children; the complete exact 20 MiB push matrix
retains fourteen RSS failures. All 547 current/frozen native-source hashes match. One ordinary
three-pair gate exits 0 at geometric mean **0.994790425361** and maximum allocation ratio
**1.046024392076**. The 1 KiB regex outlier remains **1.170212765957**; earlier outliers remain open.
See [current evidence](../streaming-arithmetic-focus-2026-10-24.md). Full P7 remains active.

Generic absorbing-function parameters now retain mixed XDM items and live node continuations across
`item()*` and omitted-type calls. Forwarded grounded/fork arguments, singleton child ordering and pull
annotations are preserved. Debug end-tag markers stay outside fork prongs; output-worker closures keep
their explicit return ABI so debug conversion cannot capture and discard their writes. Full Debug and
Release units pass **3,040/2,948**, with ten new normal/debug saved NativeAOT fixtures and retained
compatibility probes passing. Eight full profiles have no new failure IDs; main strict improves to
**2,672/39/1** with seven unmatched expected codes, fixing `su-absorbing-301`. See [item-parameter evidence](../streaming-item-parameters-2026-10-24.md).
The full Phase 7 analysis, runtime, memory, throughput/latency and feature-claim work remains active.


The item-parameter final source completes both fifteen-workload native matrices: **45 nightly children
pass** at exact 2 GiB input / 200 MiB RSS; the complete **45-child** exact 200 MiB / 20 MiB push matrix
retains **fifteen RSS failures**. All 548 current/frozen source/controller/fixture hashes match.
Normal ICU and full-lifetime counters remain. See [native evidence](../streaming-item-parameters-2026-10-24.md#final-source-exact-native-memory-matrices).


The item-parameter ordinary three-pair gate exits 0 at timing geometric mean **0.994644134262**
and maximum allocation ratio **1.046490195587**. Individual timing outliers
remain recorded in [the evidence](../streaming-item-parameters-2026-10-24.md#ordinary-performance-gate);
this does not close the remaining streaming throughput/latency or exact push RSS requirements.

Overlapping descendant value replay fixes eight strict cases, improving main strict to **2,680/31/1**
with seven unmatched expected codes. Eight full profiles have no new failure IDs. Full Debug/Release
units pass **3,060/2,966**; four new normal/debug saved NativeAOT styles and retained probes pass.
Value-only capture spills matching headers and character ranges, retains final schema information,
and reuses owner-private delete-on-close files across windows. All 400 core/configuration hashes match.
The shared probe now has sixteen workloads and thirty-two saved entry points. See
[value-replay evidence and limitations](../streaming-value-replay-2026-10-25.md). The full P7 goal,
including scalar/string memory, deferred consumers and the remaining gates, remains active.


The value-replay source completes both sixteen-workload native matrices: **48 nightly children pass**
at exact 2 GiB input / 200 MiB RSS; the complete **48-child** exact 200 MiB / 20 MiB push matrix
retains **sixteen RSS failures**. All 553 current/frozen source/controller/fixture hashes match.
Normal ICU and full-lifetime counters remain. See [native evidence](../streaming-value-replay-2026-10-25.md#final-source-exact-native-memory-matrices).


The corrected value-replay ordinary gate exits 0 after one isolated three-pair run: timing geometric
mean **1.029701487659**, maximum allocation ratio **1.046810748541**.
Individual outliers and raw rounds remain in [the evidence](../streaming-value-replay-2026-10-25.md#ordinary-performance-gate).
The following process matrix was intentionally stopped after 48 completed trials to fix a verified
quadratic tree intersection. Its partial results remain separate. See the
[node-set/mode follow-up](../streaming-set-merge-mode-2026-10-25.md) for the replacement comparison.
Full P7 remains active.


The node-set/mode follow-up replaces the grounded intersection/difference nested scan with a linear
merge after ordering, and fixes per-attribute mode precedence and effective typed-mode inheritance.
Main strict improves to **2,681/30/1**, with seven unmatched expected codes. Full Debug/Release units
pass **3,087/2,993**; retained saved NativeAOT probes pass. An independent restricted final-Recommendation
check verifies all **2,723 S1 discrepancies** in the prior exhaustive inventory. The raw S1 profile
remains **790/129/0**, including eight empty catalogue inputs. See
[the audit and validation](../streaming-set-merge-mode-2026-10-25.md). The full P7 goal and its remaining
memory, throughput/latency, execution and feature-claim requirements stay active.

The node-set/mode ordinary three-pair gate exits **0** at timing geometric mean **0.990166466732**
and maximum allocation ratio **1.046810748541**. Its complete **96-trial** 100 MB matrix has 48 valid
streams, 45 valid trees and three tree-merge OOMs under equal 4 GiB heap guards. The repaired tree
intersection completes all rounds at median **1,809.021667 ms**. Identity, fork and source-document
streaming remain slower; merge has no valid tree comparison, and overlap-values remains substantially
slower. See [all ratios and limits](../streaming-set-merge-mode-2026-10-25.md). Exact push RSS and full
throughput/latency requirements remain open.

The bounded-value/merge follow-up removes retained action results from newly compiled tree merges
while preserving group size/focus and old saved entry points. The fresh **96-trial** 100 MB matrix has
**zero failures**, including all tree-merge rounds that previously exhausted the 4 GiB heap guard.
Small value windows share a bounded 64 KiB serialized cache; larger captures retain private disk spill.
Package mode visibility inheritance and the on-multiple-match enumeration are fixed. Full Debug/Release
units pass **3,108/3,012**; four new saved NativeAOT styles, old materialized-merge and retained version-2
consumers pass. Eight full conformance profiles are unchanged: main strict **2,681/30/1**, seven unmatched
expected codes. All 402 core and 566 Linux source/controller/probe/test hashes match.

The exact **48-child nightly matrix passes** at 2 GiB input / 200 MiB absolute RSS. The complete exact
200 MiB / 20 MiB push matrix retains **sixteen RSS failures**. The isolated ordinary three-pair gate
passes at timing geometric mean **0.996520976223**, maximum allocation ratio **1.047265587827**.
Canonical throughput is fully evaluated and **fails**: identity, fork and source-document streaming
remain slower than tree. The current overlap-values stream/tree ratio is **2.375079889881**. Full P7
remains active; see [current evidence and limitations](../streaming-bounded-values-merge-2026-10-25.md).


### Relative value paths and deferred built-in signatures

The next follow-up adds value-only lowering for relative and compound descendant populations and fixes
non-atomized replay header names. Strict streaming improves to **2,683/28/1**, with seven unmatched
expected codes; `streamable-037` and `streamable-039` now pass. Other full profiles are unchanged.
Debug/Release units pass **3,125/3,029**; normal/debug saved NativeAOT memory/spill cases and retained
old consumers pass. Function metadata keeps computed IDs/arities/fingerprint while unused type
signatures initialize lazily. The measured registry startup allocation improvement does not establish
a pass for the absolute RSS gate. Full P7 remains active; see
[the implementation and evidence](../streaming-relative-values-signatures-2026-10-25.md).


The matching current native nightly matrix passes **48 children / zero failures** at exact 2 GiB input
and 200 MiB absolute RSS. The requested 200 MiB / 20 MiB push matrix retains **16 failures**: twelve full
input/output validations and four startup/warmup exits. The ordinary three-pair gate passes at timing
geometric mean **1.004693365582**, maximum allocation ratio **1.037238560580**. All **96** paired 100 MB
process trials validate under equal 4 GiB guards; canonical throughput still fails on identity, fork
and source-document. These requirements and the full Phase 7 goal remain open. See the
[current complete evidence](../streaming-relative-values-signatures-2026-10-25.md).


### Mixed node paths and incremental simple content

The comma/content follow-up shares ordered child-path merging between comma sequences and insertions,
and emits streamed simple content directly into one text constructor. It preserves captured/empty
text nodes, identity, rollback, canonical boundaries and raw escaping, and fixes debug choose source
locations. Strict streaming improves to **2,687/24/1**, with seven unmatched expected codes. Other full
profiles are unchanged. Debug/Release units pass **3,172/3,073**; new and retained saved NativeAOT
consumers pass. Normal/debug focused generated-input probes pass at exact 200 MiB and 2 GiB input,
with first output after 356,352 bytes and full-lifetime RSS around 25–28 MB. Full P7 remains active;
see [the implementation and evidence](../streaming-comma-content-2026-10-25.md).


The final comma/content native nightly matrix passes **48 children / zero failures** at exact 2 GiB
input / 200 MiB absolute RSS. The requested 200 MiB / 20 MiB push matrix retains **16 failures** (twelve
full-input validations and four startup/warmup exits). The ordinary three-pair gate passes at timing
geometric mean **1.024354047451**, maximum allocation ratio **1.037242922079**. All **96** paired 100 MB
trials validate; the canonical throughput target still fails on identity, fork and source-document.
The same-host 1 MB / 1 GB sweep has completed: **84 trials, 72 valid, 12 failed**. All streamed trials
pass; three tree trials each for adjacent, accumulator, merge and fork at 1 GB exhaust the unchanged
4 GiB heap guard. All three planned sizes have been attempted, with those four large-input comparisons
unavailable. Full P7 remains active. See
[current evidence](../streaming-comma-content-2026-10-25.md).


### Recursive transmitting functions

Resumable function implementations now deliver recursive shallow-descent node results before the
reader advances. Self/mutual recursion, live inspection/transmission, cardinality/name errors, both
APIs, debug and saved compilation are covered. Body cloning also retains incremental text-writing
annotations. Strict streaming improves to **2,689/22/1**, fixing `su-shallow-descent-002` and `-004`,
with seven unmatched expected codes and no new failure IDs across eight profiles. Debug/Release
units pass **3,192/3,091**, all compatibility checks pass, and the frozen saved NativeAOT consumer
passes with no publish warnings. Focused normal/debug 200 MiB and 2 GiB NativeAOT runs validate exact
input and output digests, early output and lifetime RSS near 30 MB under a 200 MiB guard; the 20 MiB
push requirement remains unmet. Tracing/depth-limited/memoized and narrow-return call paths, general
continuations and the remaining P7 gates remain open. See [the implementation and evidence](../streaming-recursive-functions-2026-10-25.md).


### Document fragments and stable resource identity

Shorthand-ID fragments now work in `fn:doc`, source-document and initial URI views. Streaming scans
the prefix and exposes the selected subtree, preserving namespaces, XML Base and provider-known
ID/IDREF facts, including already-positioned borrowed readers. `document()` selects original nodes from
the stable complete resource, so different fragments retain a common root. Cache/loading keys
distinguish selected views; I/O conflict tracking
uses the physical resource URI. Only three verified passing baseline entries are removed. Debug/Release
units pass **3,237/3,134**, all compatibility checks pass, and fourteen new saved normal/debug NativeAOT
cases plus the retained consumers pass without publish warnings. Strict streaming improves to
**2,690/21/1** with no new failure IDs across eight profiles. Full P7 remains active. See
[implementation and evidence](../streaming-document-fragments-2026-10-25.md).

The final isolated ordinary three-pair gate passes: time geometric mean **0.990513413537**, maximum
allocation ratio **1.037238717165**. Focused normal/debug native fragment probes validate exact 200 MiB
and 2 GiB inputs, independent output digests, early output and owned-source closure, with lifetime
RSS **24,576,000–27,377,664 bytes** under the 200 MiB guard. These do not satisfy the separate 20 MiB
push RSS requirement or canonical throughput target. Current source hashes and artifacts match;
full P7 remains active. See [fragment evidence](../streaming-document-fragments-2026-10-25.md).

### Navigator ID provenance

The fragment loader now preserves element-local ID/IDREF facts and provider-confirmed ID lookups
separately. Equal attribute values no longer turn ordinary attributes into ID declarations, and copied
views retain their real lookups. Twelve additional public API cases cover DTD/XML IDs, repeated copies,
and locally different schema types, including annotation stripping. Debug/Release units pass
**3,249/3,146**; eight new normal/debug saved styles pass twelve native checks, with retained consumers
and no publish warnings. All eight execution profiles were freshly run, with no new failure IDs;
strict remains **2,690/21/1**. Explicit 2.0 auditing supersedes a previously copied stale report at
**4,590/8/10**; posture/sweep remains **790/129/0**. This does not attribute the 2.0 changes to this fix.
The ordinary three-pair gate passes at time geometric mean **0.977000839111**, maximum allocation ratio
**1.037247283614**. Focused 200 MiB / 2 GiB native runs pass with lifetime RSS **24,805,376–27,475,968 bytes** under the
200 MiB guard. The separate 20 MiB push RSS, throughput, semantic and complete P7 gates remain open.
See [implementation and evidence](../streaming-id-provenance-2026-10-25.md).

### Deferred header storage foundation

Source-owned header/membership scratch storage now shares the existing replay cache and private-file
machinery. Offset links retain source identity and intrinsic metadata without retaining closed nodes;
incomplete child metadata is guarded rather than reported empty. Schema-info objects are snapshotted.
Seven new tests cover the primitive, and a native **100,000**-closed-header probe plus an incomplete
owner verifies metadata, membership, cache bounds and cleanup. Full Debug/Release units pass
**3,256/3,153**, retained saved consumers and all compatibility checks pass, and eight freshly run
execution profiles have no new failure IDs. Strict remains **2,690/21/1**. The final ordinary gate
passes at time geometric mean **1.005276705514**, maximum allocation ratio **1.037242922079**; retained focused
200 MiB / 2 GiB native runs pass under the 200 MiB guard.

At this historical storage checkpoint the compiler was not connected to the store.
The subsequent deferred climbing checkpoint below connects it and repairs those five failures.
Deferred observer/accumulator snapshots still need serialization and are explicitly rejected by the
primitive until supported. These are remaining requirements, together with the other semantic,
analysis, exact push RSS, throughput and full P7 gates. See [the implementation and evidence](../streaming-deferred-headers-2026-10-25.md).

The [optional-focus checkpoint](../streaming-optional-focus-2026-10-26.md) preserves absent focus during reference creation and applies the prescribed intrinsic errors when invoked. Its corrected ordinary allocation gate and four exact native size/debug cases pass; the preserved mixed-result try failure and full P7 acceptance requirements remain open.

The [XML-to-JSON continuation checkpoint](../streaming-json-header-continuation-2026-10-26.md) also repairs eligible filtered descendant/child conversion paths, preserves predicate/cardinality errors, and passes final native/performance verification without closing the remaining full P7 gates.

7.1 **Plan** (M): `docs/plan/p7-streaming.md`. Written 2026-10-22, with an unstreamed baseline (2,544 of 2,711
   streaming tests pass); all six design decisions were approved by the owner on 2026-10-22.
7.2 **Streamability analysis**, exactly as XSLT 3.0 §19 defines it: posture, sweep, the general rules and
   the rules for every construct. Run it on the XSL and XPath ASTs, attach the results to QIL, and raise
   XTSE3430 for non-streamable constructs in streamable contexts.
7.3 **Execution**:
   - a pull navigator over `XmlReader`, with bounded push fan-out for fork prongs;
   - grounded subtrees (`copy-of()`, `snapshot()`) built into small compact trees;
   - streamable modes, `xsl:source-document streamable="yes"`, streamable `xsl:merge`, streamed
     accumulators, `xsl:fork` with consuming branches (fan-out), and streamable functions and
     `xsl:iterate` over streamed input.
7.4 **Constant-memory test** in CI: a 2 GB generated document under a 200 MB limit.
7.5 **Packaging**: streaming stays in the core `Xsl3` assembly (owner's approved decision 2, 2026-10-22;
   SPEC §6.3 and the P7 plan).

**Done when.** The streaming test sets are ≥ 90%, the constant-memory test passes, and the feature is claimed.

### 8. Test and project infrastructure

8.1 **Fuzzing** (§20, M): SharpFuzz on the XPath 3.1 parser, the stylesheet loader and the JSON parser.
   Inputs must never crash the process. Run it in CI on a schedule.
8.2 **Property tests** (§20, M): atomic type round trips, the cast tables, comparison laws, map and array
   persistence, collation consistency. There are ad-hoc randomized tests (`DecimalFormatterTests`), but no
   property-testing framework (FsCheck or CsCheck).
8.3 **Differential testing against Saxon** (§20, M, after 3.1's licence check): generated XPath 3.1
   expressions and real stylesheets. Triage differences against the spec; Saxon isn't the oracle.
8.4 **The flaky memory test**: `CompactTreeTests.TakesLessMemoryThanXPathDocument` uses
   `GC.GetTotalMemory` and fails under parallel test runs. Isolate it (a collection with parallelization
   off, or measure allocated bytes for the current thread).
8.5 **docs/conformance.md generated by CI** (§20), with per-feature and per-set counts. Today it is updated
   by hand from the reports in `tests/Xsl3.W3C/bin/.../w3c-reports`.
   - CI (`ci.yml`) already runs the W3C suites against the baselines on Ubuntu, and the unit, upstream and
     differential tests on Ubuntu and Windows.
   - It has no benchmark or allocation step (1.7).
8.6 **CI flakes**: the differential test `XsltApiV2/XsltSettings14.xsl` loads `http://IDontExist/...`, and
   its DNS failure message differs between stock and Xsl3 on Linux runners (seen once on 2026-10-20).
   Normalise the message or allowlist it.
8.7 **Upstream sync**: `.github/workflows/upstream-sync.yml` diffs upstream against the fork point
   (docs/internals.md). Check that it still runs and opens issues, and port anything it finds.

### 9. Release 1.0

The §22 release plan puts 1.0 after P4 (a basic 3.0 processor, fast), with schema-awareness and streaming
in 1.x minor releases.

9.1 **Decide what 1.0 means** with the owner. Decided (owner, 2026-10-22), with SPEC §25 updated:
   - 4: .NET 8 and .NET 10, as now; `CompileToAssembly` (Sink B) stays .NET 10-only;
   - 5: no parallelism in 1.0;
   - 6: MIT, as upstream, with no further contribution terms;
   - streaming (P7) after 1.0, in a 1.x release; no SaxonCS comparison for 1.0 (the W3C suites stay the oracle);
   - the error-code long tail stops at 32 (5.4);
   - no interpreter (Sink C) in 1.0: `xsl:evaluate`, `fn:transform` and loading from source keep raising a clear
     error under NativeAOT; the interpreter is a 1.x to-do;
   - the 3.0 API stays in the `Xsl3` namespace, and `OptimisationLevel` and `CodeGenBackend` (SPEC §7.2) are left
     out of 1.0;
   - XSD 1.0 only (§18 option c); XSD 1.1 is a 1.x to-do;
   - XML 1.1 input is unsupported for now.
9.2 **API freeze**: run a public API analyzer (`Microsoft.CodeAnalysis.PublicApiAnalyzers`) from the first
   release candidate. Done for 1.0.0-rc.1 (owner's decision to cut it, 2026-10-21): `src/Xsl3/PublicAPI.Shipped.txt`
   records 955 members, and `PublicAPI/net10.0` the .NET 10-only `CompileToAssembly`.
9.3 **Docs for users**: a getting-started page for the 3.0 API, migration notes from `System.Xml.Xsl`, the
   divergences list, and the security defaults.
9.4 **Release mechanics.** A version tag on main triggers the release workflow. The owner approves the
   protected `nuget` deployment. Once the public NuGet payloads match the tagged build, the workflow creates
   or completes the GitHub draft, verifies its assets and checksums, and publishes it. Stable releases are
   eligible for **Latest**. Put release notes in `docs/releases/<version>.md`. The workflow allows up to
   60 minutes across all three NuGet packages and three minutes for each GitHub visibility check.
   After five minutes, polling slows to once per minute. The GitHub job has a 90-minute limit. If GitHub
   publication or verification fails after NuGet succeeds, rerun the failed GitHub job using the same tag
   and build artifact. Only the owner approves deployments. [Release workflow](../../.github/workflows/release.yml)

   Every opened PR requires an independent, high-reasoning code review. Fix every actionable finding and
   obtain a fresh independent review after changes. Before merging or releasing, verify that independent
   review and green CI both apply to the exact final PR head. Author self-review and CI alone cannot
   satisfy the independent review requirement.



## Suggested order and parallel tracks

These tracks touch mostly separate files, so they can run in parallel sessions:

| Track | Workstreams | Main files | Conflicts with |
|---|---|---|---|
| A: speed | 1 | XPath31Compiler, QilGenerator.V2, XsltLibrary, IlGen | C |
| B: build and AOT | 2.1–2.3, then 3 | XmlILModule, XmlIlGenerator, ConstantPool, StaticData, new `src/Xsl3.Build` | A (IL generator only) |
| C: conformance | 5, 4.6 | across the compiler and runtime | A |
| D: API and settings | 4.1–4.5, 4.7 | `src/Xsl3/Xslt`, new public types, XmlILCommand, runner | B (XslCompiledTransform.Load) |
| E: infrastructure | 8 | tests, eng, .github | none |
| F: schema (P6) | 6 | new `Xsl3.Schema`, Tree, Xdm, loader | C |
| G: streaming (P7) | 7 | streaming in the core assembly, a new AST analysis and runtime | C, F |

A sensible sequence:
1. A and B in parallel, with E alongside.
2. Then D and C.
3. Then 1.0.
4. Then F, then G (G is the largest single piece, and builds on everything else).

## Decisions the owner needs to make

1. Whether 1.0 needs Sink C (an interpreter), or ships with `xsl:evaluate` unavailable under NativeAOT. *Decided
   (owner, 2026-10-22): 1.0 ships without it; a 1.x to-do.*
2. Which SaxonCS edition to compare against, given its licence (3.1). *Deferred (owner, 2026-10-22): no SaxonCS work for 1.0.
   Decided after 1.0 (owner, 2026-10-22): SaxonCS-HE 13.1.0, MPL-2.0, as an optional benchmark-only reference.*
3. The shape of the public 3.0 API (4.1): follow §7.2 as written, or a smaller first version. *Decided (owner,
   2026-10-22): the `Xsl3` namespace, as shipped in the release candidates; no backend settings in 1.0.*
4. XSD 1.1 (6.1): options a, b or c. *Decided (owner, 2026-10-22): c, XSD 1.0 only; XSD 1.1 a 1.x to-do.*
5. XML 1.1 input: declare it unsupported? *Decided (owner, 2026-10-22): unsupported for now.*
6. §25 questions 4–6: framework floor, parallelism in 1.0, licence and contribution terms. *Decided (owner, 2026-10-22): .NET 8 and .NET 10, no parallelism in 1.0, MIT (9.1).*

## After 1.0 (1.x to-do)

Owner's decisions of 2026-10-22 leave these for 1.x releases:

- [ ] **Sink C: QIL interpreter** (2.4). `xsl:evaluate`, `fn:transform` and stylesheets loaded from source under
  NativeAOT, then `CodeGenBackend` (`Auto | Jit | Interpreter`) and `OptimisationLevel` in `XsltCompilerOptions`
  (SPEC §7.2). Must pass the same W3C suites.
- [ ] **XSD 1.1** (6.1, SPEC §18). Choose between option a (the 1.1 additions on System.Xml's 1.0 validator) and
  option b (an external validator); 8 `XSD_1.1` tests are unclaimed until then.
- [ ] **Streaming** (P7, section 7).
- [ ] **Parallelism** (`xsl3:threads`, SPEC §25 question 5).
- [ ] **Schemas per package** (section 6).

## Review and progress (2026-10-21)

### Corrections to this brief

- **Upstream tests.** The suite has 1661 tests. The gate filter `category!=failing` runs 1654, and all of them pass.
  The 7 left out are platform-specific or `ActiveIssue` tests; unfiltered, 1657 pass and the 4 that fail are among
  those 7. The table at the top means 1654 / 1654.
- **Differential tests** take about a minute per framework on the development machine, not 20 minutes.
- **`regex-classes`.** The set declares `unicode-version 6.0`, and the runner used to claim every unknown dependency.
  Xsl3's regular expressions use .NET's Unicode tables, which are newer, so the profile now says so and the 30 tests
  don't apply. That is the documented-divergence option in 5.1.
- **8.4** wasn't only parallel noise. In the test host the compact tree measured 85% of `XPathDocument`'s memory,
  because other tests' name pools are freed a collection late. In a clean process it is 45%.

### Status of the items

| Item | State |
|---|---|
| 1.1 key-join under 1× | Done, with muenchian: every pair is under 1× in three runs in a row (key-join 0.95–0.98, muenchian 0.95–0.98): scaled rounding in `format-number`, maps built in one go keep a hash table, string-keyed map lookups, string group-by keys. Left in workstream 1: more benchmarks (1.3), dispatch tables (1.4), automatic indexing (1.5), compile-time benchmarks (1.6), perf gates in CI (1.7) |
| 1.2 Direct writer differences | output-0130 fixed: a 2.0+ stylesheet with an XHTML `html` literal result element and no method takes the principal writer. `<a />` is recorded as implementation-defined (docs/divergences.md). |
| 2.1 Plan Sink B | Done: docs/plan/p4-sink-b.md, with the NativeAOT warnings measured |
| 2.2–2.3 Sink B, NativeAOT | B1 done: no NativeAOT warnings from Xsl3 (lazy IL module, annotated bridges, `RequiresDynamicCode` only on loading from source and on XPath compilation, `xsl:evaluate` refusing clearly without dynamic code). B2 done: constants belong to the stylesheet (`ConstantTable`), not the process. B3 done: `XslCompiledTransform.CompileToAssembly` (`PersistedAssemblyBuilder`, .NET 9+) with the static data and constants serialized, `Load(Type, XsltSettings)`, embedded portable PDBs, `Xsl3.Build` (MSBuild targets running `xsl3 compile`). B4 done: `samples/Xsl3.AotSample` published with NativeAOT (no warnings) and run in CI; one xslt30-test case in ten round-trips through a saved assembly in CI (all of them locally, unchanged). Publishing `Xsl3.Build` and `Xsl3.Cli` is the owner's call |
| 4.3 `AddParam` CLR mappings | Done for 2.0+ stylesheets |
| 4.1 Design the 3.0 API | Done: docs/plan/api.md (one compiled unit per entry point, per-run base output URI, initial template and mode parameters, registered extension functions); two questions for the owner there |
| 4.2 Implement the 3.0 API | Steps 1–5 done: public XDM values (`XdmValue`, `XdmNode`, `XdmAtomicValue`, `XdmMap`, `XdmArray`, `XdmFunctionItem`), `XsltCompiler` (settings, static parameters, package library), `XsltExecutable` (one unit per entry point, compiled on first use), `Xslt30Transformer` (apply-templates to any selection in any mode, call-template, call-function, raw or serialized, initial template and mode parameters, per-run base output URI and handlers), `XsltDynamicException` and `XsltStaticException` (4.5), registered extension functions (`XsltCompiler.RegisterExtensionFunction`), and the W3C runner on the API: xslt30-test runs through `XsltCompiler` and `Xslt30Transformer` (`XSL3_W3C_API=0` keeps the internal entry points, which the saved-assembly round trip uses) | The types follow the plan's default namespaces (`Xsl3`, and `Xsl3.Xdm` beside `QName`); the namespace question in docs/plan/api.md is still the owner's |
| 4.4 Settings | Done: `EnableResultDocument` (with `BaseOutputUri`), `EnableEnvironmentVariables`, `EnableAssertions`, `EnableExtensionFunctions`, `Timeout`, `MaxRecursionDepth` (a depth counter compiled in when set; tail calls don't count), `MaxOutputBytes`, `UseDedicatedThread`, `XsltArgumentList.CancellationToken` |
| 4.5 Error model | Extension function exceptions are `Q{http://xsl3/err}extension-error` (catchable). The 3.0 API raises `XsltDynamicException` (code, description, error object, and the stylesheet stack of templates and functions with their locations) and `XsltStaticException` (every static error with module, line and column). The stack is complete with `EnableTracing`; without it, it is read from the .NET stack by the names of the methods templates and functions compile to (a table in the static data, saved assemblies included), so inlined and tail-called frames are missing. Done |
| 1.3 More benchmarks | The XSLT 3.0 micro suite (`bench/corpus/xslt30/micro`, `micro` mode): grouping, sorting, keys, join, regex, strings, maps, fold-left, iterate, identity, dispatch, recursion, json, at about 1 KB, 1 MB and 100 MB (docs/performance.md). Real stylesheets: the TEI Stylesheets (licence checked: BSD-2 or CC BY-SA; fetched by `eng/fetch-bench.sh`) reproduce their test suite's expected HTML, LaTeX and text output (`TeiStylesheetTests`, in CI), and the `tei` mode times four conversions nightly. Left: XMark (a C generator to fetch and build), DocBook xslTNG and XSpec (MIT; large, with their own drivers) |
| 1.6 Compile time and cold start | Compile time and allocation per micro stylesheet, and the cold start, are rows of the suite. Profiling them found the compile-time reflection scan for `position()`/`last()` following module back-references (fixed: 9% less allocation). Left: a comparison with SaxonCS (owner) |
| 1.7 Perf gates in CI | `eng/perf-gate.sh` and CI's `perf` job: the micro suite on the branch against the base, alternating in one job; fails on more than 5% slower (geometric mean) or 5% more allocation in a benchmark. `perf-nightly.yml` runs all sizes and the pairs nightly |
| 1.4 Template dispatch tables | Measured, not built: 200 extra fixed-name rules cost 0.30 ms per 1 MB transform (about 17 ns per element; `dispatch` micro benchmark). A table would need a runtime name index and integer tests, since QIL's `Choice` is push-mode only. Left until a real stylesheet with hundreds of rules shows the cost |
| 1.5 Automatic indexing | Done: `/path[key = $value]` with a focus-free value is looked up in an index of the document from its second evaluation (join micro benchmark 288 ms to 2.3 ms). Guarded by its applicability (codepoint collation, no 1.0 mode, string or node values each time) and the second-use threshold; there is no option to turn it off |
| 1.8 Profile-led items | Recursion over sequences: focus-free predicates index directly, converted sequences pass on unchecked (recursion micro 101 ms to 1.15 ms) |
| 8.1 Fuzzing | `tests/Xsl3.Tests/RobustnessTests.cs`: seeded mutations of XPath expressions, JSON texts and a stylesheet must end in Xsl3's own errors (static, dynamic, XML), never another exception. 1,500 mutations each in the unit suite; `XSL3_FUZZ_MUTATIONS` and `XSL3_FUZZ_SEED` run longer campaigns. Fixed: a missing required expression attribute reached the XPath parser as null (now XPST0003). Four campaigns of 10,000 mutations (seeds 0, 100, 200, 300) are clean. Left: coverage-guided fuzzing (SharpFuzz) on a CI schedule |
| 8.5 Generated conformance doc | `eng/conformance-report.sh` assembles the harness reports into docs/conformance-sets.md: pass rates per test set and per spec and feature, for the 3.0 and 2.0 profiles and QT3. The runner writes per-feature counts and a report per profile; CI writes the page to the job summary and the test-results artifact. docs/conformance.md keeps the dated history by hand |
| 8.7 Upstream sync | Reviewed all four changes to tracked paths through 2026-12-25. See the [sync point and port decisions](../internals.md#upstream-review-through-2026-12-25). |
| 8.2 Property tests | `tests/Xsl3.Tests/PropertyTests.cs`: seeded generated values check cast round trips through xs:string, `castable as` against `cast`, value comparison as an order, map persistence against a dictionary model (old versions unchanged, lookup tables included), numeric map keys by value, and collation consistency (codepoint, HTML case-blind, UCA). Written without a framework (no new dependency); CsCheck could replace the generators |
| 9.3 Docs for users | docs/getting-started.md (the 3.0 API: entry points, values, handlers, settings, errors, extension functions, packages, ahead-of-time compilation) and docs/migration.md (from `System.Xml.Xsl`, and from 1.0 to 3.0 stylesheets); the divergences list is current |
| 4.6 Missing 3.0 pieces | `xsl:assert`, initial functions (with raw result delivery), memo functions (`new-each-time="no"`, `cache="yes"`), `copy-namespaces="no"` on `xsl:copy` and `xsl:copy-of`, `inherit-namespaces="no"`, `fn:transform`, initial template and mode parameters, the `xsl-stylesheet-processing-instruction` feature (`XsltCompiler.GetAssociatedStylesheet`, `CompileAssociatedStylesheet`), backwards compatibility (`version="1.0"` regions in compat mode; `XsltSettings.VersionMode = BackwardsCompatible` for whole 1.0 stylesheets, SPEC §4.3) done. `xsl:apply-imports` in named templates (2.0+), `exsl:node-set` and `msxsl:node-set` as the identity. Left in backwards compatibility: keys defined in both modes, `exsl:document`, and a 1.0 principal module that includes a 2.0+ one (SPEC §4.3 says the 3.0 processor; today it is legacy mode) |
| 4.7 Diagnostics | `XsltArgumentList.TraceHandler` receives `fn:trace`. `XsltSettings.EnableTracing` compiles calls to an `IXsltTraceListener` (`XsltArgumentList.TraceListener`, `Xslt30Transformer.TraceListener`) around every 2.0+ template and function. `XsltExecutable.Explain` and the `xsl3` CLI (`src/Xsl3.Cli`: `transform`, `explain`, `--trace`) are done; publishing `Xsl3.Cli` to nuget.org is the owner's call (the release workflow packs only `Xsl3`). Debug PDBs: embedded in saved assemblies compiled with debug information (Sink B). Dynamic (`DynamicMethod`) units still have no symbols |
| 5.1 xslt30-test | 3.0 profile 95.8% → 97.9%, 2.0 profile 96.7% → 98.7%. Fixed: `regex-group()` in called templates (through the tunnel frame), `xsl:sort` attributes (lang, collation, case-order, current-group hidden), non-terminating `xsl:message` that holds maps or fails, rounding of doubles on their exact value, `xsl:mode` and `xsl:decimal-format` attributes merged by precedence (non-BMP decimal-format characters), XTDE0045, XTDE0050, XTDE0420, XTSE0085, XTTE0990, `deep-equal` and grouping collations, big integers in `xsl:number`, attribute sets and `xsl:next-match`. Left: next-match between union alternatives, copy-namespaces/inherit-namespaces, initial template and mode parameters, absent context items, accumulator applicability, `fn:transform`, DTD-validated inputs (element-content whitespace), package-scoped outputs |
| 5.1 xslt30-test, second batch | 3.0 profile 97.9% → 99.0% (Hardening target met), 2.0 profile 98.7% → 99.2%. Fixed: `fn:transform`, `inherit-namespaces="no"`, absent initial context items, initial template and mode parameters, `$err:line-number`, accumulator applicability, package checks (XTSE3040, XTSE3051, XTSE3080), DTDs and external-entity base URIs in 2.0+ documents, collections. Left (76): next-match between union alternatives, namespace fixup that re-prefixes instead of raising XTDE0430, the static pre-scan (`static-021`, `use-when-0138`), `global-context-item` errors, backwards-compatible processing, DTD element-content whitespace, PI base URIs, errors in node-pattern predicates as non-matches, `<a/>` in serialization regexes |
| 5.2 QT3 | 99.4% → 99.7%: `fn:random-number-generator` (seeded once per transformation), `fn:function-lookup` argument checks, collections |
| Pre-release audit (2026-10-21) | Four review passes over this branch, then fixes: result documents confined to the base output directory (a directory URI, case-insensitive comparison on Windows and macOS, no symbolic links, never a file system root, a nested transform's own opener), settings taken at `Load` and validated when set, `doc()`/`unparsed-text()`/`json-doc()` gated by `EnableDocumentFunction` (SPEC §21.1), cyclic CLR parameter values refused, secondary result files always closed, `function-available` with impossible arities, rounding overflow, `xsl:assert` EQName error codes, errors raised by the stylesheet inside `xsl:message`, the release workflow split into build and publish jobs with pinned actions. Open: same-precedence conflicts below a higher-precedence `xsl:mode`/`xsl:decimal-format` aren't reported (XTSE0545, XTSE1290); `Timeout` isn't checked inside pure XPath loops (a regular expression match stops at it: its match timeout is the transformation's, 2026-10-21) |
| 5.1 xslt30-test, third batch | `fn:idref` over DTD IDREF/IDREFS attributes (a bridge to the DTD's attribute types; QT3 +14, xslt30-test +5, 2.0 profile 99.3%). The harnesses load sources as Xsl3's own tree. XTDE3086 (`use="required"` global context item missing) and XTSE3450 (inconsistent static variables across import precedences): 3.0 profile 99.2%. Then: the global context item absent without an input or with `use="absent"`, and xsl:next-match from an alternative of a union pattern (one rule per alternative; 3.0 profile 99.3%). Left: static variables of an import visible after the `xsl:import` in the importing module (static-021; imports load after the module, which the loader relies on). Earlier note, now done: xsl:next-match from a union pattern whose alternatives have different default priorities (next-match-021, -023, -025, -026, -039) needs the alternative that matched at run time, or one template rule per alternative |
| 5.1 xslt30-test, fourth batch | 3.0 profile 99.3% → 99.5% (7,996 passed, 40 failed), 2.0 profile 99.5% → 99.6%. Fixed: large templates split into called templates no longer pass a shadowed local variable twice; `function-lookup` with a literal name in a used package finds the package's own function, not its override (an abstract one not at all); `function-available` in use-when leaves out the XSLT functions that need a dynamic context; the static base URI inside an external entity; whitespace in elements a DTD declares element-only is left out of the tree (XDM element content whitespace); XTDE1500 for a result document written to a URI the transformation read; a processing instruction's base URI from its external entity; `data-type="number"` on `xsl:merge-key`; disable-output-escaping text in a cdata-section element written outside the CDATA section; copies of document nodes and `xsl:copy-of` elements keep their original's base URI; XTSE3020 for an `xsl:expose` naming a function without its arity. Then 99.6% (8,001 passed, 35 failed; 2.0 profile 99.7%): `document('')` against the xml:base static base URI, string comparison for keys with a backwards compatible definition, the xml method for a 1.0 principal's XHTML `html`, and the harness reading expected serializations in their declared encoding. Then 99.7% (8,008 passed, 28 failed): XTSE0165 for imported packages, XTSE0020 for `xsl:mode name="#unnamed"`, an absent global context item for used packages' variables, package-local character maps, `doc()` in static expressions, XTDE2210 for disagreeing merge keys, use-when errors ignored on unknown elements in forwards compatible mode. Left, with reasons: `<a />` for empty elements (four tests, implementation-defined, docs/divergences.md); whitespace stripping per package (document-2401, -2402); errors in patterns as non-matches (import-1201, a try around every predicate); base URIs of parentless copies with a relative xml:base (base-uri-046); namespace nodes that don't inherit from a new parent (copy-1221); XInclude (base-uri-052) |
| 5.2 QT3, second batch | 99.9% → 99.99% (21,883 passed, 1 failed): `position#0` and `last#0` keep their focus, comparisons with a range use its bounds (no materialising), partial application checks the function's arity (XPTY0004), declared signatures for the compiled higher-order functions, `fn:load-xquery-module` raising FOQM0006, German ordinal endings (`o(-er)`), FOAR0002 for arities past `int`, and the harness maps relative resource URIs to their files. Left: `<f />` (implementation-defined) |
| 5.4 Errors without a matching code | The xslt30-test runner now compares codes (an error that names the expected code matches; it used to count every expected error) and `XSL3_XSLT30_CODES=file` lists the others: 573 in the 3.0 profile (254 in the `error` set), 343 in the 2.0 profile. Then the messages inherited from the 1.0 compiler start with their XSLT code in 2.0+ stylesheets (XTSE0010, XTSE0090, XTSE0020, XTSE0280, the element-specific select-and-content codes and others), and a module that can't be read is XTSE0165: 336 left in the 3.0 profile, 190 in the 2.0 profile. Then XTSE0210 for import cycles, SEPM0016 for xsl:output's yes/no values and XTDE0830/XTDE0860 for undeclared prefixes in computed names: 315 and 176. The runner's any-of now takes the alternative an error names (XTDE1350 or FOFD1350): 261 and 133. Then codes for more inherited messages (XTSE0630, XTSE0580, XTSE0550, XTSE1290, XTSE1130, XTSE1017, XTSE0500, XTSE1205, XTSE0130, XTSE0120) and XTDE0410 at run time: 230 and 102. Then XTSE0020 for attribute values that aren't QNames, XTSE0808/XTSE1430 for undeclared prefixes in prefix lists, XTSE0740, XTSE0770, XTSE1080, XTSE3440, XTDE0640 for a key index asked for while it is built and XTDE3400 for an accumulator that needs its own values: 196 and 83. QT3 has 72. With `schema_aware` claimed the 3.0 profile had 218; then XTTE1555 for document-level constraints (duplicate IDs, identity constraints) wherever they arise, XTTE1535 for an attribute given a complex type and XTTE1545 for a QName or NOTATION value whose prefix isn't in scope: 204. Then XTDE0820 and XTDE0850 for element and attribute names that aren't QNames (static ones too), and XTSE3025 before XTSE3080 for a component only xsl:expose makes abstract: 184 in the 3.0 profile, 73 in the 2.0 profile. Then XTDE0450 for a map or function in a node's content, and XTDE1480 for xsl:result-document in the content of a sort key, merge key, key or accumulator rule: 176 and 73. Then XTTE0510 for xsl:apply-templates without select on an item that isn't a node, XTTE1000 for an xsl:number select that isn't one node, XTSE1295 for a zero-digit that isn't a zero digit and XTDE3510 for current-merge-key() outside a merge action: 164 and 65. Then XTDE0700 for a parameter that isn't supplied when the empty sequence, its implicit default, isn't of its type: 162. Then XTSE0550 for a mode attribute token that isn't a mode name, and XPTY0004 (XSLT 3.0's code; 2.0's was XTTE0790) for a stylesheet function argument that doesn't convert to its parameter's type: 156 in the 3.0 profile, 62 in the 2.0 profile. Then xsl:message's error-code given as an EQName or as an attribute value template without expressions, and the runner comparing an expected EQName code with the error's expanded name: 151. Then XTSE0020 for an xsl:use-package package-version that isn't a list of version ranges: 147. Then codes for more inherited messages (XTSE0010 for xsl:choose's structure, XTSE0020, XTSE0125, XTSE0265, XTSE0809, XTSE1040, and XTDE0560 for xsl:apply-imports with no current template rule): 130 in the 3.0 profile, 47 in the 2.0 profile. Then XTTE0945 for xsl:copy in a function body (it was a NullReferenceException at compile time) and XTDE0420 for an attribute or namespace node in a document node: 125 and 43. Then XTSE0110 for a version attribute that isn't a number, XTSE0010 for xsl:analyze-string's child order, XTDE1260 for a key name with no xsl:key, and XTDE0045 for an initial mode that isn't public: 119 and 41. Then XTDE1450 for an unknown extension element without xsl:fallback, and XTDE1360, XTDE1061 and XTDE1071 for current(), current-group() and current-grouping-key() in a function body: 113 and 39. Then XTSE0170 and XTSE0190 for xsl:include and xsl:import below the top level, XTSE0350 for a value template's unmatched left curly bracket and XTSE0370 for an undoubled right one: 108 and 34. Then an untyped value that doesn't cast to an as type raises the conversion's XSLT code (XTTE0570, XTTE0505, ...) rather than FORG0001, and computed names raise XTDE0835, XTDE0855 and XTDE0865 for the xmlns prefix and name: 104 and 30. Then XTSE0020 for a fixed xsl:number start-at that isn't a list of integers: 102. Then XTSE3060 (not XTSE3058) for overriding a component that is private in the used package: 99. Then FODC0002 for a document() that can't be loaded, and XTTE2230 for incomparable keys of different merge sources (no longer wrapped in the sort's exception): 96. Then XTDE0050 for a supplied static parameter value and XTDE0700 for a static parameter's implicit default that don't match its as type: 95. Then XTDE0430 in 2.0+ for two namespace nodes binding one prefix to different URIs: 94. Then XTSE3088 (XTSE3089 is the global context item's) for xsl:context-item with use="absent" and an as attribute, and XTSE0620 for a static variable with both select and content: 92. Then XPTY0004 for xsl:evaluate's as conversion and XTTE3165 for with-params keys that aren't QNames, and the runner resolving a prefixed expected code (my:ABCD9999) against the test catalog's namespaces: 88. Then XTTE1510 for an attribute that xsl:copy-of or xsl:copy validates against a type attribute and that fails (a copied element or document stays XTTE1540): 86. Then XTDE0030, statically, for a fixed xsl:number lang that isn't a language code: 85. Then XTSE0165 for a module named with a URI scheme the resolver doesn't support: 83. (XTSE0150 for a document that isn't a stylesheet stays without a code: the upstream tests check stock's message, and the version isn't known yet.) Then XTTE0600 for a template parameter's explicit default value that doesn't match its as type: 82 in the 3.0 profile, 24 in the 2.0 profile. Then XTSE0690, statically, for xsl:call-template without a required non-tunnel parameter of the template: 80 and 22. Then XTSE3520 for an xsl:iterate parameter without an initial value whose type excludes the empty sequence: 78. Then XTDE1110 for an unknown xsl:for-each-group collation, XTTE1515 for a value invalid for its datatype under validation="lax" (other lax failures, an xsi:type, stay XTTE1510), and XTDE0890 for a fixed processing-instruction name that isn't an NCName: 75 and 21. Then a computed xsl:message error-code (e:{$code}), compiled as an XPath expression that resolves its prefix against the instruction's namespaces (XTMM9000 if it isn't a QName): 71. Then SENR0001 for a map or function in the principal result (not a node's XTDE0450): 68. Then FOXT0002 for an fn:transform stylesheet that can't be loaded, and XTDE0835 and XTDE0865 for computed names in the xmlns namespace, whichever way the namespace is given: 65 in the 3.0 profile, 19 in the 2.0 profile. Then XTSE0215 for an inline schema whose target namespace isn't xsl:import-schema's namespace: 63. Then XTDE0830 and XTDE0860 for an undeclared prefix in a fixed xsl:element or xsl:attribute name, and XTSE1520 for a type attribute that isn't a QName: 61. Then XTSE0710 for a use-attribute-sets token that isn't a QName and XTSE0812 for an undeclared xsl:namespace-alias prefix: 59. Then XTSE1530 for xsl:attribute with a complex type, and XTSE3105 (not XPST0008) for a typed="strict" pattern naming an undeclared element: 56. Then XTSE3055 (not XTSE0660) for a template in xsl:override with the name of another of the package's templates: 55. Then XTSE3460 for xsl:apply-imports in a template rule of xsl:override: 54. Then XTDE3052 for an abstract template or variable used without an override (raised before its parameters' defaults): 50. Then an xsl:accept wildcard whose visibility a component can't take doesn't match it (the default visibility stays; only a rule naming the component is XTSE3040): 46. Then XTDE1425 for an unknown extension function called in backwards-compatible mode: 44 in the 3.0 profile, 15 in the 2.0 profile. Then XTDE1360 (not XPST0017) for current() where there is no current item, a function body: 43. Then XTDE1270 for key() with two arguments where the context item is absent: 42. Then XTDE0890 in the 2.0+ compiler's xsl:processing-instruction too: 40. Then XTSE1080 alone (no XPST0003 from compiling a grouping key that isn't there) for xsl:for-each-group without a grouping attribute: 38. Then XTDE0640, instead of exhausting the stack, for a key whose match or use calls key() with the key's own name: 37. Then SEPM0004 for an xml-method result with standalone that has more than one top-level element or top-level text: 36 in the 3.0 profile, 7 in the 2.0 profile. Then XTDE0050 for a static parameter whose default, or supplied value, isn't of its type (implicitly required): 35. Then XTSE3085 for a top-level package whose default-mode names a mode it doesn't declare: 33. Then XTSE0020 for xsl:mode visibility="abstract": 32. Stopped here for 1.0 (owner's decision, 2026-10-22): 32 left in the 3.0 profile and 7 in the 2.0 profile, mostly tests that disagree with each other (iterate-006/-007, package-200/use-package-29x), tests from before errata (expose-911/-913), errors where several apply and the suite picks another, and two needing more run-time machinery (attribute-set cycles through xsl:override, document() without a base URI) |
| Saved stylesheets and versions | CI's NativeAOT job failed on 65e1fcd: `samples/Xsl3.AotSample/xsl3/Stylesheets.Report.dll` had been committed, so a fresh checkout ran a stylesheet compiled by an older Xsl3, whose library function numbers differed (a map reached `fn:load-xquery-module`). Fixed: the generated assembly is no longer tracked, Xsl3.Build writes under `obj/<Configuration>/xsl3/` and recompiles when `Xsl3CompilerInputs` change, and saved static data (format 3) records a fingerprint of the function library, so `Load(Type)` refuses a stylesheet compiled by another Xsl3 instead of calling the wrong function. The tracked assembly had also hidden that the sample's compile step couldn't find its compiler when published for a runtime identifier: the compiler's project reference now drops it (CI's NativeAOT job passes on d9e1844) |
| Empty elements (owner's decision, 2026-10-21) | 2.0+ results of the xml method write `<a/>`: Xsl3's raw writers write it directly (`XmlRawWriter.CompactEmptyTags`, no cost), and output that goes through System.Xml's writers (result documents, `fn:serialize`, serialization parameters beyond XmlWriterSettings) passes through `EmptyTagFilter`, which follows the markup so text, comments, CDATA and processing instructions are untouched. xhtml keeps `<br />`; 1.0 is unchanged. Five tests pass (QT3 100%); the micro suite's geometric mean is 0.954 of the previous commit's |
| 1.3 Real stylesheets: DocBook xslTNG | `eng/fetch-bench.sh` fetches the 2.7.1 release (owner's approval, 2026-10-21); `DocBookStylesheetTests` (CI) converts the sample article and a test book; `-- docbook` benchmarks it. It found five faults, all fixed: static variables of imported modules after the `xsl:import` (static-021, static-027 pass), next-match from a union rule passing on a parameter, namespace nodes after attributes, the current group in called templates, and an `xsl:evaluate` cache too small for DocBook's 151 localization patterns (15 s to 2.3 s for a 301 KB book; docs/performance.md). Allocation for that book reduced from 3.1 GB to 2.4 GB a run (docs/performance.md) |
| Publishing Xsl3.Build and Xsl3.Cli (owner's decision, 2026-10-21) | The release workflow packs both at the tag's version beside Xsl3 (symbols for Xsl3 only; the tool packages keep their PDBs). Checked locally: packed at 0.9.0-test, the `xsl3` tool installs from the package and transforms, and a project with `Xsl3` and `Xsl3.Build` package references compiles an `XsltStylesheet` item at build time and loads it with `Load(Type)`. Xsl3.Build carries the compiler without a native app host. Publishing stays with the owner: the next tag and the `nuget` environment approval; nuget.org's trusted-publishing policy must allow the two new package ids |
| 5.5 Divergences | Done: the W3C list in docs/divergences.md |
| 6 `xsl:import-schema` | Raises XTSE1650 without `XsltSettings.SchemaAware`; with it, P6 is in progress (99.8% of the schema-aware tests; section 6) |
| 8.4 Memory test | Fixed: it runs in a child process |
| 8.6 DNS flake | Fixed: network failures are compared by type |

### Deferred climbing set execution

The compiler now connects the source-owned header spool to climbing `except`, mixed nested set
operators, differing projections and nearest-ancestor predicates. Potential headers are registered
before matched predicates execute; leaf membership, source completion and invocation sealing are
tracked separately. Each resumable drain returns one result, including at EOF. Explicit replay keeps
its actual nodes and final canonical order; completion releases foreign-document roots. Existing
monotonic helper entry points retain their saved-consumer ABI.

Strict streaming improves to **2,695 passed / 16 failed / 1 not run**. All **66** `sx-ExceptExpr` cases
pass, fixing `sx-except-331` through `-335`, and none of the nine fresh reports adds a failure ID.
Release and Debug units each pass **3,285 net10.0 / 3,180 net8.0**. Both native publications have no
warnings, and the new saved normal/debug cases plus retained compatibility consumers pass. The
three-pair ordinary performance gate passes with time GM **1.027012847257** and maximum allocation
ratio **1.037238717165**; individual timing outliers are retained in the report.

Actual deferred-set normal/debug native runs also pass at exact **200 MiB** and **2 GiB**, with
verified output, early emission and owned-input cleanup under the unchanged **200 MiB** heap/RSS guard.
The separate push RSS and canonical throughput criteria remain open.

Accumulator snapshot serialization, remaining analysis/semantic failures and full P7 acceptance
remain open. `supports-streaming` remains `no`; no stage is declared complete. See
[the implementation and evidence](../streaming-deferred-climbing-2026-10-25.md).

### Deferred accumulator phase snapshots

Deferred headers now preserve applicable before/after phases using a registered observer codec.
Scalars and map/array structure spill through the existing source-owned scratch stream. Atomic types,
QName prefixes, container aliases and deep nesting retain their semantics. Live source frames publish
late phases to weak snapshot readers, including before source disposal; prong readers use the original
observer without repeating rules. Unknown observer metadata remains an explicit error.

Node and opaque function values currently retain actual identity handles. General bounded spill of
those histories remains required; scalar memory results do not close that obligation. Strict analysis
and all failure baselines are unchanged. Full Release and Debug pass **3,306 net10.0 / 3,199 net8.0**;
new saved normal/debug consumers, the native late-publication regression and retained compatibility
cases pass. All nine fresh conformance reports retain their previous failure IDs. The final ordinary
three-pair gate passes with time GM **0.989223741081** and maximum allocation ratio **1.037234042553**.
The actual deferred-set/scalar-counter matrix passes normal/debug native runs at exact **200 MiB**
and **2 GiB**, with verified output, early emission and owned-source cleanup under the unchanged
**200 MiB** heap/RSS guard. Identity-bearing histories, exact push RSS and canonical throughput remain
open. Full P7 remains active.
See [implementation, limits and current evidence](../streaming-accumulator-phases-2026-10-25.md).

### Mixed template result streaming, 2026-10-26

Mixed-result template calls now have eligible incremental paths, including Debug dispatch and context-free raw results. The ordinary template ABI and each per-record try transaction remain intact. Full Release/Debug pass **3,422 / 3,306**; original and current saved native consumers pass. All nine conformance headings and failure-ID sets are unchanged. The final memory/performance gates and remaining eligibility limits are tracked in [the checkpoint](../streaming-mixed-template-results-2026-10-26.md); full P7 remains active.

### Reference and diagnostic contracts, 2026-10-26

URI and declaration diagnostics now report their actual contracts without a new helper ABI. QT3 code accounting distinguishes allowed alternatives from genuine unmatched errors. Full Release/Debug pass **3,442 / 3,324**; strict unmatched codes improve **4 to 1**, with unchanged failure-ID sets. Native saved compatibility and the original gate pass. Source-provider prevalidation and full P7 requirements remain open. See [implementation and evidence](../streaming-reference-diagnostics-2026-10-26.md).

### Source validation negotiation, 2026-10-26

Explicit streamed validation now negotiates bytes from capable resolvers, preserving reader-only and provider-error contracts. Release/Debug pass **3,449 / 3,331**; strict unmatched codes improve **1 to 0**, with unchanged failure-ID sets. Native runtime validation, **225** retained saved styles and the original ordinary performance gate pass. Imported-schema saved compilation and full P7 gates remain open. See [implementation and evidence](../streaming-source-validation-negotiation-2026-10-26.md).

### Annotation and whitespace ordering, 2026-10-26

Streamed whitespace filtering now uses the effective annotation-stripping policy, while preserving explicit validation and xml:space behavior. Release/Debug pass **3,457 / 3,339**; all nine profile headings and failure-ID sets remain unchanged. Native checks pass **12** new normal/debug saved styles plus **225** retained styles. The original ordinary performance gate passes; imported-schema persistence and full P7 gates remain open. See [implementation and evidence](../streaming-annotation-whitespace-2026-10-26.md).

### Saved imported-schema validation, 2026-10-26

Resolved schema graphs now travel with supported saved source-validation paths. Release/Debug pass **3,486 / 3,358**, with unchanged profile headings and failure-ID sets. Native checks pass **12** new imported-schema saved styles plus **237** retained styles; the ordinary gate passes. General schema-dependent constant metadata, typed static nodes, .NET 10-to-8 saved-DLL portability and full P7 gates remain open. See [implementation and evidence](../streaming-saved-schema-2026-10-26.md).

### Portable saved framework references, 2026-10-26

Saved framework references now use the core project's minimum supported runtime contract. Release/Debug pass **3,490 / 3,358**, with unchanged profile headings and failure-ID sets. Fourteen fresh portable emissions pass on .NET 8 and NativeAOT alongside **249** retained native styles. The **311**-path portable-copy corpus passes on .NET 8 and .NET 10. The ordinary gate passes; general schema metadata, typed static nodes and full P7 gates remain open. See [implementation and evidence](../streaming-portable-emitter-2026-10-26.md).

### Saved schema-dependent metadata, 2026-10-26

Saved constants now retain registered schema contexts, named atomic/cast metadata and recursive sequence/function/node tests using table-scoped format 5. Release/Debug pass **3,505 / 3,360**, with unchanged conformance profile headings and failure-ID sets. Fourteen fresh saved styles pass with **263** retained styles under NativeAOT; the **325**-path portable-copy corpus passes on .NET 8 and .NET 10. The ordinary gate passes. Typed static nodes, anonymous atomic metadata and full P7 remain open. See [implementation and evidence](../streaming-schema-metadata-2026-10-26.md).

### Typed static-node persistence, 2026-10-26

Annotated static nodes now retain schema types, shared-tree identity, nilled state and node metadata through format 6. Nilled simple-type atomization and optional cardinality checks are corrected. Release/Debug pass **3,519 / 3,372**, with unchanged profile headings and failure-ID sets. Two fresh saved styles pass with **277** retained styles under NativeAOT; the **327**-path portable-copy corpus passes on .NET 8 and .NET 10. The ordinary gate passes. Anonymous atomic constants, unowned schema contexts and full P7 remain open. See [implementation and evidence](../streaming-typed-static-nodes-2026-10-26.md).

### Deferred temporal context and integer parsing, 2026-10-26

Dynamic contexts now share deferred temporal state, and XML integer parsing uses a native-magnitude fast path while retaining arbitrary precision. Release/Debug pass **3,563 / 3,416**, with unchanged profile headings and failures; retained native and managed saved consumers pass. The exact 200 MiB / 20 MiB matrix passes **13/16**, and the 2 GiB / 200 MiB matrix passes **16/16**. All 42 canonical timing trials validate output, with target pass **False**. The ordinary performance gate passes. Full P7 remains incomplete. See [implementation and evidence](../streaming-temporal-integer-2026-10-26.md).
