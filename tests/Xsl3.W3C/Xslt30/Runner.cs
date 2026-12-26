// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System;
using CompilerErrorCollection = Xsl3.Xslt.CompilerErrorCollection;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;
using Xsl3.W3C.Qt3;
using Xsl3.XPath31;
using Xsl3.XPath31.Functions;
using Xsl3.Xdm;

namespace Xsl3.W3C.Xslt30;

/// <summary>
/// Runs xslt30-test cases through Xsl3's XslCompiledTransform and checks their assertions (see the suite's
/// runner/assert.xsl for their meaning). Serialization assertions inspect the declared output; tree assertions
/// inspect a cached annotated result tree. XPath assertions use Xsl3's XPath 3.1 engine with that tree as context.
/// </summary>
public sealed partial class Runner
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(30);

    // Conformance selects execution independently from static streamability analysis.
    // Preserve the original tree/strict profile protocol after the public execution
    // default changes, sharing the choice across modern, legacy and saved compilation.
    private static bool ForwardExecution => Environment.GetEnvironmentVariable("XSL3_STREAM_STRICT") == "1";

    // Preserve the actual exception for the separate exact static-diagnostic audit. Ordinary
    // conformance keeps its established assertion/error-code accounting.
    internal Action<TestCase, Exception?>? ExecutionCompleted { get; init; }

    private sealed record RunResult(string? Serialized, Exception? Error, IReadOnlyList<string> Messages)
    {
        public CompilerErrorCollection? CompilationErrors { get; init; }
        /// <summary>P7: analysis-only tests have no stylesheet or principal result.</summary>
        public IReadOnlyList<AssessedExpression>? StreamabilityResults { get; init; }

        public Dictionary<string, StringWriter> SecondaryResults { get; init; } = new();

        /// <summary>The raw result sequence, when the test takes it (an initial function's result): what $result is bound to.</summary>
        public IList<XPathItem>? Raw { get; init; }

        /// <summary>The URI of a secondary result: the base URI of its tree when it is parsed back.</summary>
        public string? BaseUri { get; init; }

        /// <summary>
        /// The principal result tree, replayed once into an annotated tree independently of serialization.
        /// </summary>
        public Func<XPathNavigator>? Tree { get; init; }

        /// <summary>P6: the schemas of the test's environments, for its assertions.</summary>
        public System.Xml.Schema.XmlSchemaSet? Schemas { get; init; }

    }

    // A stylesheet module and the modules it includes or imports, by their hrefs (for the initial template's search).
    // Tests run through the public 3.0 API (XsltCompiler, Xslt30Transformer); XSL3_W3C_API=0 runs them through
    // XslCompiledTransform's internal entry points instead, as the saved-assembly round trip (XSL3_W3C_SAVED) does.
    private static readonly bool s_api = Environment.GetEnvironmentVariable("XSL3_W3C_API") != "0";

    /// <summary>A test's values as the public API takes them.</summary>
    private sealed class ApiRun
    {
        public Dictionary<Xsl3.Xdm.QName, Xsl3.Xdm.XdmValue> Parameters { get; } = new();

        public Dictionary<Xsl3.Xdm.QName, Xsl3.Xdm.XdmValue> StaticParameters { get; } = new();

        public Dictionary<Xsl3.Xdm.QName, Xsl3.Xdm.XdmValue> TemplateParameters { get; } = new();

        public Dictionary<Xsl3.Xdm.QName, Xsl3.Xdm.XdmValue> TunnelParameters { get; } = new();

        public List<Xsl3.Xdm.XdmValue> FunctionArguments { get; } = new();
    }

    /// <summary>
    /// The test through the public API: compiled by XsltCompiler, run by an Xslt30Transformer from the entry point the
    /// test names (the settings <paramref name="entry"/> was given say which).
    /// </summary>
    private RunResult ExecuteApi(TestCase test, string stylesheet, XmlResolver resolver, XPathNavigator? input, TestEnvironment.Source? inputSource, XslCompiledTransform entry, ApiRun api,
        List<(string Name, string Version, Uri Location)> packages, List<string> messages, Dictionary<string, StringWriter> secondary)
    {
        var compiler = new XsltCompiler
        {
            Settings = new XsltSettings(enableDocumentFunction: true, enableScript: false)
            {
                StreamedExecution = ForwardExecution,
                EnableEvaluate = true,
                VersionMode = XsltVersionMode.BackwardsCompatible,
                EnableAssertions = !test.EffectiveDependencies.Any(d => d.Type == "enable_assertions" && !d.Satisfied),
                SchemaAware = TestEnvironment.SchemaAware,
                Schemas = SchemaSet(test.Environments.OfType<TestEnvironment>()),
            },
            StylesheetResolver = resolver,
        };
        foreach (var (name, value) in api.StaticParameters)
        {
            compiler.StaticParameters[name] = value;
        }
        foreach (var (name, version, location) in packages)
        {
            compiler.Packages.Add(name, version, location);
        }
        XsltExecutable executable;
        using (Xsl3.Streaming.StreamingExecutionCapture.ObserveStage(Xsl3.Streaming.StreamingExecutionCapture.Stage.Compilation))
            executable = stylesheet.Contains('#')
                ? compiler.Compile(new StringReader(XsltCompiler.IncludeWrapper(new Uri(stylesheet))))
                : compiler.Compile(new Uri(Path.GetFullPath(stylesheet)));
        Xslt30Transformer transformer = executable.CreateTransformer();
        transformer.SetStylesheetParameters(api.Parameters);
        transformer.MessageHandler = messages.Add;
        transformer.ResultDocumentHandler = uri => secondary[uri.OriginalString] = new Utf8StringWriter();
        transformer.DocumentResolver = resolver;
        if (Xsl3.Runtime.XmlQueryRuntime.BaseOutputUri is string baseOutput)
        {
            transformer.BaseOutputUri = new Uri(baseOutput);
        }
        Xsl3.Runtime.XmlQueryRuntime.ResultDocumentHandler = null; // the transformer's handler, per run
        Xsl3.Xdm.XdmNode? node = input == null ? null : new Xsl3.Xdm.XdmNode(input);
        transformer.GlobalContextItem = node;
        Xsl3.Xdm.QName? Name(XmlQualifiedName? name) => name == null ? null : new Xsl3.Xdm.QName(name.Namespace, name.Name);
        Xsl3.Xdm.QName? mode = entry.InitialMode is not { } m ? null : m.Name.Length > 0 ? Name(m) : Xslt30Transformer.UnnamedMode;
        var templateParameters = api.TemplateParameters.Count > 0 ? api.TemplateParameters : null;
        var tunnelParameters = api.TunnelParameters.Count > 0 ? api.TunnelParameters : null;

        // Templates are applied to the source document; with none, the API has no initial match selection to give.
        Xsl3.Xdm.XdmValue Selection() => node ?? throw new XsltDynamicException(new Xsl3.Xdm.QName("http://www.w3.org/2005/xqt-errors", "XTDE0044", "err"),
            "The transformation applies templates, but there is no initial match selection");
        bool forward = ForwardInitialSource(inputSource) && entry.InitialTemplate == null && entry.InitialFunction == null;
        XmlReader SourceReader() => OpenInitialSource(inputSource!, test);
        using var stylesheetStage = Xsl3.Streaming.StreamingExecutionCapture.ObserveStage(Xsl3.Streaming.StreamingExecutionCapture.Stage.Stylesheet);
        try
        {
            if (entry.RawResult)
            {
                using XmlReader? reader = forward ? SourceReader() : null;
                Xsl3.Xdm.XdmValue result = entry.InitialFunction is { } function ? transformer.CallFunction(Name(function)!, api.FunctionArguments.ToArray())
                    : entry.InitialTemplate is { } template ? transformer.CallTemplate(Name(template), templateParameters, tunnelParameters)
                    : reader != null ? transformer.ApplyTemplates(reader, mode, templateParameters, tunnelParameters)
                    : transformer.ApplyTemplates(Selection(), mode, templateParameters, tunnelParameters);
                IList<XPathItem> items = result.Items;
                string text = string.Join(" ", items.Select(i => i is XPathNavigator n ? n.OuterXml : i.Value));
                return new RunResult(text, null, messages) { SecondaryResults = secondary, Raw = items };
            }
            void Run(object destination)
            {
                using XmlReader? reader = forward ? SourceReader() : null;
                switch (destination)
                {
                    case Stream s when reader != null:
                        transformer.ApplyTemplates(reader, s, mode, templateParameters, tunnelParameters);
                        break;
                    case XmlWriter w when reader != null:
                        transformer.ApplyTemplates(reader, w, mode, templateParameters, tunnelParameters);
                        break;
                    case Stream s when entry.InitialTemplate is { } t:
                        transformer.CallTemplate(Name(t), s, templateParameters, tunnelParameters);
                        break;
                    case Stream s:
                        transformer.ApplyTemplates(Selection(), s, mode, templateParameters, tunnelParameters);
                        break;
                    case XmlWriter w when entry.InitialTemplate is { } t:
                        transformer.CallTemplate(Name(t), w, templateParameters, tunnelParameters);
                        break;
                    case XmlWriter w:
                        transformer.ApplyTemplates(Selection(), w, mode, templateParameters, tunnelParameters);
                        break;
                }
            }
            var bytes = new MemoryStream();
            Run(bytes);
            return new RunResult(Decode(bytes.ToArray()), null, messages)
            {
                SecondaryResults = secondary,
                Tree = SerializedResult(test) ? null : ReplayResultTree(Run, messages, secondary),
                Schemas = SchemaSet(test.Environments.OfType<TestEnvironment>()),
            };
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            return new RunResult(null, e, messages);
        }
    }

    // XSL3_W3C_SAVED=n: about one test in n is compiled into a saved assembly, loaded from it, and run (Sink B, B4).
    private static readonly uint s_savedEvery = uint.TryParse(Environment.GetEnvironmentVariable("XSL3_W3C_SAVED"), out uint every) ? every : 0;

    private static int s_savedCount;

    // XSL3_W3C_SAVED_ONLY=set/test,…: only those tests round-trip (for diagnosis).
    private static readonly HashSet<string>? s_savedOnly = Environment.GetEnvironmentVariable("XSL3_W3C_SAVED_ONLY")?.Split(',').ToHashSet(StringComparer.Ordinal);

    private static bool Saved(string id) => s_savedOnly != null ? s_savedOnly.Contains(id) : s_savedEvery > 0 && StableHash(id) % s_savedEvery == 0;



    // The same tests on every machine and run (string.GetHashCode is randomized per process).
    private static uint StableHash(string s)
    {
        uint hash = 2166136261;
        foreach (char c in s)
        {
            hash = (hash ^ c) * 16777619;
        }
        return hash;
    }

    /// <summary>The stylesheet compiled into an assembly in memory, loaded, and loaded from its type.</summary>
    private static XslCompiledTransform RoundTrip(XslCompiledTransform transform, XmlReader stylesheet, XsltSettings settings, XmlResolver resolver)
    {
        var saved = new MemoryStream();
        string name = "Xsl3.W3C.Saved" + Interlocked.Increment(ref s_savedCount);
        transform.CompileToAssembly(stylesheet, settings, resolver, name, "Compiled.Stylesheet", saved);
        // Loaded as an application loads Xsl3.Build's output: not into a collectible context, which crashes with an
        // AccessViolationException on Linux under tiered PGO (.NET 10; docs/plan/p4-sink-b.md).
        System.Reflection.Assembly assembly = System.Reflection.Assembly.Load(saved.ToArray());
        var loaded = new XslCompiledTransform
        {
            InitialTemplate = transform.InitialTemplate, InitialMode = transform.InitialMode, InitialFunction = transform.InitialFunction,
            InitialFunctionArity = transform.InitialFunctionArity, RawResult = transform.RawResult, InitialMatchSelection = transform.InitialMatchSelection,
            Packages = transform.Packages, StaticParameters = transform.StaticParameters,
        };
        loaded.Load(assembly.GetType("Compiled.Stylesheet", throwOnError: true)!, settings);
        return loaded;
    }

    private static IEnumerable<string> Modules(string stylesheet)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>();
        pending.Push(Path.GetFullPath(stylesheet));
        while (pending.Count > 0)
        {
            string file = pending.Pop();
            if (!seen.Add(file) || !File.Exists(file))
            {
                continue;
            }
            yield return file;
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(file),
                @"<[\w.-]+:(?:include|import)\s[^>]*href\s*=\s*[""']([^""'#]+)"))
            {
                pending.Push(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, m.Groups[1].Value)));
            }
        }
    }

    private static XPathNavigator ResultTree(RunResult run, string serialized) =>
        run.Tree != null ? run.Tree() : ResultDocument(serialized, run.BaseUri);

    public Outcome Run(TestCase test) => Run(test, null);

    // The observer belongs to this invocation, including if its worker times out.
    // A late worker must never write diagnostics into the following case's capture.
    internal Outcome Run(TestCase test, Action<Exception?, CompilerErrorCollection?>? observeExecution)
    {
        Outcome outcome = Outcome.Fail("timeout");
        using var cancel = new CancellationTokenSource();
        var thread = new Thread(() =>
        {
            try
            {
                // A test that runs away is stopped at its next template or function entry.
                Xsl3.Runtime.XmlQueryRuntime.Cancellation = cancel.Token;
                outcome = RunCore(test, observeExecution);
            }
            catch (Exception e)
            {
                outcome = Outcome.Fail($"harness: {e.GetType().Name}: {e.Message}");
            }
        }, 64 * 1024 * 1024);
        thread.IsBackground = true;
        thread.Start();
        if (!thread.Join(s_timeout))
        {
            cancel.Cancel();
            thread.Join(TimeSpan.FromSeconds(5));
            return Outcome.Fail("timeout");
        }
        return outcome;
    }

    private Outcome RunCore(TestCase test, Action<Exception?, CompilerErrorCollection?>? observeExecution)
    {
        using var preparationStage = Xsl3.Streaming.StreamingExecutionCapture.ObserveStage(Xsl3.Streaming.StreamingExecutionCapture.Stage.Preparation);
        if (test.TestElement.Element(Catalog.Ns + "posture-and-sweep") is { } analysis)
        {
            return RunPostureAndSweep(test, analysis);
        }
        IReadOnlyList<TestEnvironment?> environments = test.Environments;
        if (environments.Any(e => e == null))
        {
            return Outcome.NotRun("unknown environment");
        }
        var envs = environments.Select(e => e!).ToList();
        string? unsupported = envs.SelectMany(e => e.UnsupportedParts).FirstOrDefault();
        if (unsupported != null)
        {
            return Outcome.NotRun("environment: " + unsupported);
        }
        XElement t = test.TestElement;
        // A principal package stands for the stylesheet; other packages are the library xsl:use-package finds.
        XElement? sheet = t.Elements(Catalog.Ns + "stylesheet").FirstOrDefault(s => (string?)s.Attribute("role") is null or "principal")
            ?? t.Elements(Catalog.Ns + "package").FirstOrDefault(p => (string?)p.Attribute("role") == "principal");
        string? stylesheetPath = sheet != null ? Path.Combine(test.Set.Directory, (string)sheet.Attribute("file")!) : envs.SelectMany(e => e.Stylesheets).FirstOrDefault();
        if (stylesheetPath == null && envs.SelectMany(e => e.Sources).FirstOrDefault(s => s.DefinesStylesheet && s.File != null) is { } defining)
        {
            // The source names its stylesheet in an xml-stylesheet processing instruction (embedded, as a rule).
            using var stream = File.OpenRead(defining.File!);
            Uri? associated = XsltCompiler.GetAssociatedStylesheet(Xsl3.Xdm.XdmNode.Load(XmlReader.Create(stream,
                new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse }, new Uri(defining.File!).AbsoluteUri)));
            stylesheetPath = associated?.AbsoluteUri;
        }
        if (stylesheetPath == null)
        {
            return Outcome.NotRun("no principal stylesheet");
        }
        var parameters = t.Elements(Catalog.Ns + "param").Select(TestEnvironment.Param0).Concat(envs.SelectMany(e => e.Params)).ToList();
        XElement? initialMode = t.Element(Catalog.Ns + "initial-mode");
        if (initialMode?.Attribute("select") != null)
        {
            return Outcome.NotRun("initial match selection by expression");
        }

        // An initial mode of #default is the stylesheet's default mode (as if none were named); #unnamed is the unnamed mode.
        XmlQualifiedName? mode = (string?)initialMode?.Attribute("name") switch
        {
            "#default" => null,
            "#unnamed" => XmlQualifiedName.Empty,
            _ => ResolveQName(initialMode, "name"),
        };
        using var resolver = new TestResolver(envs);
        RunResult run = Execute(test, envs, resolver, stylesheetPath,
            ResolveQName(t.Element(Catalog.Ns + "initial-template"), "name"), mode, parameters, t.Element(Catalog.Ns + "initial-function"));
        ExecutionCompleted?.Invoke(test, run.Error);
        observeExecution?.Invoke(run.Error, run.CompilationErrors);
        using var assertionStage = Xsl3.Streaming.StreamingExecutionCapture.ObserveStage(Xsl3.Streaming.StreamingExecutionCapture.Stage.Assertion);
        return Check(test, test.Result, run);
    }

    private static XmlQualifiedName? ResolveQName(XElement? element, string attribute)
    {
        string? value = (string?)element?.Attribute(attribute);
        if (value == null)
        {
            return null;
        }
        if (value.StartsWith("Q{", StringComparison.Ordinal))
        {
            int close = value.IndexOf('}');
            return new XmlQualifiedName(value[(close + 1)..], value[2..close]);
        }
        int colon = value.IndexOf(':');
        return colon < 0
            ? new XmlQualifiedName(value)
            : new XmlQualifiedName(value[(colon + 1)..], element!.GetNamespaceOfPrefix(value[..colon])?.NamespaceName ?? "");
    }

    // The result documents' trees of the run on this thread, by URI.
    [ThreadStatic]
    private static Dictionary<string, XPathNavigator>? t_resultTrees;

    private RunResult Execute(TestCase test, List<TestEnvironment> envs, TestResolver resolver, string stylesheet, XmlQualifiedName? initialTemplate, XmlQualifiedName? initialMode,
        List<TestEnvironment.Param> parameters, XElement? initialFunction)
    {
        var messages = new List<string>();
        XslCompiledTransform? compiledEntry = null;
        var secondary = new Dictionary<string, StringWriter>(StringComparer.Ordinal);
        Xsl3.Runtime.XmlQueryRuntime.ResultDocumentHandler = (uri, method) => secondary[uri] = new Utf8StringWriter();
        // The result documents' trees, typed (schema-aware assertions on them: si-result-document-116).
        t_resultTrees = new Dictionary<string, XPathNavigator>(StringComparer.Ordinal);
        Xsl3.Runtime.XmlQueryRuntime.ResultTreeHandler = (uri, tree) => t_resultTrees![uri] = tree;
        // The base output URI: where the test says the principal result goes.
        Xsl3.Runtime.XmlQueryRuntime.BaseOutputUri = test.TestElement.Element(Catalog.Ns + "output")?.Attribute("file") is { Value: not "#absent" } output
            ? new Uri(Path.Combine(test.Set.Directory, output.Value)).AbsoluteUri : null;
        try
        {
            XPathNavigator? input = null;
            TestEnvironment.Source? inputSource = null;
            var args = new XsltArgumentList();
            args.XsltMessageEncountered += (_, e) => messages.Add(e.Message);
            // The same values for the public API (XSL3_W3C_API).
            var api = new ApiRun();
            foreach (TestEnvironment env in envs)
            {
                foreach (TestEnvironment.Source source in env.Sources)
                {
                    if (source.Role == null)
                    {
                        continue; // available by URI only
                    }
                    if (source.Role == "." && ForwardInitialSource(source))
                    {
                        inputSource = source;
                        continue; // A streamed initial selection is never parsed into the global context tree.
                    }
                    // An inline document's base URI is the test set's; a source with only select is that expression's value.
                    XPathNavigator doc = source.Content == null && source.File == null ? EmptyDocument() : LoadSource(source, test.Set.File, SchemaSet(envs));
                    if (source.Role == ".")
                    {
                        // select: the initial context node within the document (the global context item).
                        input = source.Select != null && Evaluate(source.Select, env.Element, doc) is { Count: 1 } selected && selected[0] is XPathNavigator node ? node : doc;
                        inputSource = source;
                    }
                    else if (source.Role.StartsWith('$'))
                    {
                        args.AddParam(source.Role[1..], "", doc);
                        api.Parameters[new Xsl3.Xdm.QName(source.Role[1..])] = new Xsl3.Xdm.XdmNode(doc);
                    }
                }
            }
            var staticParameters = new Dictionary<XmlQualifiedName, IList<XPathItem>>();
            foreach (TestEnvironment.Param p in parameters)
            {
                (string ns, string local) = SplitParamName(p);
                IList<XPathItem> value = Evaluate(p.Select ?? "()", p.Element, input);
                if (p.Static)
                {
                    staticParameters[new XmlQualifiedName(local, ns)] = value;
                    api.StaticParameters[new Xsl3.Xdm.QName(ns, local)] = Xsl3.Xdm.XdmValue.MakeValue(value);
                }
                else
                {
                    args.AddParam(local, ns, ToArgument(value));
                    api.Parameters[new Xsl3.Xdm.QName(ns, local)] = Xsl3.Xdm.XdmValue.MakeValue(value);
                }
            }

            // XSLT 3.0 §2.3.2: with no source document and no initial template or mode named, a stylesheet's
            // xsl:initial-template is the entry point.
            var packages = envs.SelectMany(e => e.Packages).Concat(TestEnvironment.SecondaryPackages(test.TestElement, test.Set.Directory)).ToList();
            // (It may come from a used package.)
            // The initial function's arguments (XSLT 3.0 §2.3.4), as parameters the transformation reads.
            var functionArguments = initialFunction?.Elements(Catalog.Ns + "param").ToList() ?? new List<XElement>();
            // The initial template's or mode's parameters, likewise.
            var initialParameters = new List<(XmlQualifiedName, bool)>();
            foreach (XElement p in (test.TestElement.Element(Catalog.Ns + "initial-template") ?? test.TestElement.Element(Catalog.Ns + "initial-mode"))?.Elements(Catalog.Ns + "param") ?? [])
            {
                XmlQualifiedName name = XslCompiledTransform.InitialParameter(initialParameters.Count + 1);
                IList<XPathItem> value = Evaluate((string?)p.Attribute("select") ?? "()", p, input);
                args.AddParam(name.Name, name.Namespace, value);
                XmlQualifiedName parameter = ResolveQName(p, "name")!;
                bool tunnel = (string?)p.Attribute("tunnel") is "yes" or "true" or "1";
                initialParameters.Add((parameter, tunnel));
                (tunnel ? api.TunnelParameters : api.TemplateParameters)[new Xsl3.Xdm.QName(parameter.Namespace, parameter.Name)] = Xsl3.Xdm.XdmValue.MakeValue(value);
            }
            for (int i = 0; i < functionArguments.Count; i++)
            {
                XmlQualifiedName name = XslCompiledTransform.InitialFunctionArgument(i + 1);
                IList<XPathItem> argument = Evaluate((string?)functionArguments[i].Attribute("select") ?? "()", functionArguments[i], input);
                args.AddParam(name.Name, name.Namespace, argument);
                api.FunctionArguments.Add(Xsl3.Xdm.XdmValue.MakeValue(argument));
            }
            if (initialFunction == null && initialTemplate == null && initialMode == null && input == null && inputSource == null &&
                Modules(stylesheet).Concat(packages.Select(p => p.Item3.LocalPath)).Any(file =>
                    System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(file), @"name\s*=\s*[""'][\w.-]+:initial-template[""']")))
            {
                initialTemplate = new XmlQualifiedName("initial-template", "http://www.w3.org/1999/XSL/Transform");
            }
            var transform = new XslCompiledTransform
            {
                InitialTemplate = initialTemplate, InitialMode = initialMode, InitialParameters = initialParameters.Count > 0 ? initialParameters : null, StaticParameters = staticParameters, Packages = packages,
                InitialFunction = ResolveQName(initialFunction, "name"), InitialFunctionArity = functionArguments.Count,
                // An initial function's result is delivered raw unless the test asks for its serialization.
                // (So is a result the test asks for as a sequence, not a tree.)
                RawResult = (initialFunction != null || test.TestElement.Element(Catalog.Ns + "output")?.Attribute("tree") is { Value: "no" }) &&
                    test.TestElement.Element(Catalog.Ns + "output")?.Attribute("serialize") is not { Value: "yes" },
            };
            compiledEntry = transform;
            // The pinned date-018 expects 2026-12-23 to be in the future. Run its unchanged
            // past/future comparison at the catalogue's creation date using the argument-list
            // clock control. The saved-assembly path uses the same arguments.
            if (test.Id == "date/date-018")
            {
                string created = (string?)test.Element.Element(Catalog.Ns + "created")?.Attribute("on")
                    ?? throw new InvalidDataException($"Missing creation date for {test.Id}");
                DateOnly date = DateOnly.ParseExact(created, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
                args.AddParam(XPath31Executable.CurrentDateTimeParam, XPath31Executable.ControlNamespace,
                    new XsDateTime(date.Year, date.Month, date.Day, 0, 0, 0, 0));
                args.AddParam(XPath31Executable.ImplicitTimezoneParam, XPath31Executable.ControlNamespace, 0);
            }
            else if (s_api && !Saved(test.Id))
            {
                return ExecuteApi(test, stylesheet, resolver, input, inputSource, transform, api, packages, messages, secondary);
            }
            // Some stylesheets declare entities in an internal DTD subset.
            // (An embedded stylesheet, named with a fragment identifier, is compiled through a module that includes it.)
            XmlReader StylesheetReader() => stylesheet.Contains('#')
                ? XmlReader.Create(new StringReader(XsltCompiler.IncludeWrapper(new Uri(stylesheet))), new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = resolver })
                : XmlReader.Create(stylesheet, new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = resolver });
            using (XmlReader stylesheetReader = StylesheetReader())
            {
                using var compilationStage = Xsl3.Streaming.StreamingExecutionCapture.ObserveStage(Xsl3.Streaming.StreamingExecutionCapture.Stage.Compilation);
                var settings = new XsltSettings(enableDocumentFunction: true, enableScript: false)
                {
                    StreamedExecution = ForwardExecution,
                    EnableEvaluate = true,
                    VersionMode = XsltVersionMode.BackwardsCompatible,
                    EnableAssertions = !test.EffectiveDependencies.Any(d => d.Type == "enable_assertions" && !d.Satisfied),
                    SchemaAware = TestEnvironment.SchemaAware,
                    Schemas = SchemaSet(envs),
                };
                if (Saved(test.Id))
                {
                    // (On stderr, so that a crash in saved code names its test.)
                    Console.Error.WriteLine("xslt30 saved round trip: " + test.Id);
                    try
                    {
                        transform = RoundTrip(transform, stylesheetReader, settings, resolver);
                    }
                    catch (NotSupportedException)
                    {
                        // A stylesheet CompileToAssembly refuses (a static value it can't save, such as a constructor
                        // function reference): it runs as loaded from source.
                        using XmlReader again = StylesheetReader();
                        transform.Load(again, settings, resolver);
                    }
                }
                else
                {
                    transform.Load(stylesheetReader, settings, resolver);
                }
            }
            var sw = new StringWriter();
            using var stylesheetStage = Xsl3.Streaming.StreamingExecutionCapture.ObserveStage(Xsl3.Streaming.StreamingExecutionCapture.Stage.Stylesheet);
            // No source document: the context is an empty document (standing in for an absent context item).
            XPathNavigator context = input ?? XslCompiledTransform.AbsentInput;
            bool forward = ForwardInitialSource(inputSource) && transform.InitialTemplate == null && transform.InitialFunction == null;
            XmlReader SourceReader() => OpenInitialSource(inputSource!, test);
            if (transform.RawResult)
            {
                using XmlReader? reader = forward ? SourceReader() : null;
                IList<XPathItem> items = transform.TransformToItems((object?)reader ?? context, args, resolver, transform.BaseOutputUri);
                string text = string.Join(" ", items.Select(i => i is XPathNavigator n ? n.OuterXml : i.Value));
                return new RunResult(text, null, messages) { SecondaryResults = secondary, Raw = items };
            }
            try
            {
                // The engine creates the principal writer, so xsl:result-document without href can configure it; the
                // bytes are decoded as their XML declaration says.
                var bytes = new MemoryStream();
                using XmlReader? reader = forward ? SourceReader() : null;
                if (reader != null) transform.Transform(reader, args, bytes, resolver);
                else transform.Transform(context, args, bytes, resolver);
                sw.Write(Decode(bytes.ToArray()));
            }
            catch (Exception e) when (inputSource != null && e.Message.StartsWith("Whitespace cannot be stripped", StringComparison.Ordinal))
            {
                // xsl:strip-space needs the input as a reader (upstream can't strip an already-loaded tree).
                sw = new StringWriter();
                messages.Clear();
                secondary.Clear();
                // (Validated again, when the source is to be: P6.)
                var settings = SchemaSet(envs) is { } schemas && inputSource.Validation is "strict" or "lax"
                    ? ValidatingSettings(schemas, inputSource.Validation == "strict")
                    : new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = new XmlUrlResolver() };
                using XmlReader reader = inputSource.Content != null
                    ? XmlReader.Create(new StringReader(inputSource.Content), settings, inputSource.File ?? new Uri(test.Set.File).AbsoluteUri)
                    : XmlReader.Create(inputSource.File!, settings);
                var bytes = new MemoryStream();
                transform.Transform(reader, args, bytes, resolver);
                sw.Write(Decode(bytes.ToArray()));
            }
            return new RunResult(sw.ToString(), null, messages)
            {
                SecondaryResults = secondary,
                Tree = SerializedResult(test) ? null : ReplayResultTree(writer =>
                {
                    using XmlReader? reader = forward ? SourceReader() : null;
                    if (reader != null) transform.Transform(reader, args, writer, resolver);
                    else transform.Transform(context, args, writer, resolver);
                }, messages, secondary),
                Schemas = SchemaSet(envs),
            };
        }
        catch (Exception e) when (e is not OutOfMemoryException and not ThreadAbortException)
        {
            return new RunResult(null, e, messages) { CompilationErrors = compiledEntry?.CompilerErrors };
        }
    }

    // Serialized output as text: the encoding of its XML declaration (or byte order mark), else UTF-8.
    private static string Decode(byte[] bytes)
    {
        Encoding encoding = new UTF8Encoding(false);
        if (bytes.Length >= 2 && (bytes[0] == 0xFF && bytes[1] == 0xFE || bytes[0] == 0xFE && bytes[1] == 0xFF))
        {
            encoding = bytes[0] == 0xFF ? Encoding.Unicode : Encoding.BigEndianUnicode;
        }
        else
        {
            string head = Encoding.ASCII.GetString(bytes, 0, Math.Min(bytes.Length, 1024));
            var m = System.Text.RegularExpressions.Regex.Match(head, @"^<\?xml[^>]*encoding=[""']([^""']+)");
            if (!m.Success)
            {
                // The html and xhtml methods declare it in a meta element instead.
                m = System.Text.RegularExpressions.Regex.Match(head, @"<meta[^>]*charset=([A-Za-z0-9_.:\-]+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            }
            if (m.Success)
            {
                try
                {
                    encoding = Encoding.GetEncoding(m.Groups[1].Value);
                }
                catch (ArgumentException)
                {
                }
            }
        }
        return encoding.GetString(bytes); // a byte order mark stays, as U+FEFF
    }

    private static XmlWriterSettings OutputSettings(XslCompiledTransform transform)
    {
        XmlWriterSettings settings = transform.OutputSettings?.Clone() ?? new XmlWriterSettings();
        settings.CloseOutput = false;
        return settings;
    }

    private static XPathNavigator EmptyDocument()
    {
        var doc = new InternalXPathDocument(new NameTable());
        doc.LoadFromWriter(InternalXPathDocument.LoadFlags.None, "").Close();
        return doc.CreateNavigator();
    }

    private static (string Ns, string Local) SplitParamName(TestEnvironment.Param p)
    {
        int colon = p.Name.IndexOf(':');
        return colon < 0 ? ("", p.Name) : (p.Element.GetNamespaceOfPrefix(p.Name[..colon])?.NamespaceName ?? "", p.Name[(colon + 1)..]);
    }

    // XSLT 1.0 parameter values are strings, numbers, booleans and node-sets.
    private static object ToArgument(IList<XPathItem> value)
    {
        if (value.Count == 1 && value[0] is AtomicValue a)
        {
            return a.Type.IsNumeric ? Numeric.ToDouble(a) : a.Type.Primitive == Primitive.Boolean ? ((BooleanValue)a).Value == "true" : a.Value;
        }
        if (value.All(i => i is XPathNavigator))
        {
            return value.Count == 1 ? value[0] : new XPathDocument(new StringReader("<x/>")).CreateNavigator().Select("/..");
        }
        return string.Join(" ", value.Select(i => i.Value));
    }

    private static IList<XPathItem> Evaluate(string expression, XElement scope, XPathItem? context, IList<XPathItem>? result = null, System.Xml.Schema.XmlSchemaSet? schemas = null)
    {
        var sc = new XPathStaticContext { Schemas = schemas };
        foreach (XAttribute ns in scope.AncestorsAndSelf().SelectMany(e => e.Attributes()).Where(a => a.IsNamespaceDeclaration).Reverse())
        {
            string prefix = ns.Name.NamespaceName.Length == 0 ? "" : ns.Name.LocalName;
            if (prefix.Length > 0)
            {
                sc.Namespaces[prefix] = ns.Value;
            }
        }
        var variables = new Dictionary<QName, IList<XPathItem>>();
        if (result != null)
        {
            var name = new QName("", "result");
            sc.ExternalVariables.Add(name);
            variables[name] = result;
        }
        return XPath31Compiler.Compile(expression, sc).Evaluate(context, variables, 0);
    }

    // Source documents are read-only, so one parse serves every test that uses the file (the unicode-90 sets
    // share a few documents of tens of megabytes). They are Xsl3's own tree, as the processor builds for the documents
    // it loads (it keeps the DTD's IDREF types, for fn:idref).
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Xsl3.Tree.CompactDocument> s_documents = new(StringComparer.Ordinal);

    private static bool ForwardInitialSource(TestEnvironment.Source? source) =>
        source?.Streaming == true && Environment.GetEnvironmentVariable("XSL3_STREAM_STRICT") == "1";

    private static XmlReader OpenInitialSource(TestEnvironment.Source source, TestCase test)
    {
        if (source.Select != null) throw new NotSupportedException("A streamed initial source with a select expression is not implemented by the harness");
        var schemas = SchemaSet(test.Environments.OfType<TestEnvironment>());
        XmlReaderSettings settings = schemas != null && source.Validation is "strict" or "lax"
            ? ValidatingSettings(schemas, source.Validation == "strict")
            : new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = new XmlUrlResolver() };
        return source.Content != null
            ? XmlReader.Create(new StringReader(source.Content), settings, source.File ?? new Uri(test.Set.File).AbsoluteUri)
            : XmlReader.Create(source.File!, settings);
    }

    private static XPathNavigator LoadSource(TestEnvironment.Source source, string testSetFile, System.Xml.Schema.XmlSchemaSet? schemas)
    {
        bool validate = schemas != null && source.Validation is "strict" or "lax";
        if (source.Content == null)
        {
            string path = Path.GetFullPath(source.File!);
            return validate
                ? s_documents.GetOrAdd(path + "|" + source.Validation + "|" + (s_schemaKeys.TryGetValue(schemas!, out string? schemaKey) ? schemaKey : ""), _ => Parse(path, schemas!, source.Validation == "strict")).CreateNavigator()
                : s_documents.GetOrAdd(path, Parse).CreateNavigator();
        }
        var settings = validate ? ValidatingSettings(schemas!, source.Validation == "strict") : new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = new XmlUrlResolver() };
        using XmlReader reader = XmlReader.Create(new StringReader(source.Content), settings, source.File ?? new Uri(testSetFile).AbsoluteUri);
        return Xsl3.Tree.CompactDocument.Load(reader, XmlSpace.Preserve).CreateNavigator();
    }

    // P6: the schemas of a test's environments, compiled once per combination; null when there are none.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, System.Xml.Schema.XmlSchemaSet> s_schemaSets = new(StringComparer.Ordinal);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<System.Xml.Schema.XmlSchemaSet, string> s_schemaKeys = new();

    private static System.Xml.Schema.XmlSchemaSet? SchemaSet(IEnumerable<TestEnvironment> envs)
    {
        if (!TestEnvironment.SchemaAware)
        {
            return null;
        }
        var files = envs.SelectMany(e => e.Schemas).Where(s => s.File != null).Select(s => (Path.GetFullPath(s.File!), s.Uri, s.Role)).Distinct().ToList();
        if (files.Count == 0)
        {
            return null;
        }
        string key = string.Join("|", files.Select(f => f.Item1));
        return s_schemaSets.GetOrAdd(key, _ =>
        {
            // (Read as the processor reads imported schemas: without what they mark for XSD 1.1.)
            System.Xml.Schema.XmlSchemaSet set = Xsl3.Schema.SchemaDocuments.CreateSet(new XmlUrlResolver());
            foreach (var (file, _, role) in files)
            {
                string uri = new Uri(file).AbsoluteUri;
                bool known = false;
                foreach (System.Xml.Schema.XmlSchema existing in set.Schemas())
                {
                    known |= existing.SourceUri == uri;
                }
                if (!known)
                {
                    set.Add(null, uri);
                }
            }
            try
            {
                set.Compile();
            }
            catch (System.Xml.Schema.XmlSchemaException)
            {
                // Schemas that clash (a secondary one, for a stylesheet module to import): the others alone.
                foreach (var (file, _, role) in files.Where(f => f.Role == "secondary"))
                {
                    foreach (System.Xml.Schema.XmlSchema schema in set.Schemas().Cast<System.Xml.Schema.XmlSchema>().Where(x => x.SourceUri == new Uri(file).AbsoluteUri).ToList())
                    {
                        set.Remove(schema);
                    }
                }
                set.Compile();
            }
            s_schemaKeys.AddOrUpdate(set, key);
            return set;
        });
    }

    // A reader that validates against the schemas: strictly (an undeclared element is an error) or laxly.
    private static XmlReaderSettings ValidatingSettings(System.Xml.Schema.XmlSchemaSet schemas, bool strict) =>
        Xsl3.Schema.Validation.ReaderSettings(schemas, strict, new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = new XmlUrlResolver() },
            message => new XsltDynamicException(new Xsl3.Xdm.QName("http://www.w3.org/2005/xqt-errors", "XTTE0590", "err"), "Source validation failed: " + message, null));

    private static Xsl3.Tree.CompactDocument Parse(string file, System.Xml.Schema.XmlSchemaSet schemas, bool strict)
    {
        using XmlReader reader = XmlReader.Create(file, ValidatingSettings(schemas, strict));
        return Xsl3.Tree.CompactDocument.Load(reader, XmlSpace.Preserve);
    }

    private static Xsl3.Tree.CompactDocument Parse(string file)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = new XmlUrlResolver() };
        using XmlReader reader = XmlReader.Create(file, settings);
        return Xsl3.Tree.CompactDocument.Load(reader, XmlSpace.Preserve);
    }

    // ------------------------------------------------------------ assertions

    private Outcome Check(TestCase test, XElement assertion, RunResult run)
    {
        string kind = assertion.Name.LocalName;
        switch (kind)
        {
            case "all-of":
                foreach (XElement a in assertion.Elements())
                {
                    Outcome o = Check(test, a, run);
                    if (o.Kind != OutcomeKind.Pass) return o;
                }
                return Outcome.Pass();
            case "any-of":
            {
                var details = new List<string>();
                Outcome? otherCode = null;
                Outcome? unsupported = null;
                foreach (XElement a in assertion.Elements())
                {
                    Outcome o = Check(test, a, run);
                    if (o.Kind == OutcomeKind.Pass && o.Detail.StartsWith("error code", StringComparison.Ordinal))
                    {
                        // An error that another alternative names exactly (XTDE1350 or FOFD1350) matches that one.
                        otherCode ??= o;
                        continue;
                    }
                    if (o.Kind == OutcomeKind.Pass) return o;
                    if (o.Kind == OutcomeKind.NotRun) unsupported ??= o;
                    details.Add(o.Detail);
                }
                return otherCode ?? unsupported ?? Outcome.Fail(string.Join(" | ", details));
            }
            case "not":
            {
                Outcome outcome = Check(test, assertion.Elements().Single(), run);
                // An unsupported analysis is still a gap when the assertion is negated.
                return outcome.Kind == OutcomeKind.NotRun ? outcome
                    : outcome.Kind == OutcomeKind.Pass ? Outcome.Fail("not: the assertion holds") : Outcome.Pass();
            }
            case "error":
            case "assert-serialization-error":
            {
                string code = (string?)assertion.Attribute("code") ?? "*";
                if (run.Error == null)
                {
                    return Outcome.Fail($"expected error {code}, got a result");
                }
                // Any error passes, as the suite allows; one that doesn't name the expected code is recorded.
                string described = Describe(run.Error);
                // (An EQName code, Q{ns}local, or a prefixed one, is compared with the error's expanded name.)
                if (!code.StartsWith("Q{", StringComparison.Ordinal) && code.IndexOf(':') is int colon and > 0
                    && assertion.GetNamespaceOfPrefix(code[..colon]) is { } prefixNs)
                {
                    code = "Q{" + prefixNs.NamespaceName + "}" + code[(colon + 1)..];
                }
                bool named = code.StartsWith("Q{", StringComparison.Ordinal) && run.Error switch
                {
                    Xsl3.XsltDynamicException { Code: var raised } => raised.EQName == code,
                    Xsl3.Xdm.XdmException { Name: { } raised } => raised.EQName == code, // (a saved assembly's error, as it is raised)
                    _ => false,
                };
                return code == "*" || named || described.Contains(code, StringComparison.Ordinal) ? Outcome.Pass() : Outcome.Pass($"error code {code} expected; got {described}");
            }
        }
        if (run.Error != null)
        {
            return Outcome.Fail($"{kind} expected, got {Describe(run.Error)}");
        }
        string serialized = run.Serialized!;
        try
        {
            switch (kind)
            {
                case "assert-xml":
                {
                    string? file = (string?)assertion.Attribute("file");
                    string expected = file != null ? File.ReadAllText(Path.Combine(test.Set.Directory, file)) : assertion.Value;
                    return XmlEquals(ResultTree(run, serialized), expected)
                        ? Outcome.Pass() : Outcome.Fail($"assert-xml mismatch: got {Trim(serialized)}");
                }
                case "assert":
                {
                    XPathNavigator doc = run.Raw is { Count: 1 } && run.Raw[0] is XPathNavigator single ? single : run.Raw != null ? EmptyDocument()
                        : ResultTree(run, serialized);
                    bool ok = Sequences.EffectiveBooleanValue(Evaluate(assertion.Value, assertion, doc, run.Raw ?? new XPathItem[] { doc }, run.Schemas));
                    return ok ? Outcome.Pass() : Outcome.Fail($"assert {Trim(assertion.Value)} failed on {Trim(serialized)}");
                }
                case "assert-string-value":
                {
                    string actual = ResultTree(run, serialized).Value, expected = assertion.Value;
                    if ((string?)assertion.Attribute("normalize-space") is not ("false" or "0")) // the default is true
                    {
                        actual = Lexical.Collapse(actual);
                        expected = Lexical.Collapse(expected);
                    }
                    return actual == expected ? Outcome.Pass() : Outcome.Fail($"expected string value '{Trim(expected)}', got '{Trim(actual)}'");
                }
                case "serialization-matches":
                {
                    string flags = (string?)assertion.Attribute("flags") ?? "";
                    return XPathRegex.Get(assertion.Value, flags).Regex.IsMatch(serialized) ? Outcome.Pass() : Outcome.Fail($"serialization doesn't match /{Trim(assertion.Value)}/: {Trim(serialized)}");
                }
                case "assert-serialization":
                {
                    string? file = (string?)assertion.Attribute("file");
                    // The file is in the encoding the assertion names (select-6101: ISO-8859-1).
                    string? encoding = (string?)assertion.Attribute("encoding");
                    string expected = file == null ? assertion.Value
                        : encoding != null ? File.ReadAllText(Path.Combine(test.Set.Directory, file), System.Text.Encoding.GetEncoding(encoding))
                        : File.ReadAllText(Path.Combine(test.Set.Directory, file));
                    bool same = serialized.ReplaceLineEndings("\n") == expected.ReplaceLineEndings("\n") || XmlEquals(serialized, expected);
                    return same ? Outcome.Pass() : Outcome.Fail($"assert-serialization mismatch: got {Trim(serialized)}");
                }
                case "assert-message":
                {
                    foreach (string message in run.Messages)
                    {
                        var messageRun = new RunResult(message, null, Array.Empty<string>());
                        if (assertion.Elements().All(a => Check(test, a, messageRun).Kind == OutcomeKind.Pass))
                        {
                            return Outcome.Pass();
                        }
                    }
                    return Outcome.Fail($"no xsl:message satisfies the assertion ({run.Messages.Count} message(s))");
                }
                case "assert-type":
                case "assert-eq":
                case "assert-deep-eq":
                case "assert-count":
                case "assert-empty":
                case "assert-true":
                case "assert-false":
                {
                    XPathNavigator doc = run.Raw != null ? EmptyDocument() : ResultTree(run, serialized);
                    string text = assertion.Value;
                    string expression = kind switch
                    {
                        "assert-type" => $"$result instance of {text}",
                        "assert-eq" => $"$result eq ({text})",
                        "assert-deep-eq" => $"deep-equal($result, ({text}))",
                        "assert-count" => $"count($result) = {text}",
                        "assert-empty" => "empty($result)",
                        "assert-true" => "$result instance of xs:boolean and $result",
                        _ => "$result instance of xs:boolean and not($result)",
                    };
                    bool ok = Sequences.EffectiveBooleanValue(Evaluate(expression, assertion, doc, run.Raw ?? new XPathItem[] { doc }));
                    return ok ? Outcome.Pass() : Outcome.Fail($"{kind} {Trim(text)} failed on {Trim(serialized)}");
                }
                case "assert-result-document":
                {
                    string uri = (string)assertion.Attribute("uri")!;
                    foreach (var (written, text) in run.SecondaryResults)
                    {
                        if (written == uri || written.EndsWith("/" + uri, StringComparison.Ordinal))
                        {
                            XPathNavigator? tree = t_resultTrees != null && t_resultTrees.TryGetValue(written, out XPathNavigator? typed) ? typed : null;
                            var docRun = new RunResult(text.ToString(), null, Array.Empty<string>()) { BaseUri = written, Tree = tree != null && TestEnvironment.SchemaAware ? () => tree : null };
                            foreach (XElement a in assertion.Elements())
                            {
                                Outcome o = Check(test, a, docRun);
                                if (o.Kind != OutcomeKind.Pass) return o;
                            }
                            return Outcome.Pass();
                        }
                    }
                    return Outcome.Fail($"no result document {uri} ({run.SecondaryResults.Count} written)");
                }
                case "assert-warning":
                    // Warnings aren't reported through the API; the test's other assertions decide.
                    return Outcome.Pass();
                case "assert-posture-and-sweep":
                    return CheckPostureAndSweep(assertion, run.StreamabilityResults);
                default:
                    return Outcome.Fail($"assertion {kind} not supported by the runner");
            }
        }
        catch (Exception e) when (e is XdmException or XPathStaticException or XmlException)
        {
            return Outcome.Fail($"{kind} could not be evaluated: {OneLine(e.Message)}");
        }
    }

    /// <summary>The result tree: the serialization parsed back as a document (a fragment: text and several elements are fine).</summary>
    private static XPathNavigator ResultDocument(string serialized, string? baseUri = null)
    {
        string text = StripDeclaration(serialized);
        var settings = new XmlReaderSettings { ConformanceLevel = ConformanceLevel.Fragment, DtdProcessing = DtdProcessing.Ignore };
        try
        {
            using XmlReader reader = XmlReader.Create(new StringReader(text), settings, baseUri ?? "");
            return new XPathDocument(reader, XmlSpace.Preserve).CreateNavigator();
        }
        catch (XmlException) when (HtmlVoid().IsMatch(text))
        {
            // An html serialization (a secondary result's, which can't be run again as XML): its void elements closed.
            using XmlReader reader = XmlReader.Create(new StringReader(HtmlVoid().Replace(text, "<$1$2/>")), settings, baseUri ?? "");
            return new XPathDocument(reader, XmlSpace.Preserve).CreateNavigator();
        }
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"<((?i:meta|br|hr|img|input|link|area|base|col|param|source|track|wbr|embed))(\s[^<>]*?)?(?<!/)>")]
    private static partial System.Text.RegularExpressions.Regex HtmlVoid();

    private static string StripDeclaration(string s)
    {
        string trimmed = s.TrimStart('﻿');
        if (trimmed.StartsWith("<?xml ", StringComparison.Ordinal) || trimmed.StartsWith("<?xml?", StringComparison.Ordinal))
        {
            int end = trimmed.IndexOf("?>", StringComparison.Ordinal);
            return end < 0 ? trimmed : trimmed[(end + 2)..];
        }
        return trimmed;
    }

    private static bool XmlEquals(string actual, string expected)
    {
        actual = StripDeclaration(actual);
        expected = StripDeclaration(expected);
        if (actual == expected)
        {
            return true;
        }
        try
        {
            XElement a = XElement.Parse("<w>" + actual + "</w>", LoadOptions.None);
            XElement e = XElement.Parse("<w>" + expected + "</w>", LoadOptions.None);
            return XNode.DeepEquals(Normalize(a), Normalize(e));
        }
        catch (XmlException)
        {
            return false;
        }
    }

    // Namespace declarations are compared by their effect, not their spelling; attribute order doesn't matter.
    private static XElement Normalize(XElement e) =>
        new(e.Name,
            e.Attributes().Where(a => !a.IsNamespaceDeclaration).OrderBy(a => a.Name.ToString()).Select(a => new XAttribute(a.Name, a.Value)),
            e.Nodes().Select(n => n is XElement c ? Normalize(c) : n));

    private static string Trim(string s) => s.Length > TrimLength ? s[..(TrimLength - 3)].ReplaceLineEndings(" ") + "..." : s.ReplaceLineEndings(" ");

    // XSL3_W3C_DETAIL=n shows more of each failure in the report.
    private static readonly int TrimLength = int.TryParse(Environment.GetEnvironmentVariable("XSL3_W3C_DETAIL"), out int n) ? n : 160;

    private static string OneLine(string s) => Trim(s);

    // An exception and its inner exceptions, which carry the detail of "XSLT compile error".
    private static string Describe(Exception e)
    {
        var parts = new List<string>();
        for (Exception? x = e; x != null && parts.Count < 3; x = x.InnerException)
        {
            parts.Add($"{x.GetType().Name}: {x.Message}");
        }
        if (TrimLength > 1000 && e is NullReferenceException or InvalidCastException or IndexOutOfRangeException)
        {
            parts.Add(e.StackTrace ?? ""); // (XSL3_W3C_DETAIL above 1000: where an engine bug is)
        }
        string all = string.Join(" <- ", parts).ReplaceLineEndings(" ");
        return all.Length > Math.Max(500, TrimLength) ? all[..(Math.Max(500, TrimLength) - 3)] + "..." : all;
    }

    /// <summary>Maps the URIs an environment gives documents to their files.</summary>
    private sealed class TestResolver(IReadOnlyList<TestEnvironment> envs) : XmlUrlResolver, IDisposable
    {
        private readonly List<XmlReader> _readers = new();
        public void Dispose()
        {
            List<Exception>? failures = null;
            foreach (XmlReader reader in _readers)
            {
                try { reader.Dispose(); }
                catch (Exception error) { (failures ??= new()).Add(error); }
            }
            _readers.Clear();
            if (failures != null) throw new AggregateException("Failed to close validating fixture readers", failures);
        }

        public override object? GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn)
        {
            foreach (TestEnvironment env in envs)
            {
                foreach (TestEnvironment.Source s in env.Sources)
                {
                    if (s.Uri != null && (absoluteUri.OriginalString == s.Uri || absoluteUri.AbsoluteUri == s.Uri || absoluteUri.AbsoluteUri.EndsWith("/" + s.Uri, StringComparison.Ordinal)))
                    {
                        // A stream request delegates schema validation to the caller. Null requests
                        // still receive the environment's typed document or validating reader.
                        if (ofObjectToReturn != typeof(Stream) && (s.Validation is "strict" or "lax") && SchemaSet(envs) is { } schemas)
                        {
                            // P6: a document the environment validates is read validated (a typed tree).
                            XmlReader reader = s.Content != null
                                ? XmlReader.Create(new StringReader(s.Content), ValidatingSettings(schemas, s.Validation == "strict"), absoluteUri.AbsoluteUri)
                                : XmlReader.Create(s.File!, ValidatingSettings(schemas, s.Validation == "strict"));
                            if (Environment.GetEnvironmentVariable("XSL3_STREAM_STRICT") == "1")
                            {
                                // A typed source stays a validating reader in strict mode. Keep it alive through
                                // execution and assertion reruns, then close it with the test's resolver scope.
                                _readers.Add(reader);
                                return reader;
                            }
                            using (reader) return Xsl3.Tree.CompactDocument.Load(reader, XmlSpace.Preserve);
                        }
                        return s.Content != null ? new MemoryStream(Encoding.UTF8.GetBytes(s.Content)) : File.OpenRead(s.File!);
                    }
                }
            }
            return base.GetEntity(absoluteUri, role, ofObjectToReturn);
        }
    }
}

/// <summary>A StringWriter whose writers declare UTF-8, the encoding the test results assume.</summary>
internal sealed class Utf8StringWriter : StringWriter
{
    public override Encoding Encoding => Encoding.UTF8;
}
