// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System.Collections.Generic;
using Xsl3.IlGen;
using Xsl3.Qil;
using Xsl3.XPath31;

namespace Xsl3.Xslt;

// Xsl3 (P7): prove that every descendant has the same copy semantics, optionally
// adding constant unqualified attributes by expanded element name. The entry
// element already missed the matcher. A document rule cannot match below it.
internal static class ShallowCopyAnalysis
{
    internal static void Annotate(QilNode copy, QilName mode, IReadOnlyList<List<TemplateMatch>> matches, Compiler compiler)
    {
        var rules = new List<string?>();
        var seen = new HashSet<(string, string)>();
        foreach (var group in matches)
        foreach (TemplateMatch match in group)
        {
            if (match.NodeKind == XmlNodeKindFlags.Document) continue;
            // Compiling an earlier template may already have removed xsl:sort
            // from its apply-templates. Require its original static verdict too.
            if (compiler.StreamabilityResults == null || !compiler.StreamabilityResults.TryGetValue(match.Template, out var verdict) ||
                !verdict.Guaranteed ||
                match.NodeKind != XmlNodeKindFlags.Element || match.QName is not { } name ||
                match.Condition != null || !seen.Add((name.LocalName, name.NamespaceUri)) ||
                match.Template.V2?.As != null || match.Template.Content is not [{ NodeType: XslNodeType.Copy } instruction] ||
                !Plain(instruction)) return;
            var body = instruction.Content;
            if (body.Count < 3 || body[0] is not { NodeType: XslNodeType.CopyOf, Select: "@*" } attrs ||
                !Plain(attrs) || body[^1] is not { NodeType: XslNodeType.ApplyTemplates, Select: "node()", Content.Count: 0 } apply ||
                !(ReferenceEquals(apply.Name, XsltLoader.CurrentMode) || mode.Equals(apply.Name))) return;
            for (int i = 1; i < body.Count - 1; i++)
            {
                if (body[i] is not NodeCtor { NodeType: XslNodeType.Attribute, NsAvt: null, Content: [Text text] } attribute ||
                    !Plain(attribute) || attribute.V2 is { Select: not null } or { Separator: not null } || attribute.NameAvt == "xmlns" ||
                    text.Select is not string value || value.Contains('{') || value.Contains('}')) return;
                if (!Xdm.Casting.IsNCName(attribute.NameAvt)) return;
                rules.Add(name.LocalName);
                rules.Add(name.NamespaceUri);
                rules.Add(attribute.NameAvt);
                rules.Add(value);
            }
        }
        OptimizerPatterns annotation = OptimizerPatterns.Write(copy);
        annotation.AddPattern(OptimizerPatternName.StreamedShallowCopy);
        annotation.AddArgument(OptimizerPatternArgument.CopyPlan, ConstantPool.Add(rules.ToArray()));
    }

    private static bool Plain(XslNode node) => node.V2 is not ({ CopyNamespaces: TriState.False } or
        { InheritNamespaces: TriState.False } or { CopySelect: not null } or { Validation: not null } or
        { ValidationType: not null } or { CopyAccumulators: true });
}
