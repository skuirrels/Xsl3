# Phase 7 streaming closeout

**Closed on 29 December 2026 with [Xsl3 1.4.2](https://github.com/skuirrels/Xsl3/releases/tag/v1.4.2).**
The [original acceptance requirements](p7-completion.md#requirements-and-evidence)
remain the regression criteria. Streaming has been supported since 1.4.0.
See the [handoff](p7-handoff.md) for execution defaults and maintenance guidance.

[PR #80](https://github.com/skuirrels/Xsl3/pull/80) passed [all seven CI jobs](https://github.com/skuirrels/Xsl3/actions/runs/52477215654)
and the separate [Linux x64 qualification](https://github.com/skuirrels/Xsl3/actions/runs/52477208794).
The reviewed head [9a2b402](https://github.com/skuirrels/Xsl3/commit/9a2b402f8e92efcffb58f3c1497e121e311c74bb)
and [released commit 521ce69](https://github.com/skuirrels/Xsl3/commit/521ce69956c72729826e71dd9ba2e40d02d5efc9)
have identical Git trees. [Main CI](https://github.com/skuirrels/Xsl3/actions/runs/52483627662)
and [publication](https://github.com/skuirrels/Xsl3/actions/runs/52483670884) succeeded.

## Throughput and first output

All seven 100 MB workloads met the original requirement that the streaming
median take no longer than tree execution. Each mode ran three times per size
on Ubuntu 26.04.1 x64 with four logical CPUs, .NET 10.0.16, tiered compilation
off and a 4 GiB heap limit. All 126 outputs across 1 MB, 100 MB and 1 GB
matched the [1.4.0 fingerprints](p7-qualification-6969b3c.json).

The table gives 100 MB medians. First output measures the first sink write
during streaming and the number of input bytes consumed by then.

| Workload | Tree ms | Stream ms | Stream/tree | First output ms | Bytes read | Winner |
|---|---:|---:|---:|---:|---:|---|
| identity | 3,274.4 | 2,347.8 | 0.717 | 0.35 | 8,192 | Stream |
| adjacent | 2,301.2 | 1,739.4 | 0.756 | 7.32 | 356,352 | Stream |
| accumulator | 5,147.0 | 3,225.0 | 0.627 | 3,224.97 | 100,000,000 | Stream |
| iterate | 2,547.6 | 1,847.5 | 0.725 | 1,847.45 | 100,000,000 | Stream |
| merge | 5,653.5 | 5,096.6 | 0.901 | 8.60 | 122,880 | Stream |
| fork | 2,689.5 | 2,295.7 | 0.854 | 3.74 | 36,864 | Stream |
| source-document | 3,237.3 | 2,324.4 | 0.718 | 0.40 | 8,192 | Stream |

The accumulator and iterate examples emit totals after reading all input.
The fork median took 14.6% less time than tree on this host. Other hosts
have [reversed that result](../performance.md#projected-fork-on-100-mb-inputs).
These comparisons measure execution modes within this build.

## Memory

All 32 NativeAOT checks passed with the original managed heap guards.
All 96 process outputs validated. Each peak below is the highest whole-process
RSS across 16 measured streaming workloads, including startup.

| Input | RSS limit | Highest RSS | Passed |
|---|---:|---:|---:|
| 200 MiB | 20 MiB | 16.96 MiB | 16/16 |
| 2 GiB | 200 MiB | 37.08 MiB | 16/16 |

[Recorded observations, hashes and fingerprints](p7-qualification-9a2b402.json)
include the separate JIT timing runs and NativeAOT memory measurements.
The RSS limits apply only to the NativeAOT corpus. A stylesheet can retain
large values, snapshots or accumulated state. In the separate [100 MB ARM64
fork comparison](../performance.md#smaller-streaming-nodes-in-142), streaming
allocated about 78% more managed bytes cumulatively than tree execution
while keeping peak RSS much lower.

## Conformance

The [reviewed analysis suites](p7b-analysis-closeout.md#p7b-completion) passed
1,000/1,000 and 155/155 cases. The [1.4.0 strict-forward audit](p7-production-evidence.md#default-selection-checks)
recorded 2,697/2,712 passes (99.45%, above the 90% requirement), 15 retained
failures, zero skips and zero unmatched expected error codes. Those known
exceptions remain documented. The 1.4.2 performance run measured throughput
and memory separately from this conformance baseline.
