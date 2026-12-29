# P7 agent handoff

## Phase 7 closed on 29 December 2026

[Xsl3 1.4.2](https://github.com/skuirrels/Xsl3/releases/tag/v1.4.2) completes Phase 7.
The [final Linux x64 qualification](p7-closeout.md) passed all seven throughput
targets and all 32 memory checks. The earlier fork misses below apply to
intermediate builds. No Phase 7 implementation or release is pending.

- Since 1.4.0, newly compiled stylesheets that request streaming use forward
  execution for eligible Strict inputs through both public APIs. Ordinary
  stylesheets and existing trees keep tree execution. To opt out, set
  `XsltSettings.StreamedExecution = false` before compilation. See the
  [example](../getting-started.md#streaming-xml).
- [PR #78](https://github.com/skuirrels/Xsl3/pull/78) closed without merging.
  The released policy has no automatic input-size threshold.
- Keep the [original gates](p7-completion.md#requirements-and-evidence) for
  future streaming changes. The [strict audit](p7-production-evidence.md#default-selection-checks)
  records 15 known failures. Fork timing varies by host and its cumulative
  allocations can exceed tree execution even with lower peak memory.
  Use a reproducible workload to investigate any future regression.

## 1.4.2 projected fork and streaming attributes

The [original qualification](https://github.com/skuirrels/Xsl3/actions/runs/52387713918)
of `1cbc40d` passed the memory checks and six throughput targets. Fork
missed parity with tree. The combined runtime at `97a0ded` lets a pair of
projected workers claim a range of events and release their references as
they read. Detachment clears even the unread part of a claimed range.
See the [fork comparison](../performance.md#projected-fork-on-100-mb-inputs)
and [PR #80](https://github.com/skuirrels/Xsl3/pull/80) for qualification.
The [qualification of `5ebace2`](https://github.com/skuirrels/Xsl3/actions/runs/52402396435)
passed both memory checks but missed 100 MB fork parity by 3.7%. The
[smaller nodes](../performance.md#smaller-streaming-nodes-in-142) in the
released build move optional metadata off the common node path.
[Qualification of `9a2b402`](https://github.com/skuirrels/Xsl3/actions/runs/52477208794)
recorded a 100 MB fork stream/tree ratio of 0.854.

[Paired measurements](../performance.md#streaming-allocations-in-142) compare
1.4.1 with `97a0ded` and retain the initial `de2d48c` results.
A private shallow copy can reuse one cleared attribute array. The caller's root, active descendants and general navigation keep
their existing ownership. Streaming eligibility, fork settings and the
original Linux x64 memory and throughput gates are unchanged.

## 1.4.1 streaming allocations

The [shallow-copy measurements](../performance.md#streaming-allocations-in-141)
compare the 1.4.0 runtime with `0785f5a`, including the review fix for
metadata retention in skipped or merged text. See [PR #79](https://github.com/skuirrels/Xsl3/pull/79)
for qualification results from the original Linux x64 gates.
The separate fork size threshold is excluded. Fork timing remains host-dependent.

## 1.4.0 qualification complete

See the [new measurements and failure reassessment](p7-production-evidence.md).
[PR #76](https://github.com/skuirrels/Xsl3/pull/76) enables streaming and uses forward execution by default for eligible Strict input.
It preserves all original acceptance thresholds. The [reviewed engine run](https://github.com/skuirrels/Xsl3/actions/runs/52217979625)
passed 32 memory and seven throughput targets. Fork has host-dependent timing.
Two alternative waiting policies failed to improve reliably and are excluded. The 1.3.22 tag
uses experimental opt-in. Earlier entries below describe historical revisions.

**1.3.2 checkpoint:** [PR #40](https://github.com/skuirrels/Xsl3/pull/40) shipped the integrated
runtime work in an experimental release with the 1.3.1 execution policy and 64-event default.
The pre-checkpoint integration head `70f36563c8a50550bc21f37671c96d4f6f27dfc2` is preserved on
[`feature/p7-full-qualification`](https://github.com/skuirrels/Xsl3/tree/feature/p7-full-qualification).
The default forward-selection and 256-event proposals in the historical entries below apply to
that saved head. Supported streaming still requires the original memory and throughput gates.
See the [checkpoint release notes](../releases/1.3.2.md).

## Historical qualification status, 24 November 2026

Streaming in v1.3.4 is experimental and opt-in. Tree execution is the
default and `supports-streaming` is `no`. Full qualification requires all 32 original memory
budgets, all 126 benchmark observations with matching fingerprints, and all seven original
100 MB streaming medians at or below their tree medians. [v1.3.4 release notes](../releases/1.3.4.md)

The timed Linux run profiled tree and streaming modes for identity and source-document with the
v1.3.4 engine. All four captures matched
the original fingerprints, recorded zero lost events, and accounted for all 17,028 in-window CPU
samples. The uninstrumented streaming medians were 268.31 ms slower for identity and 324.41 ms
slower for source-document. The report identifies no single runtime change with a credible path to
closing both gaps. [Timed Linux run](https://github.com/skuirrels/Xsl3/actions/runs/44184167239) · [Profiling report](https://github.com/skuirrels/Xsl3/blob/62149b94b97854cf57038c8f1d2bf102e3125cae/docs/plan/p7-timed-linux-profile.md)

The 23 and 24 November acceptance runs both used v1.3.4 (`915ad88`). Each passed the push and
nightly memory matrices and completed all 126 benchmark observations with valid outputs. Four of
seven throughput targets passed in each run. [23 November acceptance](https://github.com/skuirrels/Xsl3/actions/runs/45104516152) · [24 November acceptance](https://github.com/skuirrels/Xsl3/actions/runs/45317638358)

| Remaining blocker | 23 November stream/tree | 24 November stream/tree | Original limit |
| --- | ---: | ---: | ---: |
| Identity | 1.051× | 1.053× | ≤1.0× |
| Source-document | 1.034× | 1.060× | ≤1.0× |
| Fork | 1.353× | 1.461× | ≤1.0× |

The ratios describe each run on its own host. Resume optimization when there is a concrete proposed
runtime change with a measurable effect on one of the remaining blockers.

## Qualification history

These dated entries describe the state at the time of each investigation.

**Integration work, 6 November 2026:** `feature/p7-integrated-qualification` now incorporates
the qualified [current-event stack runtime and retry contracts](p7-current-event-stack.md) from `1ef7c32`.
The Linux comparison is terminal and audited; all 60 outputs verify and identity improves 3.99%
with separated ranges. Full local unit qualification and hosted CI must now verify the integrated
source. The diagnostic workflow/reporting changes are excluded. PR #40 remains draft; the original
memory/throughput results below are for predecessor `a4f7301`, not this new source.

**Original integration gates and instruction diagnostic audited, 6 November 2026:**
[42173435783](https://github.com/skuirrels/Xsl3/actions/runs/42173435783) is terminal. Its
[complete original audit](p7-integrated-original-acceptance.md) verifies **32/32 memory budgets,
96 memory outputs and all 126 throughput observations** on `a4f7301`. Four of seven targets pass;
identity **1.180101**, fork **1.516701** and source-document **1.144763** still fail their stream/tree
median requirements. Merge now passes at **0.987935**. Separate cohorts are not paired speedup
comparisons; do not retry unchanged source for favorable medians. Every original requirement remains.

`feature/p7-source-instructions` retains the completed [same-child instruction audit](p7-source-instructions.md)
from successful run 42179533851. All 26,315 CPU samples are conserved; all 1,305 direct `ReadNextCore`
samples map to instruction starts in that child's emitted method. The largest block (213 samples)
checks/removes the open-stack top. The next investigation is using current-event state to avoid
unnecessary stack lookups while retaining the existing frame-removal boundary. The rejected linked
stack and method-splitting controls remain excluded. Sample counts do not establish an elapsed-time
gain. Runtime/tests and canonical consumers remain `a4f7301`; full Debug qualification is complete.
All four jobs in integration CI 42175873435 now pass on documentation head `4024e19`; its runtime,
tests and consumers are unchanged from `a4f7301`. The independent artifact audit remains scoped to
the earlier `a4f7301` run. PR #40 remains draft.
Earlier entries below retain their dated scope and do not override this current state.

**Current source-event control, 6 November 2026:** `feature/p7-current-event-stack` isolates
[a current-event guard before stack cleanup](p7-current-event-stack.md). Review found and corrected
a reader-failure/retry defect in the initial control; the new cases pass the baseline, fail that
withdrawn runtime and pass the correction on both frameworks. The corrected affected contracts
and serial paired timing are complete under `/private/tmp/xsl3-p7-current-event-stack-corrected-20261106/`.
Session `75871` is terminal and successful: **15,834 checks and all 60 original paired outputs**
verify, including frozen binaries and tracked PDB sources. Identity's local median is 0.63% lower
with separated ranges; all other ranges overlap, including accumulator's 1.18% higher median.
[Linux comparison 42192860169](https://github.com/skuirrels/Xsl3/actions/runs/42192860169) is now terminal
and independently audited: all 60 observations, 409 runtime sources per engine and 14 consumer
sources verify. Identity improves **3.99%**, with separated ranges; other ranges overlap, including
source-document's **0.52% higher** median. The repeated identity result justifies integration for
full compatibility qualification. Keep PR #40 draft: all three identity/fork/source-document targets
still fail in this diagnostic, and no original final-source gate or release pass is established.

**Paired CPU diagnostic and Debug qualification complete, 6 November 2026:**
`feature/p7-tree-stream-cpu` retains [the same-host capture](p7-tree-stream-cpu.md) from terminal
successful run 42176230838, controller `1364f77` / runtime source `a4f7301`. Both original 1 GB
outputs, retained binaries and 409/14 tracked PDB sources verify; stream/tree traces contain
26,388 /28,704 CPU samples with zero lost events. Full-stack counts are conserved. Their different
collection windows prohibit an elapsed-time or removable-CPU-share claim. The next source
investigation is the hot instruction regions in `StreamedDocument.ReadNextCore`; do not repeat
closed cache/header controls without new evidence. The rejected runtime experiments remain excluded.

Full Debug integration session 60509 is also terminal and successful: **14,093 checks** (7,637 .NET 10,
6,456 .NET 8), every row and frozen binary audited, 409 runtime /200 test PDB sources per framework.
The [qualification record](p7-integrated-qualification.md) contains the exact source and evidence.
Integration docs are pushed at `4024e19`; CI 42175873435 remains live on that documentation head.
The original throughput run 42173435783 remains live; both of its memory matrices are independently
verified at **32/32 budgets and 96 valid outputs**. Do not restart either active run. Current runtime,
tests and benchmark consumers remain `a4f7301`; supported streaming, merge and release remain unproven.

**Current integration checkout, 6 November 2026:** the rejected navigator runtime and tests are
excluded. Its complete evidence and the current CI/push-memory audits are carried into the
integration documentation. Full Debug units now run on unchanged `a4f7301` source, session 60509,
with evidence under `/private/tmp/xsl3-p7-integrated-debug-20261106/`. Both framework suites and
source/binary audits must finish. Both original memory matrices in 42173435783 pass their independent artifact audits: **32/32
budgets, 96 valid outputs**, with maximum absolute RSS 17,498,112 bytes (push) and 32,305,152
(nightly). The original throughput job remains live. See the [current gate record](p7-integrated-original-acceptance.md).
No supported-streaming or release claim follows from memory qualification alone.

**Navigator node-kind control closed without adoption, 6 November 2026:**
The [complete navigator record](p7-navigator-node-kind.md) retains runtime/test `81e084f`, all
28,218 full Release/Debug checks, 32 passing baseline controls and 60 independently audited
canonical observations. Every timing range overlaps; identity is slightly slower. No Linux repeat
or integration adoption is justified. All local qualification processes are terminal, including
session 57323. The experiment remains on `feature/p7-navigator-node-kind`; PR #40 is unchanged.
The original integration run 42173435783 has passed its push memory job; nightly memory and
throughput remain active. Its [push artifact audit](p7-integrated-original-acceptance.md) verifies all 48 observations and
16 budgets, with maximum absolute RSS 17,498,112 bytes. Earlier entries below are dated history.


**Original integration gates running, 6 November 2026:**
[42173435783](https://github.com/skuirrels/Xsl3/actions/runs/42173435783) runs both original
16-workload memory matrices and all 126 throughput observations on immutable `a4f7301`, after its
ordinary CI and full artifact audit passed. All diagnostic switches are off. Before dispatch, no
streaming workflow was queued or running; the actual new head and all three acceptance jobs verify.
Source/controllers and executable audits are under `/private/tmp/xsl3-p7-integrated-original-20261106/`.
Recheck this same live run; do not restart it. This source includes the accepted merge improvement
but neither the rejected attribute-cache change nor the active navigator experiment below.
All outcomes are pending; the historical three-of-seven result is not a result for this head.


**Navigator node-kind control started, 6 November 2026:** `feature/p7-navigator-node-kind`
starts from documentation head `bb50e62` with integration runtime `a4f7301`. The
[navigator control record](p7-navigator-node-kind.md) identifies 426 direct getter samples and
verifies that the profiled navigator source exactly matches the baseline. Eight corrected focused
cases pass on each framework; initial header-only rebinding failures reproduce on the baseline and
are retained. Full warning-as-error Release/Debug validation, baseline controls and the original
60-observation comparison run sequentially under `/private/tmp/xsl3-p7-navigator-node-kind-20261106/`.
No gain or adoption is established. The rejected attribute-cache runtime/test are excluded.
Integration CI 42167378456 passed all four jobs on remote/PR head `a4f7301`; the full
[current-source artifact audit](p7-integrated-evidence-review.md) verifies 7,637/6,456 Release units
per host, 80 named merge cases, 60 dispatch-position cases, unchanged strict inventories and all
4,968 eligible Debug verifications. The run is terminal; do not restart it. Local integration `bb50e62`
contains only the completed cache/native-audit documentation and is not yet pushed. Full P7 remains active.


**Attribute-cache control closed without adoption, 6 November 2026:**
`feature/p7-attribute-first-text` retains [the control and complete audit](p7-attribute-first-text.md).
All 28,202 full Release/Debug checks and 16 baseline controls pass. The nullable-analysis correction
passes 16 focused warning-as-error checks, with identical method bodies/signatures in all four
engines and separately retained source/PDB cohorts. All 60 canonical paired observations validate,
but every stream range overlaps; identity is effectively unchanged. No Linux rerun or integration
adoption is justified. The runtime and test remain excluded from integration and PR #40.
Integration CI [42167378456](https://github.com/skuirrels/Xsl3/actions/runs/42167378456) remains
live on `a4f7301`. The [native and ordinary-performance artifacts](p7-integrated-evidence-review.md)
are independently audited: 48 native smoke observations, 1,728 saved-style checks, nine reader-bridge
checks and the ordinary micro gate pass. Platform jobs continue; do not restart them.
The next optimization must address the remaining identity/fork/source-document costs from new
source evidence. All original final-source gates and full-P7 release requirements remain active.

**Merge source-group control qualified for integration, 6 November 2026:** runtime/compiler
`370178a` passes 7,976 affected checks and a fresh 80-case baseline comparison. The expanded named
closure regression passes another 80 cases on each frozen engine; these are strengthened reruns,
not new distinct cases. QIL confirms unused source-group bindings are absent and named bindings
remain. All 60 local and 60 Linux observations independently verify. Merge improves 4.24% locally
and 3.93% on Linux with fully separated ranges; the Linux candidate stream/tree ratio is 0.987767.
Other ranges overlap; the higher fork median remains explicit. See the
[complete source-group record](p7-merge-source-groups.md), including the initial inconclusive
runtime-only variant and corrected compiler-capture defect. Linux run 42166241534 is terminal;
do not restart it. The change is incorporated into draft integration through `f308ab8`; fresh integration CI is required.
The original full qualification remains three-of-seven at its last complete run. Identity, fork
and source-document are the next optimization targets; final source still needs all original gates.
All four CI jobs for old integration `402cbed` passed. Its source-identical `32c845d` artifact audit
remains historical evidence; new integration CI must verify the changed source. PR #40 stays draft.

**Snapshot cursor control closed, 6 November 2026:** `feature/p7-snapshot-cursor` retains the
[implementation and complete audit](p7-snapshot-cursor.md) without adoption. All 7,976 affected
checks and 80 additional forced-compact checks pass; 160 baseline positive controls also pass.
Forced noncompact mode reproduces the same 80 provenance failures per runtime; those failures
remain explicit and deferred. All 60 paired observations and original fingerprints verify, but
all timing ranges overlap, including merge's 1.76% lower median. Do not repeat or integrate this
control. Integration remains unchanged at `402cbed`; its live CI run is still 42159708129.
Next resolve the merge profile's framework symbols before selecting another optimization.
Replay is already conditional; its source does not justify a new unconditional-replay control.

**Merge profiling update, 6 November 2026:** `feature/p7-merge-snapshot-profile` preserves the
unchanged integration runtime at `402cbed`. The [audited Linux merge profile](p7-merge-snapshot-profile.md)
verifies original 1 GB outputs, source/binary hashes and 25,253 CPU samples with zero lost events.
Full-stack attribution separates snapshot source-reading costs from construction/traversal work.
The next bounded control is a single-cursor snapshot subtree walk; implementation and qualification
are still outstanding. The [serialization annotation control](p7-serialization-annotations.md) at
`be9ba9e` is closed without adoption: 7,698 affected checks and all 60 original-output comparisons
pass, but every timing range overlaps. Its runtime is excluded here. Integration CI 42159708129
remains live at the last check; performance and NativeAOT jobs passed, platform suites continue.
Recheck that same run before any replacement. All original full-P7 requirements remain active.

**Integration documentation refresh, 6 November 2026:** the integration branch now carries the fresh
`32c845d` CI audit and all three latest rejected-control records. Its runtime/tests/controllers remain
byte-identical to `32c845d`; none of the experimental code is adopted. Four original throughput targets
(identity, merge, fork, source-document), final-source qualification, supported claims, review/merge and
release remain outstanding. Preserve the original requirements and inspect any live CI run before
starting a replacement.

**Private fork cursor control closed without adoption, 6 November 2026:**
`feature/p7-confined-fork-cursor` retains the [recovered design, correction and complete audit](p7-confined-fork-cursor.md).
The historical fast path fails eight current prefix-release controls. The corrected path passes all
2,334 affected Release/Debug checks and 168 ownership/detachment checks across one/two/four CPUs.
All 60 canonical local observations, original fingerprints, frozen binaries and PDB sources verify,
but every candidate fork sample is slower than baseline; the median regresses 2.37%. No Linux rerun
is justified. Do not adopt either the delayed-cleanup historical version or this corrected control.
Integration and draft PR #40 remain at `32c845d`; all original Phase 7 requirements remain active.

**Built-in text dispatch control closed without adoption, 6 November 2026:**
`feature/p7-builtin-text-dispatch` retains the [compiler control and complete audit](p7-builtin-text-dispatch.md).
All 2,794 affected Release/Debug checks, 320 baseline semantic controls and 60 local observations pass;
local identity/source-document medians improve 1.64%/1.93% with nonoverlapping ranges. However,
[Linux 42156324228](https://github.com/skuirrels/Xsl3/actions/runs/42156324228), candidate `76174b9`
versus integration `32c845d`, does not reproduce a reliable benefit: all ranges overlap, identity's
median is 3.52% slower and both target ratios remain above one. All 60 Linux observations, original
fingerprints, binary hashes and 409 tracked PDB sources per engine verify. Do not integrate or repeat
this unchanged control. Integration and draft PR #40 remain at `32c845d`; full P7 is still active.
This branch also retains the fresh integration CI audit and fork-name-cache rejection below as docs only.

**Fork attribution update, 6 November 2026:** the unchanged integration source `32c845d` has a
new audited [framework-symbol fork diagnostic](p7-fork-name-lookup.md), run 42149213380.
The original 1 GB outputs, artifact/binary/source hashes and all sample counts verify. The isolated
`feature/p7-fork-name-cache` is **closed without adoption**. All 2,298 affected Release/Debug checks
and all 60 corrected local paired observations pass, but the local 6.48% fork gain does not reproduce
in [Linux comparison 42152035144](https://github.com/skuirrels/Xsl3/actions/runs/42152035144),
candidate `d571953` / baseline `32c845d`. All 60 Linux observations and source hashes verify;
fork's median is 0.28% slower, all five ranges overlap, and fork stream/tree remains 1.198992.
Do not integrate this cache or repeat its comparison without new evidence. The corrected null-argument
defect and all initial results are retained on its branch. Full Debug units for integration `32c845d` passed all 14,053
checks; raw results, frozen-binary checks and the final audit are under
`/private/tmp/xsl3-p7-integrated-debug-full-20261106/`. All four jobs in CI 42148343009 passed.
Both test artifacts are independently audited: full Release units pass 7,613/6,440 per platform,
all 60 hosted exact-dispatch cases pass, strict inventories remain 2,696/16/0, all 4,968 eligible Debug
verifications complete, and reviewed S1/S2 acceptance and stage accounting are unchanged. See the
[current-head evidence update](p7-integrated-evidence-review.md). These results do not replace original P7 performance qualification,
and no full-P7 completion or merge is claimed.

**Integrated evidence update, 6 November 2026:** all four jobs in
[CI 42141508372](https://github.com/skuirrels/Xsl3/actions/runs/42141508372) passed on `6c24a92`.
The [current evidence review](p7-integrated-evidence-review.md) independently rechecks strict inventories,
4,968 actual Debug verifications, all 66,643 S1 expressions and reviewed S1/S2 acceptance, and maps
199 passing test methods to the 116 original obligation entries. The new test-only S4-29 contract observes
unchanged physical reader positions across next-match dispatch; all 40 new cases pass in Release/Debug
(257 checks with related Debug coverage). Runtime is unchanged; the new test head still needs hosted CI.

The [current-mode control](https://github.com/skuirrels/Xsl3/blob/feature/p7-current-mode-lowering/docs/plan/p7-current-mode-lowering.md)
at `2401775` and [fork value-event control](https://github.com/skuirrels/Xsl3/blob/feature/p7-fork-value-events/docs/plan/p7-fork-value-events.md)
at `e0ad958` are closed without adoption: their paired timing ranges overlap. Do not repeat or integrate
those controls. Four original throughput targets remain unresolved (identity, merge, fork, source-document).
Final-source original memory/throughput qualification, supported claims, review/merge and release remain required.

**Integrated qualification preparation, 6 November 2026:** `feature/p7-integrated-qualification`
combines the public-selection head `5645098` with corrected-discard controller `18fc9a5`
(runtime `a8d322a`, 256-event default). It includes merged PRs #34–38 and excludes all rejected
runtime controls. Hosted CI passed at `6c24a92`; original final-source qualification remains incomplete.
See [the integration record](p7-integrated-qualification.md). Full P7 remains active; no release claim.

The isolated short-polling control is closed after its 100 MB and 1 GB Linux comparisons; overlapping
fork ranges and other-workload regressions do not justify adoption. The tail-call control is also closed
without useful timing benefit. Lazy frame headers completed all 60 Linux observations in
[42136785894](https://github.com/skuirrels/Xsl3/actions/runs/42136785894), with verified binaries,
409 tracked PDB source hashes per engine and original outputs, but all timing ranges overlap.
It is closed without adoption. Their branches retain the source, audit records and decisions.
The earlier descriptions below are dated investigation history, not current approval to merge them.


Public-selection head `5645098` now passes all four jobs in
[CI 42133700130](https://github.com/skuirrels/Xsl3/actions/runs/42133700130). Draft PR #39 remains
unmerged under the full-P7 boundary. Combined candidate `409068e` passes 18,260 affected Release/Debug checks across .NET 8/10, with
every result, source hash and all four engine/test binary sets retained. Its own hosted CI has since passed at `6c24a92`; original
final-source qualification remains required. The [CPU stack-region audit](p7-cpu-stack-regions.md) preserves all original
samples while separating output-oracle work; it does not change a gate or establish a runtime gain.


**Public integration preparation, 6 November:** `feature/p7-public-streaming-selection` starts from
merged main `f453216` and prepares the original public Strict/Fallback execution requirement. It
excludes all unadopted performance controls and retains `supports-streaming=no`. Six public/saved
contracts fail on the unchanged policy; the candidate passes all 966 focused Release/Debug checks,
including actual representation and physical read boundaries. Full local unit compatibility also passes:
27,798 checks across Release/Debug and .NET 8/10, with matching source and engine hashes. Draft PR #39
has passed all four hosted CI jobs on `c889023` in
[42127805496](https://github.com/skuirrels/Xsl3/actions/runs/42127805496).
See [the selection record](p7-public-streaming-selection.md). It must not merge or claim release
readiness until final integrated source passes every original gate.

Separate performance evidence: corrected discard `a8d322a` now passes both original memory matrices
in [42123882563](https://github.com/skuirrels/Xsl3/actions/runs/42123882563): 32 budgets and 96 outputs,
independently audited; maximum nightly RSS 32,309,248 bytes. Its full throughput is now complete:
all 126 observations validate, with 409 tracked PDB source hashes matching, but only 3/7 targets pass.
Stream/tree medians at 100 MB are identity 1.064619, adjacent 0.745620, accumulator 0.861578,
iterate 0.798460, merge 1.052924, fork 1.447580 and source-document 1.066196. Do not infer a
before/after effect from separate hosts. The 60-observation paired Linux comparison completed at
[42131056101](https://github.com/skuirrels/Xsl3/actions/runs/42131056101), candidate `9fbd8e1`
(runtime identical to `a8d322a`) versus `deed3c1`, including merge and four other workloads.
All observations and 409 tracked PDB source hashes per engine verify. Fork's streaming median falls
from 3,218.088 to 2,755.886 ms (14.4%); every candidate fork sample is below every baseline sample.
Other workload ranges overlap, with no meaningful winner. The candidate fork stream/tree ratio is
still 1.132795. This establishes a useful discard improvement, not original throughput acceptance.

The isolated `feature/p7-discard-short-poll` control reapplies only bounded short polling to this
corrected-discard foundation. It passes 5,868 affected Release/Debug .NET 8/10 checks and 150 one/two-CPU
caller/tee/prong checks. All 60 local paired observations and source hashes validate, but the 2.1%
lower fork median has overlapping ranges; no local timing benefit or adoption is established.
The fresh target-platform wait profile below justifies one paired Linux comparison at
[42133558420](https://github.com/skuirrels/Xsl3/actions/runs/42133558420), baseline `a8d322a`, candidate
`a6f018a` (runtime `225260f`). The original one-millisecond wait bound, spare-processor guard, capacity,
payload reclamation and demand-driven source reads are unchanged. The comparison is running; no
full qualification rerun is justified yet. See the
[isolated control record](https://github.com/skuirrels/Xsl3/blob/feature/p7-discard-short-poll/docs/plan/p7-discard-short-poll.md).

The linked ancestor-stack control `7b24202` is rejected after the paired Linux diagnostic
[42126416005](https://github.com/skuirrels/Xsl3/actions/runs/42126416005): all 48 outputs and 409 source
hashes per variant verify, but timing is mixed. Fork's 8.2% lower median has overlapping ranges;
accumulator and source-document regress. Do not merge that control. Raw evidence and executable audit
are under `/private/tmp/xsl3-p7-linked-source-stack-linux-20261105/`.

A fresh Linux fork CPU diagnostic completed at
[42129815135](https://github.com/skuirrels/Xsl3/actions/runs/42129815135), using corrected discard
`a8d322a` and controller `5db06fb`. The original 1 GB output, actual 4 GiB heap guard, ordinary
ReadyToRun policy, artifact digest, four retained binary hashes and 409 tracked PDB sources verify.
It records 71,109 kernel CPU samples and zero lost events; 11,254 leaves are `ThreadNative_SpinWait`,
but most of those lack an unwound engine caller. Scheduler/yield stacks do resolve to publication
waits and the caller pump. Sample shares are not removable elapsed time. The artifact does not retain
the 24 dependency binaries whose hashes the report lists; no independent hash verification of those
files is claimed. Evidence and executable audit: `/private/tmp/xsl3-p7-fork-cpu-discard-20261105/`.

PR #38 is merged as `8bdec4c` after all four jobs passed at its unchanged `7ea0190` head in
[42123616078](https://github.com/skuirrels/Xsl3/actions/runs/42123616078), with no open review threads.
The public-selection branch now incorporates that test-only increment. Both dedicated Debug CI steps
and both contract suites are preserved. Combined head `9f0fed3` passes all 1,318 selected Release/Debug
checks across .NET 8/10, including every hidden-grounding, fork-retention and optimizer/verifier case.
The preceding `c889023` CI completed successfully before pushing the reconciled head; no live
compatibility job was cancelled. The combined head still requires its own CI.

**Merged contract increments:** [PR #37](https://github.com/skuirrels/Xsl3/pull/37) passed all four
jobs in [42113850460](https://github.com/skuirrels/Xsl3/actions/runs/42113850460) and merged as `f453216`.
Its [S6-11/12 payload-retention contracts](p7-fork-group-retention.md) and PR #38's
[S3-27 hidden-grounding contracts](p7-hidden-grounding-contracts.md) are both on main.

Separate runtime candidates remain unaccepted. The 256-event `deed3c1` passes both memory matrices
and four throughput targets; identity, fork and source-document fail. The 4,096-event `aebb3a2`
also passes four throughput targets but fails push memory at 22,941,696 bytes against 20,971,520.
The initial discard `fb6d4cd` failed source-position contracts and its qualification was cancelled;
corrected `a8d322a` passes all 5,536 affected Release/Debug checks, with hosted results above.
The source-dispatch control `3793df5` remains rejected. No performance control is part of PR #39.



**Full objective resumed, 5 November 2026:** the owner instructed “continue with phase 7 until it's complete”.
Start from merged main `a5e89ac` or a verified descendant. PRs #34–36 have merged
[S3-25 verifier coverage](p7-verifier-coverage.md), [S5-14 group read positions](p7-group-read-positions.md)
and [S3-04 retained managed bytes](p7-retained-memory-contracts.md). All original acceptance gates remain
required, including the five outstanding throughput targets. Earlier pause and bounded-stop instructions below
are historical and no longer limit the active objective.

The completed predecessor [S3-04 retained-memory increment](p7-retained-memory-contracts.md) is on
`feature/p7-retained-memory-contracts`, based on grouping head `051c58d`. Local managed-byte and negative
controls passed; its own hosted CI is still required. No runtime optimization has been adopted in these
three contract increments. Fork throughput profiling is next, alongside remaining internal-grounding and
fork-retention evidence.

**Throughput investigation:** the [tee reclamation control](p7-tee-reclamation-experiment.md) at `ce42373`
is rejected and remains only on `feature/p7-tee-reclamation`: all 693 affected Release checks passed after
a wake-ordering correction, but twelve valid paired local observations showed only 0.55% improvement
with overlapping ranges. Do not merge that branch. `feature/p7-producer-allocation` starts again from
validated contract head `78815e8`. Fresh
[allocation evidence and the candidate boundary](p7-producer-allocation.md) identify producer `Node`
frames as 12.84 GB of sampled allocations. An isolated compact producer is now under qualification;
its runtime changes have not yet passed the original hosted acceptance gates or been adopted into main.
Both producer variants pass the affected contracts, and the first removes producer `Node` allocation
ticks, but twelve paired observations per variant show no conclusive throughput benefit. The direct
metadata variant passes 1,588 affected Release/Debug checks. Keep both controls unadopted; next profile
consumer-frame and per-item output costs rather than claiming allocation reduction closes performance.
[PR #34](https://github.com/skuirrels/Xsl3/pull/34) passed all four required jobs in run `42094356435`
and merged at `66e078d`. [PR #35](https://github.com/skuirrels/Xsl3/pull/35) is retargeted to main;
it passed all four jobs in run `42095292062` and merged at `9a75be4`.
[PR #36](https://github.com/skuirrels/Xsl3/pull/36) passed all four jobs in run `42096941959`
and merged at `a5e89ac`. All three contract increments are merged; full P7 remains incomplete.

**Next isolated runtime control:** [simple-content value state](p7-simple-content-state.md) is on
`feature/p7-simple-content-value-state`, based on `78815e8` and excluding both unaccepted producer
variants. It removes the per-constructor heap wrapper from newly generated IL while keeping the old
saved-style runtime API and a shared state machine. All 1,346 affected Release/Debug checks and all
36 paired output observations passed, but the elapsed-time benefit remains inconclusive. It is not
promoted to a PR. The producer controls remain preserved on their own branch. Next obtain Linux
kernel CPU samples: the old sampled-thread-time trace classifies waits and GC polling as `Managed`,
so filtering that label does not establish CPU cost. Original acceptance gates remain unchanged.

**Current investigation:** `feature/p7-linux-cpu-profile` starts from merged main `a5e89ac`, with the
same runtime and benchmark sources as contract head `78815e8`. The opt-in
[Linux CPU diagnostic](p7-linux-cpu-profile.md) captures kernel CPU and context-switch events for one
canonical fork child. It excludes all three unaccepted runtime controls. A trace is useful only after
checking actual CPU event coverage and symbols; a successful capture does not satisfy throughput gates.
Runs `42105701535` and `42106401936` completed successfully. The latter has managed symbols and
70,016 kernel CPU samples with zero reported loss; `eng/StreamingCpuReport` reproduces the analysis.
The [early-parking wait control](p7-fork-wait-budget.md) at `91bd422` passed 1,786 contracts but clearly
regressed paired elapsed time and remains rejected on its own branch. Do not merge it. The current
profiling branch retains merged runtime behavior. Next investigate source-production overlap while
preserving the original capacity, demand, read-order and cancellation contracts; do not repeat the
rejected short-wait, no-yield or short-poll controls recorded in the completion history.

**Demand review and configuration investigation:** the [speculative refill control](p7-fork-production-overlap.md)
at `1b2ef47` gains about 19.6% locally but violates the original no-read-ahead-without-demand contract,
and is rejected. Its new negative control passes on the unchanged runtime. Current branch
`feature/p7-fork-buffer-policy` retains only that demand regression and
[public buffer-setting diagnostics](p7-fork-buffer-policy.md). All 24 local observations validate output;
256 configured events gains about 8.0% over 64, with diminishing gains at larger sizes. Every local ratio
still exceeds one. Hosted run `42109352467` also validates all 24 outputs; 4,096 events reduces the
fork streaming median by 27.9%, but its stream/tree ratio remains 1.255375. The default remains 64;
no capacity policy is adopted without the original memory and compatibility checks. Independent
identity/accumulator CPU runs `42109632792` / `42109637672` validate both 1 GB outputs and provide
26,875 / 25,889 CPU samples without reported loss. Source construction is a shared cost; underlying
parser frames remain partly unresolved. See the linked CPU evidence before choosing a runtime control.

**Current candidate:** `feature/p7-fork-capacity-qualification` independently raises the public default
from 64 to 4,096 logical events, based on the hosted comparison above. It starts at `42d2329` and
excludes every rejected runtime control. Explicit settings and old saved constants remain unchanged.
See [qualification criteria](p7-fork-capacity-qualification.md); the original memory/throughput gates
are required. The source-dispatch extraction at `3793df5` on `feature/p7-source-dispatch` is rejected:
3,141 Release contracts and 48 paired outputs pass, but it establishes no convincing timing gain.
Do not merge that control.

**Earlier bounded continuation, 5 November 2026:** the current published release is 1.3.0 at `f9708eb`.
Phase A accounting, the union-analysis correction, the extension setting and optimizer/function
evidence have shipped. The current bounded follow-up is [PR #33](https://github.com/skuirrels/Xsl3/pull/33):
forward-entry evidence and the HTTP-URI probe qualification. Read [phase A](p7-phase-a.md) and
[its review record](p7-forward-evidence-review.md) for current scope and remaining limitations.
The 1.1.7 baseline and historical release evidence below remain available; the earlier pause no longer
applies to this owner-authorized bounded continuation. Full P7 and supported streaming remain incomplete.

Verified 1 November 2026. The owner requested a stopping point and release of completed work.
The bounded runtime correctness and allocation checkpoint is closed and published as **1.1.7**.
Further P7 implementation was paused here. On 1 November 2026 the owner resumed it in bounded phases:
a fresh baseline of 1.1.7, then phase A (S3–S6 acceptance accounting); see [phase A](p7-phase-a.md).
Do not resume the earlier open-ended goal. Full streaming remains experimental and unsupported; `supports-streaming` is `no`.

## Historical 1.1.7 baseline

- Start future work from `v1.1.7`, commit `b0bf3bb3464e319048c230191577f86c326b5cdb`, or a
  newly verified descendant of main. [PR #27](https://github.com/skuirrels/Xsl3/pull/27) is merged.
  Its reviewed source `c9c622b677192bb2cf7caf619ce5494e6db51b62` has the same tree as the merge.
- [GitHub release](https://github.com/skuirrels/Xsl3/releases/tag/v1.1.7) is public with three
  coordinated packages, runtime symbols and `SHA256SUMS`. Public NuGet versions are
  [Xsl3](https://www.nuget.org/packages/Xsl3/1.1.7),
  [Xsl3.Build](https://www.nuget.org/packages/Xsl3.Build/1.1.7) and
  [Xsl3.Cli](https://www.nuget.org/packages/Xsl3.Cli/1.1.7).
- Default execution remains tree-based. `Streamability = Strict` selects static checking, not
  experimental forward execution. `XSL3_STREAM_STRICT=1` is a development opt-in; saved styles
  retain their recorded execution mode. Both public APIs and saved/native consumers remain covered.
- The released scope and exclusions are in [the checkpoint](p7-runtime-checkpoint.md),
  [release notes](../releases/1.1.7.md), [changelog](../../CHANGELOG.md) and [migration notes](../migration.md).

The release was prepared in `/Users/tyomidi/Source/Xsl3` on `feature/p7-completion` at the reviewed
source; the handoff documentation was added afterward. Do not assume the active branch is main. Preserve unrelated untracked
`docs/.DS_Store`, `eng/__pycache__/` and `eng/tests/__pycache__/`. Inspect status and refs before
changing branches. The older `p7-native-initialization` worktree is not the released baseline.

## 1.1.7 release verification

| Evidence | Result |
|---|---|
| [PR CI 41348273376](https://github.com/skuirrels/Xsl3/actions/runs/41348273376) | Linux, Windows, NativeAOT and ordinary performance all passed |
| [Main CI 41351971235](https://github.com/skuirrels/Xsl3/actions/runs/41351971235) | Linux, Windows and NativeAOT passed; performance skipped by push condition |
| [Tagged release 41352001262](https://github.com/skuirrels/Xsl3/actions/runs/41352001262) | Build, tests, pack and NuGet publication passed after owner deployment review |
| Public package identity | All three versions and repository commits verified; ZIP payload entries matched hosted packages, excluding NuGet's added signature |
| Fresh public package consumers | Isolated .NET 8/10, both public APIs, Xsl3.Build saved styles, secondary results, Strict/Fallback, CLI tool and real NativeAOT passed |
| Public saved-style contracts | Original bare-variable fixtures: 192 .NET 8 + 192 .NET 10 + 192 NativeAOT = 576 passed |
| Full local unit suites recorded before release | Release and Debug each: 7,339 .NET 10 / 6,229 .NET 8; 27,136 total, no failures or skips |

These are release compatibility checks. Ordinary CI success does not satisfy the separate experimental
streaming memory or throughput gates. Recheck live CI and package state before making a later release claim.
NuGet environment approval is reserved for the owner by the release workflow; do not self-approve it.

## Historical work remaining at 1.1.7

Read the original [streaming plan](p7-streaming.md), the requirements table in
[P7 completion](p7-completion.md#requirements-and-evidence), and
[runtime contracts](p7-runtime-contracts.md). Older progress entries are historical evidence about
their named commits, not current completion claims.

1. Finish S3–S6 acceptance accounting: forward runtime, modes/functions, stateful constructs and fork
   ownership, cancellation, input/output lifetimes and actual buffer bounds. Reassess the strict runtime
   inventory from original inputs; its retained baseline is 2,695 pass / 16 fail / 1 not run.
2. Reverify S1/S2 against the reviewed 1,000-case / 155-case sets and retain the original raw inventories.
   Preserve the pinned suite, case population, fingerprints, error codes and independent oracles.
3. Pass the entire original 16-workload NativeAOT push matrix: **209,715,200 input bytes**,
   **20,971,520-byte absolute whole-process RSS**, with the actual managed-heap guard.
4. Pass the entire original nightly matrix: **2,147,483,648 input bytes**,
   **209,715,200-byte absolute RSS**, with its actual managed-heap guard.
5. Complete all **126** canonical benchmark observations (seven workloads, three decimal sizes,
   three rounds in each mode). All seven 100 MB streaming medians must be no greater than
   tree-plus-transform. Preserve the 4 GiB heap guard and actual first-output/input-consumption evidence.
6. Complete strict conformance, both public API paths, saved-style integration, compatibility and final
   reviewed-source qualification before changing any supported-streaming claim.

The checkpoint retains failures in merge, fork and source-document push RSS, plus throughput failures.
Exact ratios elsewhere belong to specific historical candidates/hosts; they are not measurements of
`v1.1.7`. The 1.1.7 tree lacked full P7 qualification. No startup subtraction,
disabled globalization, relaxed budget, omitted workload or altered expected output can establish a pass.

Private compositions such as `feature/p7-composed-compact` / `b2316fd` and `c7da793` were **not adopted**.
Local wins did not resolve all hosted failures. The final private combined benchmark was cancelled at
the owner's stop; partial output cannot qualify acceptance. Do not resume that run or cherry-pick its
experiments as if they had been released. Re-review and freshly qualify any proposed adoption.

## 1.1.7 evidence availability and reproduction

The ignored local `artifacts/` directory disappeared during release verification. The development log
still records historical paths and measurements, but those paths are not portable evidence and their
files may be absent. Some private refs, worktrees and raw controls may also be unavailable to another
agent. GitHub Actions artifacts have retention limits. If raw evidence cannot be recovered from a linked
run, state that gap and rerun the original check; do not reconstruct passing evidence from prose.

Release packages and checksums remain on the public GitHub release. Recovered public-package checks,
their logs and verifier scripts currently live at `/private/tmp/xsl3-release-1.1.7-recovery/` on the
release machine (`final-audit.json`, `consumers-public/`, `saved-public/`). This is temporary local
storage, not checked-in tooling or a portable prerequisite. The original full local unit logs were
lost; hosted CI is the durable linked verification, subject to GitHub retention.

Use checked-in tooling for new work, with fresh output directories and no competing heavy local jobs:

- [Process-probe instructions](../streaming-probe.md): publish with `eng/publish-stream-probe.sh`,
  then run `eng/streaming-gate.py` at both original size/limit pairs above. Use real NativeAOT;
  preserve full globalization. The internal Linux probe needs LLD and glibc 2.36+.
- [Benchmark instructions](../streaming-benchmark.md): `eng/streaming-benchmark.py`,
  `--sizes 1mb 100mb 1gb --rounds 3 --heap-limit 4294967296 --require-throughput-target`.
  Keep managed and NativeAOT cohorts separate; preserve all raw outcomes.
- [Runtime inventory instructions](p7-completion.md#runtime-inventory-gate-2026-10-29): the
  `strm` profile, explicit `XSL3_STREAM_STRICT=1`, exports and `eng/audit-streaming-runtime.py`.
  The pinned inventory is `p7-runtime-inventory.json`; do not regenerate it to hide regressions.
- [Ordinary CI](../../.github/workflows/ci.yml) and
  [experimental streaming workflow](../../.github/workflows/streaming-development.yml) are separate.
  The latter remains scheduled and its original acceptance may still fail. Its `source_ref` input
  selects diagnostic controls, not the ordinary acceptance checkout; inspect the workflow before dispatch.

For work after the current bounded phase A follow-up, first agree the next phase and its completion
criteria, then capture a fresh baseline on the intended immutable source. Do not restart open-ended optimization
solely because older entries say the full goal is active. Do not restart a live measurement because
an observation wait times out.
