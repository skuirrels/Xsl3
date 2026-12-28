# Phase 7 streaming qualification after 1.3.22

The reference is [v1.3.22](https://github.com/skuirrels/Xsl3/tree/0ed22971c9c07f8f705ced95a678f32b312e2da9).
The [original acceptance criteria](p7-completion.md#requirements-and-evidence) apply.
Streaming remains experimental until qualification is complete.

## How to read the results

The canonical consumer compiles and warms up before timing. Each fresh child then parses and
transforms the same generated XML and hashes the bytes delivered to the caller. For fork this
includes both secondary documents. Each observation must match the independent byte-count and
SHA-256 oracle. All timings below are milliseconds. Ranges give the minimum and maximum of three
measurements. The throughput gate compares the two medians at exactly 100,000,000 bytes with no
tolerance. The benchmark's descriptive 5% band does not affect that gate.

The paired revision diagnostic alternates which revision runs first. Each revision uses the
same compiled consumer, runtime, 4 GiB managed heap limit and disabled tiering. Compare revisions
only within a run. RSS in these tables is the median of full-process peaks measured by the
parent. The separate NativeAOT memory tests apply the original absolute process and managed
heap limits to all 16 workloads. Neither table subtracts startup memory.

### First Linux comparison

[73da53a against v1.3.22](https://github.com/skuirrels/Xsl3/actions/runs/52202539341)
on Ubuntu x64, .NET 10.0.16, four logical CPUs. All 60 observations matched. This candidate
fused simple shallow copies and published partial results within each requested fork input
batch with a 256-event capacity. Merge and accumulator were controls.

| Workload | 1.3.22 stream | Candidate stream [range] | Candidate tree | Stream/tree | Winner by median |
|---|---:|---:|---:|---:|---|
| Identity | 3,283.5 | 2,426.0 [2,424–2,442] | 2,963.5 | 0.819 | Stream |
| Source-document | 3,236.3 | 2,400.2 [2,398–2,419] | 2,932.7 | 0.818 | Stream |
| Fork | 3,522.3 | 2,701.3 [2,644–2,779] | 2,439.5 | 1.107 | Tree |
| Merge | 5,208.9 | 5,189.4 [5,186–5,194] | 5,053.8 | 1.027 | Tree |
| Accumulator | 3,347.4 | 3,299.2 [3,288–3,316] | 4,639.8 | 0.711 | Stream |

An earlier local prototype failed before producing a valid measurement because it passed null
prefix and namespace arguments to the output writer. Supplying the empty namespace explicitly
fixed it. Fusing dispatch alone then missed on macOS by 1.3% for identity and 0.3% for
source-document. Avoiding the duplicate-attribute cache for proven simple headers moved both
below tree time. Early publication at the original 64-event default still missed for fork
(1,479 vs 1,345 ms). These exploratory runs do not qualify a release.

### macOS, second candidate

[7e13feb](https://github.com/skuirrels/Xsl3/commit/7e13feb14fd3256aab5d8aceb8dff7fb669f7383)
adds a direct snapshot writer and separates reader counters. It uses a 1,024-event default
and indexes attribute additions by expanded name. All 84 observations on Apple silicon
with .NET 10.0.14 verified. The accumulator and iterate produce totals at end of input.

[Raw observations, engine hashes and verified outputs](p7-macos-7e13feb.json)

| Workload | 1.3.22 stream | Candidate stream [range] | Tree | Stream/tree | Peak MiB stream/tree | First output ms | Input bytes then | Winner by median |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| identity | 2,084.9 | 1,616.0 [1,612.0–1,637.7] | 1,811.8 | 0.892 | 87.5/365.3 | 0.147 | 8,192 | Stream |
| adjacent | 1,025.6 | 1,020.9 [1,018.6–1,022.1] | 1,258.4 | 0.811 | 88.6/494.5 | 3.931 | 356,352 | Stream |
| accumulator | 1,968.1 | 1,970.1 [1,949.2–1,979.8] | 2,252.5 | 0.875 | 88.7/439.1 | 1,970.049 | 100,000,000 | Stream |
| iterate | 1,107.3 | 1,103.8 [1,091.9–1,117.7] | 1,208.1 | 0.914 | 88.5/434.0 | 1,103.831 | 100,000,000 | Stream |
| merge | 3,010.7 | 2,706.3 [2,687.0–2,725.8] | 3,214.8 | 0.842 | 88.6/376.3 | 3.770 | 122,880 | Stream |
| fork | 1,707.9 | 1,151.4 [1,150.0–1,151.4] | 1,328.7 | 0.867 | 89.5/477.8 | 0.781 | 36,864 | Stream |
| source-document | 2,083.7 | 1,609.7 [1,606.5–1,611.1] | 1,818.1 | 0.885 | 87.8/369.8 | 0.193 | 8,192 | Stream |

### Reproduction

Build the reference consumer and the candidate in separate worktrees. From the candidate
checkout with the reference path in `BASE`, run the following commands.

```sh
dotnet build "$BASE/bench/Xsl3.Benchmarks" -c Release -f net10.0 -m:1
dotnet build src/Xsl3 -c Release -f net10.0 -m:1
PYTHONDONTWRITEBYTECODE=1 python3 eng/compare-streaming-revisions.py \
  --baseline-assembly "$BASE/bench/Xsl3.Benchmarks/bin/Release/net10.0/Xsl3.Benchmarks.dll" \
  --candidate-engine src/Xsl3/bin/Release/net10.0/Xsl3.dll \
  --workloads identity adjacent accumulator iterate merge fork source-document \
  --output artifacts/p7-paired
```

On GitHub, dispatch `streaming-development.yml` on the candidate branch with
`revision_comparison=true` and `source_ref=0ed22971c9c07f8f705ced95a678f32b312e2da9` for
the five-workload diagnostic. Dispatch without inputs for the full qualification workflow.

## Strict case reassessment

The raw [pinned suite](https://github.com/w3c/xslt30-test/tree/fddf1cf920087e791f13315d68dfbe874d97dc56)
and the [existing dispositions](p7-phase-a-dispositions.csv) remain unchanged. The initial
Debug audit selected 2,712 cases, with 2,696 passes, 16 failures, zero skipped and zero
unmatched expected error codes. Forwarding, evaluation and compiler verifier checks passed.
Rechecking the test-set bindings, selected templates and Recommendations gives the following
accounting for all 16 cases.

| Cases | Reason retained |
|---|---|
| merge-073, -081, -082 and si-merge-004ns | Each supplies both for-each-item and streamable="no". [XTSE3195](https://www.w3.org/TR/xslt-30/#err-XTSE3195) forbids the attribute even when false. |
| merge-084 | Both inputs specify streaming. The [merge action](https://www.w3.org/TR/xslt-30/#element-merge-action) calls last() with absent context size. |
| sf-reverse-001 | The final /@id [path step](https://www.w3.org/TR/xpath-31/#id-path-operator) restores document order after reverse(). |
| si-fork-953 | The sorted grouping instruction is a direct child of fork, covered by the [grouping exception](https://www.w3.org/TR/xslt-30/#streamability-xsl-for-each-group). |
| streamable-147 | Explicit strict source validation overrides annotation stripping under [source-document](https://www.w3.org/TR/xslt-30/#element-source-document). |
| sx-union-315 | Template r-015 in sx-union-C.xsl consumes the selected item. The [union](https://www.w3.org/TR/xslt-30/#streamability-of-union-expressions) of the two striding paths is crawling. |
| stream-013, non-stream-013 and si-result-document-024 | Templates s-013 and d-024 expect untyped elements under lax validation. The [schema-aware profile](https://www.w3.org/TR/xslt-30/#schema-aware-conformance) uses xs:anyType for undeclared lax elements. |
| streamable-021, -042 and -043 | None actively imports loans.xsd. The [configured schema catalogue](p7-phase-a.md#owner-decisions-1-november-2026) retains its import-only meaning. |
| system-property-012 | The stylesheet tests the [streaming feature claim](https://www.w3.org/TR/xslt-30/#streaming-feature), which must remain off during qualification. |
