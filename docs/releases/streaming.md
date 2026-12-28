# Xsl3 streaming update

Newly compiled stylesheets can process XML as it arrives when they request
streaming. Supply an XML reader to `XslCompiledTransform.Transform` or
`Xslt30Transformer.ApplyTemplates`. Ordinary stylesheets keep their tree path.
The processor reports `yes` for `xsl:supports-streaming`.

Strict remains the default static policy. To opt out of forward execution, set
`XsltSettings.StreamedExecution = false` before compiling. Saved stylesheets
keep their compiled selection and fork capacity. Recompile with matching
versions of Xsl3, Xsl3.Build and Xsl3.Cli to pick up the new defaults.

The fork input buffer now holds up to 512 logical events, previously 64.
Large individual nodes, explicit copies and result buffering still cost memory.
End-of-input totals cannot be emitted until the source is exhausted. See the
[guide](../getting-started.md#streaming-xml) and [migration notes](../migration.md#streaming-after-1322).

The [qualification report](../plan/p7-production-evidence.md) includes the raw
comparison data and the 15 retained strict-suite failures. The benchmarks show
large reductions in peak process memory on the canonical inputs. Fork timing
varies across hosts and can exceed the time for a tree transform.
