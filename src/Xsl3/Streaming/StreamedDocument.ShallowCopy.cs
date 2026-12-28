// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System.Xml.XPath;
using Xsl3.Runtime;

namespace Xsl3.Streaming;

internal sealed partial class StreamedDocument
{
    internal bool TryShallowCopy(StreamedNavigator source, XmlQueryOutput output, string?[] rules)
    {
        Node root = source.PositionNode;
        if (root != _current || root.Ended || root.ChildrenStarted || root.Skipped || root.Consumed ||
            root.Schema != null || root.Replay != null || _capturing != null || _observer != null ||
            _valueReplays != null || _completeValidation || _reader is ForkEventReader || _descendants != null)
            return false;

        // Keep the cursor used by the caller on the entry element. Only this private
        // cursor moves. ReadNext handles lookahead, whitespace, cancellation and EOF.
        var cursor = new StreamedNavigator(this, root);
        output.StartCopy(cursor);
        CopyAttributes(cursor, output, rules, -1);
        while (!root.Ended)
        {
            ReadNext();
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
            int first = FindRule(node, rules);
            if (!output.TryWritePlainHeader(node, rules, first))
            {
                output.StartCopy(cursor);
                CopyAttributes(cursor, output, rules, first);
            }
            if (node.EmptyElement) output.WriteEndElement();
        }
        return true;
    }

    private static void CopyAttributes(StreamedNavigator cursor, XmlQueryOutput output, string?[] rules, int first)
    {
        if (cursor.MoveToFirstAttribute())
        {
            do
            {
                if (first < 0) output.StartCopy(cursor);
                else output.XsltCopyOfStrippedAttribute(cursor);
            } while (cursor.MoveToNextAttribute());
            cursor.MoveToParent();
        }
        if (first < 0) return;
        for (int i = first; i < rules.Length && rules[i] == rules[first] && rules[i + 1] == rules[first + 1]; i += 4)
            output.WriteAttributeString("", rules[i + 2]!, "", rules[i + 3]!);
    }

    private static int FindRule(Node node, string?[] rules)
    {
        for (int i = 0; i < rules.Length; i += 4)
            if (node.LocalName == rules[i] && node.Namespace == rules[i + 1]) return i;
        return -1;
    }
}
