// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System;
using System.Collections.Generic;

namespace Xsl3.Streaming;

// An immutable index over the portable constant emitted by ShallowCopyAnalysis.
// Each record stores expanded element name, unqualified attribute name and value.
// Declaration order is significant when a rule writes the same attribute twice.
internal sealed class ShallowCopyPlan
{
    internal readonly record struct Addition(string Name, string Value);
    internal readonly string?[] Data;
    private readonly Dictionary<(string, string), List<Addition>> _byName = new();
    private readonly (string Local, string Namespace) _first;
    private readonly List<Addition>? _firstRule;

    internal ShallowCopyPlan(string?[] data)
    {
        Data = data;
        if (data.Length % 4 != 0) throw new ArgumentException("Invalid shallow-copy plan", nameof(data));
        for (int i = 0; i < data.Length; i += 4)
        {
            var key = (data[i]!, data[i + 1]!);
            if (!_byName.TryGetValue(key, out var rule)) _byName.Add(key, rule = new());
            rule.Add(new(data[i + 2]!, data[i + 3]!));
            if (i == 0) (_first, _firstRule) = (key, rule);
        }
    }

    internal List<Addition>? Find(StreamedDocument.Node node) =>
        node.LocalName == _first.Local && node.Namespace == _first.Namespace ? _firstRule :
        _byName.Count <= 1 ? null : _byName.GetValueOrDefault((node.LocalName, node.Namespace));
}
