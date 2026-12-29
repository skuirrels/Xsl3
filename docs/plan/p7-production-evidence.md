# Phase 7 streaming qualification for 1.4.0

See the [Phase 7 closeout](p7-closeout.md) for the final 1.4.2 qualification.

The reference is [v1.3.22](https://github.com/skuirrels/Xsl3/tree/0ed22971c9c07f8f705ced95a678f32b312e2da9).
The [original acceptance criteria](p7-completion.md#requirements-and-evidence) apply.
The tables below track successive candidates. Each comparison is specific to its own host.

## Release qualification

[PR #76](https://github.com/skuirrels/Xsl3/pull/76) merged at `64c3b08` with the
same tree as the independently reviewed `6969b3c`. [All seven CI jobs](https://github.com/skuirrels/Xsl3/actions/runs/52217986736)
passed. The [Linux acceptance run](https://github.com/skuirrels/Xsl3/actions/runs/52217979625)
passed all seven throughput targets with 126 matching outputs. The following
100 MB results show the median of three runs. First output is shown for 1 MB,
100 MB and 1 GB respectively. Input position refers to 100 MB.

[Measurements, engine hashes and output fingerprints](p7-qualification-6969b3c.json)

| Workload | Tree ms | Stream ms [range] | Stream/tree | Peak MiB stream/tree | First ms by input size | Input bytes then | Winner by median |
|---|---:|---:|---:|---:|---:|---:|---|
| identity | 2,852.1 | 2,368.3 [2,365.9–2,371.6] | 0.830 | 305.4/539.3 | 0.350 / 0.351 / 0.314 | 8,192 | Stream |
| adjacent | 2,029.3 | 1,576.9 [1,572.8–1,578.2] | 0.777 | 306.9/700.5 | 6.438 / 6.425 / 6.381 | 356,352 | Stream |
| accumulator | 4,504.1 | 2,970.6 [2,915.7–3,028.0] | 0.660 | 306.3/669.1 | 39.209 / 2,970.560 / 28,250.598 | 100,000,000 | Stream |
| iterate | 2,235.7 | 1,668.9 [1,663.3–1,674.0] | 0.746 | 306.9/658.5 | 18.746 / 1,668.886 / 16,111.196 | 100,000,000 | Stream |
| merge | 5,017.5 | 4,604.0 [4,603.4–4,620.5] | 0.918 | 307.0/631.1 | 7.579 / 7.754 / 7.657 | 122,880 | Stream |
| fork | 2,377.1 | 2,298.4 [2,096.8–2,340.9] | 0.967 | 307.5/704.3 | 1.904 / 1.891 / 1.868 | 36,864 | Stream |
| source-document | 2,869.0 | 2,331.0 [2,325.4–2,334.5] | 0.812 | 306.0/540.5 | 0.385 / 0.401 / 0.348 | 8,192 | Stream |

The separate NativeAOT runs passed all 32 memory checks with 96 matching
outputs. Maximum process RSS was 17,469,440 bytes for 200 MiB input (fork,
20 MiB limit) and 32,223,232 bytes for 2 GiB input (overlap-values, 200 MiB
limit). Maximum live managed samples after execution were 281,824 and
281,832 bytes respectively. The JIT process peaks above have separate runtime
costs and are outside those NativeAOT limits.

### Same-host comparisons against 1.3.22

The [second Linux run](https://github.com/skuirrels/Xsl3/actions/runs/52218473333)
verified 60 outputs. On this AMD host, fork took 19.2% less time than streaming
on 1.3.22 but 16.6% more than tree execution on 1.4.0. Each table uses the
same 100 MB input for each version of a workload. Tree columns refer to 1.4.0.

[Raw observations, engine hashes and verified outputs](p7-linux-6969b3c.json)

| Workload | 1.3.22 stream | 1.4.0 stream [range] | Tree | Stream/tree | Peak MiB stream/tree | First output ms | Input bytes then | Winner by median |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| identity | 2,716.1 | 2,025.9 [1,959.8–2,089.4] | 2,442.0 | 0.830 | 80.9/354.9 | 0.319 | 8,192 | Stream |
| accumulator | 2,798.2 | 2,475.9 [2,397.0–2,577.2] | 3,003.2 | 0.824 | 82.1/429.1 | 2,475.904 | 100,000,000 | Stream |
| merge | 4,314.4 | 3,937.0 [3,736.3–4,013.1] | 4,982.1 | 0.790 | 82.6/355.5 | 7.492 | 122,880 | Stream |
| fork | 2,771.0 | 2,238.2 [2,168.2–2,305.1] | 1,919.3 | 1.166 | 83.2/462.6 | 1.803 | 36,864 | Tree |
| source-document | 2,732.5 | 2,001.6 [1,949.9–2,070.4] | 2,349.1 | 0.852 | 81.8/359.6 | 0.317 | 8,192 | Stream |

The macOS arm64 comparison verified 84 outputs. Streaming beat tree execution
by median on all seven workloads. Adjacent and iterate did not improve over
1.3.22 streaming. Their ranges overlap across versions.

[Raw observations, engine hashes and verified outputs](p7-macos-6969b3c.json)

| Workload | 1.3.22 stream | 1.4.0 stream [range] | Tree | Stream/tree | Peak MiB stream/tree | First output ms | Input bytes then | Winner by median |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| identity | 2,070.8 | 1,579.5 [1,572.4–1,588.7] | 1,801.5 | 0.877 | 87.5/368.9 | 0.131 | 8,192 | Stream |
| adjacent | 1,014.5 | 1,020.5 [1,012.2–1,022.3] | 1,262.0 | 0.809 | 88.6/494.6 | 3.903 | 356,352 | Stream |
| accumulator | 1,979.5 | 1,823.7 [1,807.4–1,832.9] | 2,262.9 | 0.806 | 88.7/439.0 | 1,823.674 | 100,000,000 | Stream |
| iterate | 1,090.6 | 1,092.0 [1,091.9–1,103.1] | 1,204.1 | 0.907 | 88.8/433.8 | 1,092.019 | 100,000,000 | Stream |
| merge | 3,027.4 | 2,660.6 [2,638.2–2,683.8] | 3,196.5 | 0.832 | 88.4/376.3 | 3.708 | 122,880 | Stream |
| fork | 1,686.1 | 1,134.4 [1,113.5–1,166.1] | 1,324.4 | 0.857 | 89.4/477.9 | 0.729 | 36,864 | Stream |
| source-document | 2,083.0 | 1,582.3 [1,579.3–1,598.6] | 1,804.1 | 0.877 | 87.9/369.6 | 0.167 | 8,192 | Stream |

See [methodology](#how-to-read-the-results) and [reproduction](#reproduction).
The following development runs document earlier stages of qualification.

## Earlier engine qualification

[Linux acceptance on 39d01f1](https://github.com/skuirrels/Xsl3/actions/runs/52211157270)
passed 7/7 throughput comparisons and verified all 126 benchmark observations.
The 16-workload native matrices verified another 96 outputs. Peak RSS reached
17,489,920 bytes for 200 MiB input (fork, limit 20 MiB) and 32,235,520 bytes for
2 GiB input (overlap-values, limit 200 MiB). The respective largest live managed
samples were 281,824 and 281,832 bytes. These are post-transform samples and the
absolute budgets also constrain the runtime heap throughout execution.

| Workload | Tree ms | Stream ms [range] | Stream/tree | Peak MiB stream/tree | First ms by input size | Input bytes then | Winner |
|---|---:|---:|---:|---:|---:|---:|---|
| identity | 4,036.1 | 3,166.2 [3,162.6–3,200.5] | 0.784 | 195.2/488.9 | 0.487 / 0.451 / 0.485 | 8,192 | Stream |
| adjacent | 2,941.0 | 2,197.1 [2,192.1–2,206.1] | 0.747 | 196.6/614.4 | 8.952 / 8.963 / 9.027 | 356,352 | Stream |
| accumulator | 5,508.1 | 3,952.5 [3,948.8–3,952.7] | 0.718 | 196.1/558.9 | 54.146 / 3,952.450 / 38,758.558 | 100,000,000 | Stream |
| iterate | 2,818.3 | 2,338.5 [2,315.2–2,355.2] | 0.830 | 196.8/553.1 | 25.978 / 2,338.506 / 23,040.107 | 100,000,000 | Stream |
| merge | 6,639.4 | 6,152.7 [6,148.1–6,307.2] | 0.927 | 196.7/519.6 | 10.597 / 10.543 / 10.479 | 122,880 | Stream |
| fork | 3,061.8 | 2,764.2 [2,681.6–3,178.9] | 0.903 | 197.5/628.2 | 2.751 / 2.686 / 2.763 | 36,864 | Stream |
| source-document | 4,019.5 | 3,155.5 [3,152.6–3,165.8] | 0.785 | 195.6/490.3 | 0.538 / 0.551 / 0.559 | 8,192 | Stream |

First output is shown for 1 MB, 100 MB and 1 GB. Input position refers to 100 MB.
Fork has the widest spread. On a different Linux runner it was slower than tree
even though it improved against the previous streaming engine. See the
[paired comparisons](#independent-review-and-linux-controls-for-39d01f1).
The qualification above predates the change to public selection. The benchmark
explicitly exercises both paths. The release qualification above covers the final PR.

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

### 1.3.22 reference engine

[Original Linux run on v1.3.22](https://github.com/skuirrels/Xsl3/actions/runs/52201101504)
completed all 126 independent output checks. Three 100 MB throughput targets passed.
The native push matrix peaked at 17,461,248 bytes for fork. The 2 GiB matrix peaked
at 32,083,968 bytes for merge. All 32 native measurements passed.

| Workload | Tree ms | Stream ms | Stream/tree | Winner by median |
|---|---:|---:|---:|---|
| Identity | 2,917.6 | 3,266.3 | 1.120 | Tree |
| Adjacent | 2,059.2 | 1,580.0 | 0.767 | Stream |
| Accumulator | 4,538.8 | 3,341.7 | 0.736 | Stream |
| Iterate | 2,307.9 | 1,657.1 | 0.718 | Stream |
| Merge | 5,120.5 | 5,214.7 | 1.018 | Tree |
| Fork | 2,452.4 | 3,483.8 | 1.421 | Tree |
| Source-document | 2,961.2 | 3,259.5 | 1.101 | Tree |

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

### Linux, second candidate

[Run 52203686452](https://github.com/skuirrels/Xsl3/actions/runs/52203686452) used an AMD EPYC 7763
with four logical processors. All 60 outputs matched. The fork improvement of 19.9%
relative to 1.3.22 still left it 28.4% behind tree execution. The accumulator control
missed the target on this host. Compare within each runner assignment.

[Raw observations, engine hashes and verified outputs](p7-linux-7e13feb.json)

| Workload | 1.3.22 stream | Candidate stream [range] | Tree | Stream/tree | Peak MiB stream/tree | First output ms | Input bytes then | Winner by median |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| identity | 5,122.5 | 3,414.5 [3,387.7–3,554.3] | 3,951.3 | 0.864 | 80.9/354.7 | 0.525 | 8,192 | Stream |
| accumulator | 5,141.6 | 5,199.6 [5,138.8–5,229.6] | 4,893.8 | 1.062 | 82.1/428.9 | 5,199.558 | 100,000,000 | Tree |
| merge | 8,703.0 | 7,789.0 [7,712.2–7,792.1] | 9,006.3 | 0.865 | 82.4/355.6 | 13.756 | 122,880 | Stream |
| fork | 5,107.6 | 4,090.9 [3,927.7–4,111.7] | 3,186.6 | 1.284 | 83.5/462.7 | 3.061 | 36,864 | Tree |
| source-document | 4,945.7 | 3,490.6 [3,420.0–3,535.7] | 4,111.6 | 0.849 | 81.5/359.3 | 0.612 | 8,192 | Stream |

### Linux profiles and follow-up

Two 1 GB CPU profiles of 3fbae7d on Intel Xeon Platinum 8573C runners verified output
and lost zero trace events. The profiler captures stack regions including warmup.
These counts cannot predict the wall time saved by removing a call.

- [Fork](https://github.com/skuirrels/Xsl3/actions/runs/52204934297) showed 24,380 of
  28,170 transform-entry samples inside the projected read, including 14,080 inside
  the XML reader. One prong spent 2,159 of its 25,102 samples exiting monitors.
- [Accumulator](https://github.com/skuirrels/Xsl3/actions/runs/52204941373) showed
  3,853 of 29,201 transform-entry samples in monitor entry and exit.

[Paired 59d327c versus 3fbae7d](https://github.com/skuirrels/Xsl3/actions/runs/52205715440)
matched all 60 outputs. Accumulator fell from 4,197.2 to 3,771.5 ms [3,756.9–3,789.4].
The change installs the initial value of a fresh header before publication for a single
end-only accumulator. Readers of an open phase still synchronize with its publication.
Fork rose from 2,597.7 to 2,761.8 ms with overlapping ranges. The attempted change
to reclaim slots outside the monitor was dropped.

The [1,024-event qualification run](https://github.com/skuirrels/Xsl3/actions/runs/52204565983)
passed all 32 native gates, with fork at 20,967,424 bytes for the 200 MiB input.
A margin of 4,096 bytes was too small to rely on. The next candidate reduces the
proposed default to 512 events. It batches the caller's projected scan and reads
string values directly from normalized events when there are no other observers.

The 512-event macOS comparison against 1.3.22 verified 24 observations. Fork
took 1,131.4 ms [1,130.8–1,162.0] versus 1,790.6 ms previously and 1,335.5 ms
for the candidate tree. Accumulator took 1,837.3 ms [1,828.0–1,837.6] versus
1,978.8 ms previously and 2,273.0 ms for the candidate tree. The respective
median peak working sets were 89.4 vs 477.8 MiB and 88.7 vs 439.2 MiB.

### Linux comparisons with 512 events

The [paired 0cbddb7 run](https://github.com/skuirrels/Xsl3/actions/runs/52206399225)
used 3fbae7d as its reference. All 60 outputs were valid. The fork medians on
the Xeon 6975P-C were 2,157.2 and 2,160.9 ms, with no useful difference.
The accumulator fell from 3,286.4 to 3,006.5 ms. This build still contained the
superseded queue change.

[8af5e6b against v1.3.22](https://github.com/skuirrels/Xsl3/actions/runs/52207632659)
used the restored queue, the smaller buffer and the correction for fallback mode
sorting. The AMD EPYC 7763 runner verified all 60 observations. Fork still missed the
target and its individual timings varied. These numbers represent this runner alone.

[Raw observations, engine hashes and verified outputs](p7-linux-8af5e6b.json)

| Workload | 1.3.22 stream | Candidate stream [range] | Tree | Stream/tree | Peak MiB stream/tree | First output ms | Input bytes then | Winner by median |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| identity | 5,208.5 | 3,545.1 [3,514.1–3,609.0] | 4,069.3 | 0.871 | 80.9/354.7 | 0.508 | 8,192 | Stream |
| accumulator | 5,204.7 | 4,809.1 [4,748.4–4,823.7] | 4,936.0 | 0.974 | 82.1/429.1 | 4,809.102 | 100,000,000 | Stream |
| merge | 8,889.3 | 7,870.1 [7,688.4–8,001.5] | 8,986.0 | 0.876 | 82.5/355.5 | 14.116 | 122,880 | Stream |
| fork | 5,207.3 | 4,147.4 [3,548.1–4,148.5] | 3,168.9 | 1.309 | 83.2/462.6 | 2.853 | 36,864 | Tree |
| source-document | 5,092.4 | 3,602.5 [3,558.3–3,742.2] | 4,175.5 | 0.863 | 81.4/359.6 | 0.564 | 8,192 | Stream |

### Full qualification of 3fbae7d

All 126 output comparisons passed. Six of seven 100 MB medians met the original
target. The first output columns show emitted bytes reaching the sink at 1, 100
and 1,000 MB respectively. The input position column refers to the 100 MB run.

| Workload | Tree ms | Stream ms [range] | Stream/tree | Peak MiB stream/tree | First ms by input size | Input bytes then | Winner |
|---|---:|---:|---:|---:|---:|---:|---|
| identity | 3,017.6 | 2,471.6 [2,449.9–2,475.1] | 0.819 | 80.9/354.9 | 0.361 / 0.389 / 0.369 | 8,192 | Stream |
| adjacent | 2,267.0 | 1,873.6 [1,869.8–1,911.5] | 0.826 | 82.4/455.6 | 8.249 / 8.374 / 8.382 | 356,352 | Stream |
| accumulator | 3,581.2 | 3,404.5 [3,359.5–3,443.4] | 0.951 | 82.0/429.2 | 42.476 / 3,404.440 / 33,941.343 | 100,000,000 | Stream |
| iterate | 2,119.9 | 1,929.3 [1,924.4–1,949.8] | 0.910 | 82.5/417.0 | 23.290 / 1,929.303 / 19,233.724 | 100,000,000 | Stream |
| merge | 6,469.0 | 5,177.4 [5,159.0–5,251.4] | 0.800 | 82.5/355.5 | 9.688 / 9.721 / 9.846 | 122,880 | Stream |
| fork | 2,412.2 | 2,955.5 [2,940.6–2,964.0] | 1.225 | 83.5/462.8 | 2.203 / 2.224 / 2.262 | 36,864 | Tree |
| source-document | 3,040.2 | 2,455.1 [2,454.4–2,545.1] | 0.808 | 81.8/359.6 | 0.416 / 0.468 / 0.431 | 8,192 | Stream |

### Full qualification of 772109d

[The 512-event run](https://github.com/skuirrels/Xsl3/actions/runs/52206828063)
verified all 126 outputs and all seven 100 MB timing targets. Both 16-workload NativeAOT
matrices passed, at 17,633,280 bytes peak RSS for 200 MiB input and 36,392,960 bytes
for 2 GiB. Fork was inside the limit by only 2.6 ms. The subsequent review found a
fallback-mode sort bug, so this result alone cannot qualify the final build.

| Workload | Tree ms | Stream ms [range] | Stream/tree | Peak MiB stream/tree | First ms by input size | Input bytes then | Winner |
|---|---:|---:|---:|---:|---:|---:|---|
| identity | 3,890.8 | 3,116.4 [3,101.1–3,212.7] | 0.801 | 195.1/489.1 | 0.451 / 0.447 / 0.441 | 8,192 | Stream |
| adjacent | 2,839.7 | 2,129.1 [2,117.6–2,273.1] | 0.750 | 196.7/613.4 | 8.792 / 8.684 / 8.708 | 356,352 | Stream |
| accumulator | 5,345.6 | 3,937.4 [3,883.6–3,954.8] | 0.737 | 196.2/558.7 | 52.861 / 3,937.378 / 38,866.768 | 100,000,000 | Stream |
| iterate | 2,758.4 | 2,230.5 [2,221.6–2,266.1] | 0.809 | 196.6/546.8 | 25.195 / 2,230.493 / 21,722.669 | 100,000,000 | Stream |
| merge | 6,382.1 | 5,986.6 [5,985.7–6,004.1] | 0.938 | 196.7/519.5 | 10.080 / 10.136 / 10.357 | 122,880 | Stream |
| fork | 2,953.1 | 2,950.5 [2,916.2–3,147.6] | 0.999 | 197.6/628.3 | 2.650 / 2.887 / 2.829 | 36,864 | Stream |
| source-document | 3,871.1 | 3,097.8 [3,095.1–3,110.5] | 0.800 | 195.7/490.4 | 0.532 / 0.518 / 0.510 | 8,192 | Stream |

### Sharing projected fork events

[Linux paired run on EPYC 7763](https://github.com/skuirrels/Xsl3/actions/runs/52209712296)
compares dd06bd3 with 8af5e6b. Projected untyped events reuse source identity and
immutable header data, while views retain private navigation state. Typed and nested
events keep their independent snapshots. All 60 outputs matched. Fork improved from
4,067.6 to 3,526.1 ms [3,087.8–3,980.3] but missed tree at 3,158.8 ms. Accumulator
also missed at 4,670.0 versus 4,664.8 ms. This is a strict miss even within run variation.

The macOS arm64 comparison for dd06bd3 against 1.3.22, .NET 10.0.14, verified
all 84 outputs. All seven streaming medians beat the matching tree controls.

[Raw observations, engine hashes and verified outputs](p7-macos-dd06bd3.json)

| Workload | 1.3.22 stream | Candidate stream [range] | Tree | Stream/tree | Peak MiB stream/tree | First output ms | Input bytes then | Winner by median |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| identity | 2,101.7 | 1,614.9 [1,612.2–1,626.9] | 1,829.4 | 0.883 | 87.5/368.8 | 0.138 | 8,192 | Stream |
| adjacent | 1,029.3 | 1,022.4 [1,022.1–1,033.3] | 1,278.8 | 0.800 | 88.5/494.6 | 3.882 | 356,352 | Stream |
| accumulator | 1,959.0 | 1,839.8 [1,829.4–1,847.5] | 2,263.0 | 0.813 | 88.5/439.0 | 1,839.805 | 100,000,000 | Stream |
| iterate | 1,101.7 | 1,109.8 [1,109.0–1,111.8] | 1,227.2 | 0.904 | 88.4/434.0 | 1,109.798 | 100,000,000 | Stream |
| merge | 3,012.3 | 2,692.7 [2,678.6–2,695.1] | 3,226.4 | 0.835 | 88.5/376.4 | 3.756 | 122,880 | Stream |
| fork | 1,681.2 | 1,137.0 [1,131.4–1,156.3] | 1,347.0 | 0.844 | 89.5/477.8 | 0.732 | 36,864 | Stream |
| source-document | 2,084.7 | 1,626.4 [1,613.3–1,628.7] | 1,832.0 | 0.888 | 88.0/369.7 | 0.172 | 8,192 | Stream |

An [alternate spin policy](https://github.com/skuirrels/Xsl3/actions/runs/52210541138)
avoided scheduler yields during the existing one-millisecond wait. Fork on an EPYC 9V45
varied between 1,429.1 and 2,161.8 ms with a median of 2,074.9 ms, compared to 2,011.5
before and 1,819.8 for tree. All 60 outputs matched. The change was dropped.

[Caching the node type per read](https://github.com/skuirrels/Xsl3/actions/runs/52211067902)
on Xeon 6973P-C compared eeec72d to 47f424c. Both still included the alternate
spin policy. All 60 outputs matched. Fork moved from 2,276.2 to 2,186.3 ms
[2,052.7–2,329.8]. Identity moved from 2,408.3 to 2,303.3 ms and source-document
from 2,312.0 to 2,275.0 ms. Accumulator and merge were 3.1% and 2.2% slower
by median. The combined build restores the original spin policy.

### Independent review and Linux controls for 39d01f1

The full-diff review found that an earlier candidate lost a fallback sort after
the compiler rewrote a template in all modes. Requiring the original guaranteed
streamability verdict preserves the sort. Both the invalid-attribute and fallback
regressions passed on .NET 8 and 10. The independent re-review cleared this head.

The [same-host comparison](https://github.com/skuirrels/Xsl3/actions/runs/52211909868)
against 1.3.22 on EPYC 7763 verified all 60 outputs. Fork improved 21.6% by
median relative to the old streaming engine. It still took 28.4% longer than
tree on this runner. Its fastest sample beat tree and the other two missed.

[Raw observations, engine hashes and verified outputs](p7-linux-39d01f1.json)

| Workload | 1.3.22 stream | Candidate stream [range] | Tree | Stream/tree | Peak MiB stream/tree | First output ms | Input bytes then | Winner by median |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| identity | 5,133.6 | 3,480.8 [3,449.1–3,570.3] | 4,027.2 | 0.864 | 80.9/358.6 | 0.460 | 8,192 | Stream |
| accumulator | 5,132.1 | 4,699.3 [4,670.7–4,715.7] | 4,932.0 | 0.953 | 82.1/428.8 | 4,699.318 | 100,000,000 | Stream |
| merge | 8,581.9 | 7,580.8 [7,531.3–7,768.8] | 8,685.5 | 0.873 | 82.5/355.5 | 13.616 | 122,880 | Stream |
| fork | 5,042.8 | 3,953.0 [2,694.6–3,989.8] | 3,078.0 | 1.284 | 83.3/462.6 | 2.619 | 36,864 | Tree |
| source-document | 5,050.0 | 3,448.4 [3,434.7–3,589.4] | 4,030.7 | 0.856 | 81.6/359.4 | 0.506 | 8,192 | Stream |

The macOS arm64 comparison against 1.3.22 used the same reviewed source. All 84
observations verified and all seven streaming medians beat their paired tree medians.
The difference between the two iterate builds is small and the timing ranges overlap.

[Raw observations, engine hashes and verified outputs](p7-macos-39d01f1.json)

| Workload | 1.3.22 stream | Candidate stream [range] | Tree | Stream/tree | Peak MiB stream/tree | First output ms | Input bytes then | Winner by median |
|---|---:|---:|---:|---:|---:|---:|---:|---|
| identity | 2,100.7 | 1,590.6 [1,586.9–1,597.0] | 1,821.7 | 0.873 | 87.5/365.2 | 0.136 | 8,192 | Stream |
| adjacent | 1,028.9 | 1,021.1 [1,018.5–1,021.4] | 1,284.1 | 0.795 | 88.5/494.7 | 3.830 | 356,352 | Stream |
| accumulator | 1,964.3 | 1,814.1 [1,809.7–1,831.0] | 2,298.6 | 0.789 | 88.8/439.2 | 1,814.091 | 100,000,000 | Stream |
| iterate | 1,104.1 | 1,110.6 [1,100.2–1,144.2] | 1,229.3 | 0.903 | 88.5/433.9 | 1,110.532 | 100,000,000 | Stream |
| merge | 3,043.7 | 2,675.3 [2,668.2–2,678.0] | 3,238.8 | 0.826 | 88.6/376.4 | 3.697 | 122,880 | Stream |
| fork | 1,746.1 | 1,163.0 [1,126.4–1,183.2] | 1,343.5 | 0.866 | 89.4/477.8 | 0.743 | 36,864 | Stream |
| source-document | 2,087.4 | 1,591.8 [1,585.7–1,626.3] | 1,827.6 | 0.871 | 87.9/365.9 | 0.161 | 8,192 | Stream |

### Publication waiting on shared cores

The [CPU profile of 39d01f1](https://github.com/skuirrels/Xsl3/actions/runs/52213097279)
on AMD EPYC 7763 verified the complete 1 GB result. The 30-second capture recorded
79,015 samples with no reported loss. Among 43,698 worker samples, 19,390 included
the publication wait and 15,470 included scheduler yield. These are inclusive
sample counts. The caller spent 24,955 of 26,596 samples in the projected read.

[Limiting optimistic waiting to one reader](https://github.com/skuirrels/Xsl3/actions/runs/52213580675)
on Linux with four logical processors on two cores reduced fork from 2,335.2 ms
[2,328.5–2,350.3] to 2,092.2 ms [1,947.2–2,110.3]. This was a Xeon 6975P-C.
All 60 outputs matched. On the 14-core Mac the same policy increased fork from
1,125.6 to 1,380.2 ms [1,373.0–1,392.9]. All 12 outputs matched. The universal
policy was rejected.

The narrower candidate limits optimistic waiting on Linux only when the logical
processor allowance could require sharing cores with two hardware threads per core.
Oversubscribed callers retain the original parking policy. This affects only the
initial wait before the same monitor and has no effect on demand, capacity or
worker count. Mac fork returned to 1,139.7 ms [1,138.5–1,206.9] against a paired
baseline of 1,164.0 ms and tree at 1,343.7 ms. All 12 outputs matched.

The [second Linux comparison](https://github.com/skuirrels/Xsl3/actions/runs/52214579324)
on Xeon 6973P-C verified all 60 outputs, but the fork median increased from 2,036.4
to 2,382.7 ms [2,123.0–2,431.8]. The Linux-only change was also rejected.
Both wait-policy controls are excluded from the PR.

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

## Static analysis

Debug and Release on 0cbddb7 and the private default-selection build each passed 1,000 reviewed posture and sweep cases and
155 reviewed diagnostics (153 matching static codes and two permitted results).
Both raw and reviewed inputs retained 66,643 expressions per configuration.
The original raw suites recorded 790 passes and 129 failures for posture and sweep
and 154 passes and one failure for diagnostics. The raw baselines are unchanged.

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
| system-property-012 | The stylesheet tests the [streaming feature claim](https://www.w3.org/TR/xslt-30/#streaming-feature), which was off in the experimental builds. The processor capability test passes with the default selection change. |

## Default-selection checks

With the initial default-selection changes at 0a4efbf, .NET 10 and .NET 8 unit tests passed 7,871 and 6,678 respectively in each of
Release and Debug with the proposed defaults. Both process overrides passed the
initial selection tests on both frameworks. The public guide's example preserved
namespaces, comments and Unicode on both.

In the local selection build based on 39d01f1, strict Release, Debug and the legacy API
with saved sampling all passed 2,697 of 2,712 cases (99.45%). None were skipped and
there were no unmatched expected error codes. All three audits verified 2,458 cases
with forward stylesheet sources and all 274 eligible initial executions. Debug ran
the compiler verifier on all 4,969 eligible compilations. The tree control recorded
2,695 passes, 17 failures and one unmatched expected error code. The only removal
from either known-failure list was the newly passing system-property-012.

| Stage | Strict pass / fail | Tree pass / fail | Required cases |
|---|---:|---:|---|
| S3 | 2,129 / 5 | 2,129 / 5 | Met |
| S4 | 227 / 4 | 226 / 5 | Met |
| S5 | 213 / 5 | 212 / 6 | Met |
| S6 | 54 / 1 | 54 / 1 | Met |

The five streamability extensions remain configurable. The exception sets above
include the documented schema profile and import choices. A streaming capability
claim does not imply every W3C test passes or that arbitrary accumulated data,
snapshots, individual values and secondary output fit the generated-input limits.

## Mixed source fallback correction

Independent review of 0a4efbf identified a runtime error with Fallback and a forward
override. A source document with two consuming selections failed at execution on
both .NET 8 and 10. The compiler now uses the original tree loop only when analysis
recorded a negative verdict and the user chose Fallback. A missing verdict retains
the guard. Strict still rejects the two consumers with XTSE3430.

The regression exercises two source documents through the public API. It checks
the combined result, closure of both resolver streams and actual forward execution
of the eligible sibling. The focused tests passed 317 on .NET 10 and 307 on .NET 8
in both Release and Debug. Each process override also passed 89 and 79 selection
and fallback cases respectively. CI runs both overrides.
