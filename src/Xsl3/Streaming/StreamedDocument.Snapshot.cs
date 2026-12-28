// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System.Xml;
using System.Xml.XPath;
using Xsl3.Tree;

namespace Xsl3.Streaming;

internal sealed partial class StreamedDocument
{
    // During explicit snapshot consumption the open frames already form the
    // ancestor chain. The result must still contain an independent, complete
    // subtree. Avoid rebuilding that chain and cloning a navigator at each step.
    internal XPathNavigator? SnapshotElement(Node root)
    {
        if (_current != root || root.ChildrenStarted || root.Replay != null || _observer != null ||
            _capturing != null || _valueReplays != null || _descendants != null ||
            _consumedHeaders != null || _consumptionMatches != null || _reader is ForkEventReader ||
            root.Kind != XPathNodeType.Element || _open[^1] != root || _open[0].Kind != XPathNodeType.Root)
            return null;

        int ancestors = _open.Count - 1;
        var (writer, finish) = CompactDocument.TemporaryTree(NameTable, Root.BaseUri, fragment: false, noDocumentUri: false, compact: true);
        for (int i = 1; i <= ancestors; i++) WriteHeader(writer, _open[i]);
        while (!root.Ended)
        {
            ReadNext();
            Node node = _current;
            if (node == root) break;
            switch (node.Kind)
            {
                case XPathNodeType.Element:
                    if (!node.Ended || node.EmptyElement) WriteHeader(writer, node);
                    if (node.Ended) writer.WriteFullEndElement(node.Prefix, node.LocalName, node.Namespace);
                    break;
                case XPathNodeType.Comment: writer.WriteComment(node.Text); break;
                case XPathNodeType.ProcessingInstruction: writer.WriteProcessingInstruction(node.LocalName, node.Text); break;
                case XPathNodeType.Root: throw PositionError();
                default: writer.WriteString(node.Text); break;
            }
        }
        for (int i = ancestors; i > 0; i--)
        {
            Node node = _open[i];
            writer.WriteFullEndElement(node.Prefix, node.LocalName, node.Namespace);
        }
        writer.Close();
        XPathNavigator copy = finish();
        for (int i = 0; i < ancestors; i++) copy.MoveToFirstChild();
        return copy;
    }

    private static void WriteHeader(XmlRawWriter writer, Node node)
    {
        writer.WriteStartElement(node.Prefix, node.LocalName, node.Namespace);
        // Match the navigator's local namespace axis, in reverse declaration order.
        for (int i = node.Namespaces.Length - 1; i >= 0; i--)
        {
            Namespace ns = node.Namespaces[i];
            if (ns.Prefix != "xml") writer.WriteNamespaceDeclaration(ns.Prefix, ns.Uri);
        }
        foreach (var attr in node.Attributes)
        {
            writer.WriteStartAttribute(attr.Prefix, attr.LocalName, attr.Namespace);
            writer.WriteString(attr.Value);
            writer.WriteEndAttribute();
        }
        writer.StartElementContent();
    }
}
