// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System.Collections.Generic;
using System.Xml.XPath;
using Xsl3.Runtime;

namespace Xsl3.Streaming;

internal sealed partial class StreamedDocument
{
    internal bool TryShallowCopy(StreamedNavigator source, XmlQueryOutput output, ShallowCopyPlan plan)
    {
        Node root = source.PositionNode;
        if (root != _current || root.Ended || root.ChildrenStarted || root.Skipped || root.Consumed ||
            _consumedHeaders != null || _consumptionMatches != null ||
            root.Schema != null || root.Replay != null || _capturing != null || _observer != null ||
            _valueReplays != null || _completeValidation || _reader is ForkEventReader || _descendants != null)
            return false;

        // Keep the cursor used by the caller on the entry element. Only this private
        // cursor moves. ReadNext handles lookahead, whitespace, cancellation and EOF.
        var cursor = new StreamedNavigator(this, root);
        output.StartCopy(cursor);
        CopyAttributes(cursor, output, null);
        var frames = new List<Node> { root };
        while (!root.Ended)
        {
            // The parser only needs the previous event's structural flags
            // after emission. Do not retain large text or attribute payloads
            // in idle slots when returning to a shallower depth.
            if (_current != root && (_current.Kind != XPathNodeType.Element || _current.Ended))
                _current.ReleaseCopyPayload();
            ReadNext(frames);
            Node node = _current;
            if (IsText(node.Kind))
            {
                output.WriteString(node.Text);
                continue;
            }
            if (node == Root) throw PositionError();
            if (node.Ended && !node.EmptyElement && node.Kind == XPathNodeType.Element)
            {
                output.WriteEndElement();
                continue;
            }
            cursor.SetCopyPosition(node);
            if (node.Kind != XPathNodeType.Element)
            {
                output.StartCopy(cursor);
                continue;
            }
            var rule = plan.Find(node);
            if (!output.TryWritePlainHeader(node, rule))
            {
                output.StartCopy(cursor);
                CopyAttributes(cursor, output, rule);
            }
            if (node.EmptyElement) output.WriteEndElement();
        }
        return true;
    }

    private static void CopyAttributes(StreamedNavigator cursor, XmlQueryOutput output, List<ShallowCopyPlan.Addition>? rule)
    {
        if (cursor.MoveToFirstAttribute())
        {
            do
            {
                if (rule == null) output.StartCopy(cursor);
                else output.XsltCopyOfStrippedAttribute(cursor);
            } while (cursor.MoveToNextAttribute());
            cursor.MoveToParent();
        }
        if (rule != null)
            foreach (var addition in rule)
                output.WriteAttributeString("", addition.Name, "", addition.Value);
    }
}
