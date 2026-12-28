// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System;
using System.IO;
using System.Xml.XPath;

namespace Xsl3.Streaming;

/// <summary>A reader, stream or URI selection, kept separate from the grounded global context item.</summary>
internal sealed record InitialSource(object Input, Uri? BaseUri, XPathNavigator GlobalContext)
{
    // Legacy URI overloads open the reader before creating the result writer. Capture the
    // count from that same open, before XmlReader can consume its encoding prefix.
    internal long? ReaderBytes { get; init; }

    internal static long? RemainingBytes(Stream stream)
    {
        try
        {
            if (!stream.CanSeek) return null;
            long length = stream.Length;
            long position = stream.Position;
            return position >= 0 && length >= position ? length - position : null;
        }
        catch (Exception e) when (e is NotSupportedException or IOException)
        {
            return null;
        }
    }

    internal sealed class MeasuringResolver(XmlResolver resolver) : XmlResolver
    {
        internal long? Bytes { get; private set; }

        public override Uri ResolveUri(Uri? baseUri, string? relativeUri) => resolver.ResolveUri(baseUri, relativeUri);

        public override object? GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn)
        {
            object? entity = resolver.GetEntity(absoluteUri, role, ofObjectToReturn);
            if (entity is Stream stream)
            {
                try { Bytes = RemainingBytes(stream); }
                catch { stream.Dispose(); throw; }
            }
            return entity;
        }
    }
}
