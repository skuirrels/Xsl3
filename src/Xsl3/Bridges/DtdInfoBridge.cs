// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using MS.Internal.Xml.Cache;

namespace System.Xml
{
    /// <summary>
    /// Reads DTD declarations from an <see cref="XmlReader"/>.
    /// </summary>
    /// <remarks>
    /// Upstream XPathDocument calls the internal <c>XmlReader.DtdInfo</c> property and walks the internal
    /// <c>IDtdInfo</c> interface. The bridge reads already parsed declarations from System.Private.Xml
    /// through reflection. See docs/internals.md.
    /// </remarks>
    internal static class DtdInfoBridge
    {
        private const string Asm = "System.Private.Xml";
        private const DynamicallyAccessedMemberTypes Members = DynamicallyAccessedMemberTypes.PublicMethods | DynamicallyAccessedMemberTypes.PublicProperties;

        private static readonly PropertyInfo? s_dtdInfo = typeof(XmlReader).GetProperty("DtdInfo", BindingFlags.Instance | BindingFlags.NonPublic);
        // Xsl3: annotated, so the trimmer keeps the members looked up below (a literal type name is analyzable).
        [DynamicallyAccessedMembers(Members)]
        private static readonly Type? s_iDtdInfo = Type.GetType("System.Xml.IDtdInfo, System.Private.Xml");
        [DynamicallyAccessedMembers(Members)]
        private static readonly Type? s_iAttrList = Type.GetType("System.Xml.IDtdAttributeListInfo, System.Private.Xml");
        [DynamicallyAccessedMembers(Members)]
        private static readonly Type? s_iAttr = Type.GetType("System.Xml.IDtdAttributeInfo, System.Private.Xml");

        [DynamicDependency("get_DtdInfo", typeof(XmlReader))]
        [DynamicDependency(Members, "System.Xml.IDtdInfo", Asm)]
        [DynamicDependency(Members, "System.Xml.IDtdAttributeListInfo", Asm)]
        [DynamicDependency(Members, "System.Xml.IDtdAttributeInfo", Asm)]
        public static void CreateIdTables(XPathDocumentBuilder builder, XmlReader reader)
        {
            // Our own wrapping readers can't forward the internal property, so go to the innermost reader.
            while (reader is XmlWrappingReader wrapping)
            {
                reader = wrapping.InnerReader;
            }

            object? dtdInfo = s_dtdInfo?.GetValue(reader);
            if (dtdInfo == null || s_iDtdInfo == null || s_iAttrList == null || s_iAttr == null)
            {
                return;
            }

            builder.CreateIdTables(GetIdAttributes(dtdInfo));
        }

        /// <summary>Xsl3: the ID attributes the reader's DTD declares, as (element local name, element prefix, attribute local name, attribute prefix).</summary>
        [DynamicDependency("get_DtdInfo", typeof(XmlReader))]
        [DynamicDependency(Members, "System.Xml.IDtdInfo", Asm)]
        [DynamicDependency(Members, "System.Xml.IDtdAttributeListInfo", Asm)]
        [DynamicDependency(Members, "System.Xml.IDtdAttributeInfo", Asm)]
        public static List<(string, string, string, string)> GetIdAttributes(XmlReader reader, bool includeUndeclared = false)
        {
            while (reader is XmlWrappingReader wrapping)
            {
                reader = wrapping.InnerReader;
            }
            object? dtdInfo = s_dtdInfo?.GetValue(reader);
            return dtdInfo == null || s_iDtdInfo == null || s_iAttrList == null || s_iAttr == null
                ? new List<(string, string, string, string)>()
                : GetIdAttributes(dtdInfo, includeUndeclared);
        }

        // Xsl3: the attribute declarations of an element's attribute list, and an attribute's tokenized type (IDREF, IDREFS).
        private static readonly PropertyInfo? s_attDefs = Type.GetType("System.Xml.Schema.SchemaElementDecl, System.Private.Xml")?.GetProperty("AttDefs", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly PropertyInfo? s_tokenizedType = Type.GetType("System.Xml.Schema.SchemaAttDef, System.Private.Xml")?.GetProperty("TokenizedType", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly PropertyInfo? s_undeclaredElementDecls = Type.GetType("System.Xml.Schema.SchemaInfo, System.Private.Xml")?
            .GetProperty("UndeclaredElementDecls", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        /// <summary>
        /// Xsl3: the IDREF and IDREFS attributes the reader's DTD declares, as (element local name, element prefix,
        /// attribute local name, attribute prefix), for fn:idref. Empty when the DTD's internals can't be reached.
        /// </summary>
        [DynamicDependency("get_DtdInfo", typeof(XmlReader))]
        [DynamicDependency(Members, "System.Xml.IDtdInfo", Asm)]
        [DynamicDependency(Members, "System.Xml.IDtdAttributeInfo", Asm)]
        [DynamicDependency("get_AttDefs", "System.Xml.Schema.SchemaElementDecl", Asm)]
        [DynamicDependency("get_TokenizedType", "System.Xml.Schema.SchemaAttDef", Asm)]
        public static List<(string, string, string, string)> GetIdrefAttributes(XmlReader reader, bool includeUndeclared = false)
        {
            var result = new List<(string, string, string, string)>();
            while (reader is XmlWrappingReader wrapping)
            {
                reader = wrapping.InnerReader;
            }
            object? dtdInfo = s_dtdInfo?.GetValue(reader);
            if (dtdInfo == null || s_iDtdInfo == null || s_iAttrList == null || s_iAttr == null || s_attDefs == null || s_tokenizedType == null)
            {
                return result;
            }
            var attrLists = AttributeLists(dtdInfo, includeUndeclared);
            PropertyInfo listLocalName = s_iAttrList.GetProperty("LocalName")!, listPrefix = s_iAttrList.GetProperty("Prefix")!;
            PropertyInfo attrLocalName = s_iAttr.GetProperty("LocalName")!, attrPrefix = s_iAttr.GetProperty("Prefix")!;
            foreach (object attrList in attrLists)
            {
                if (s_attDefs.GetValue(attrList) is not System.Collections.IDictionary attDefs)
                {
                    continue;
                }
                foreach (object attDef in attDefs.Values)
                {
                    if (s_tokenizedType.GetValue(attDef) is XmlTokenizedType.IDREF or XmlTokenizedType.IDREFS)
                    {
                        result.Add(((string)listLocalName.GetValue(attrList)!, (string)listPrefix.GetValue(attrList)!,
                                    (string)attrLocalName.GetValue(attDef)!, (string)attrPrefix.GetValue(attDef)!));
                    }
                }
            }
            return result;
        }

        // Xsl3: the DTD's element declarations (SchemaInfo.ElementDecls) and an element's content model.
        private static readonly PropertyInfo? s_elementDecls = Type.GetType("System.Xml.Schema.SchemaInfo, System.Private.Xml")?.GetProperty("ElementDecls", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly PropertyInfo? s_contentValidator = Type.GetType("System.Xml.Schema.SchemaElementDecl, System.Private.Xml")?.GetProperty("ContentValidator", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly PropertyInfo? s_contentType = Type.GetType("System.Xml.Schema.ContentValidator, System.Private.Xml")?.GetProperty("ContentType", BindingFlags.Instance | BindingFlags.Public);

        /// <summary>
        /// Xsl3: the elements the reader's DTD declares with element-only content, as (local name, prefix): their
        /// whitespace children are element content whitespace, which the data model leaves out (XDM 3.1 §6.7.3).
        /// Empty when the DTD's internals can't be reached.
        /// </summary>
        [DynamicDependency("get_DtdInfo", typeof(XmlReader))]
        [DynamicDependency("get_ElementDecls", "System.Xml.Schema.SchemaInfo", Asm)]
        [DynamicDependency("get_ContentValidator", "System.Xml.Schema.SchemaElementDecl", Asm)]
        [DynamicDependency("get_ContentType", "System.Xml.Schema.ContentValidator", Asm)]
        public static HashSet<(string, string)> GetElementOnlyElements(XmlReader reader)
        {
            var result = new HashSet<(string, string)>();
            while (reader is XmlWrappingReader wrapping)
            {
                reader = wrapping.InnerReader;
            }
            object? dtdInfo = s_dtdInfo?.GetValue(reader);
            if (dtdInfo == null || s_elementDecls == null || s_contentValidator == null || s_contentType == null ||
                s_elementDecls.GetValue(dtdInfo) is not System.Collections.IDictionary decls)
            {
                return result;
            }
            foreach (System.Collections.DictionaryEntry decl in decls)
            {
                // A DTD's names have no namespace: the qualified name's namespace slot holds the prefix.
                if (decl.Key is XmlQualifiedName name && decl.Value != null && s_contentValidator.GetValue(decl.Value) is object validator &&
                    s_contentType.GetValue(validator) is Schema.XmlSchemaContentType.ElementOnly)
                {
                    result.Add((name.Name, name.Namespace));
                }
            }
            return result;
        }

        // Xsl3: inspect the declarations already read by the parser, without opening the document again.
        private static readonly PropertyInfo? s_generalEntities = Type.GetType("System.Xml.Schema.SchemaInfo, System.Private.Xml")?
            .GetProperty("GeneralEntities", BindingFlags.Instance | BindingFlags.NonPublic);
        [DynamicallyAccessedMembers(Members)]
        private static readonly Type? s_entityInfo = Type.GetType("System.Xml.IDtdEntityInfo, System.Private.Xml");

        [DynamicDependency("get_DtdInfo", typeof(XmlReader))]
        [DynamicDependency("get_GeneralEntities", "System.Xml.Schema.SchemaInfo", Asm)]
        [DynamicDependency(Members, "System.Xml.IDtdEntityInfo", Asm)]
        internal static IReadOnlyDictionary<string, (string SystemUri, string PublicId)>? GetUnparsedEntities(XmlReader reader)
        {
            while (reader is XmlWrappingReader wrapping)
                reader = wrapping.InnerReader;

            object? dtdInfo = s_dtdInfo?.GetValue(reader);
            if (dtdInfo == null || s_entityInfo == null || s_generalEntities?.GetValue(dtdInfo) is not System.Collections.IDictionary declarations)
                return null;

            var result = new Dictionary<string, (string, string)>(StringComparer.Ordinal);
            var name = s_entityInfo.GetProperty("Name")!;
            var isUnparsed = s_entityInfo.GetProperty("IsUnparsedEntity")!;
            var systemId = s_entityInfo.GetProperty("SystemId")!;
            var publicId = s_entityInfo.GetProperty("PublicId")!;
            var baseUri = s_entityInfo.GetProperty("BaseUriString")!;
            var declaredUri = s_entityInfo.GetProperty("DeclaredUriString")!;
            foreach (object declaration in declarations.Values)
            {
                if (isUnparsed.GetValue(declaration) is not true)
                    continue;

                string? system = (string?)systemId.GetValue(declaration);
                string? declaredIn = (string?)baseUri.GetValue(declaration);
                if (string.IsNullOrEmpty(declaredIn))
                    declaredIn = (string?)declaredUri.GetValue(declaration);
                if (string.IsNullOrEmpty(declaredIn))
                    declaredIn = reader.BaseURI;

                string absoluteSystemId = "";
                if (Uri.TryCreate(system, UriKind.Absolute, out Uri? absolute))
                    absoluteSystemId = absolute.AbsoluteUri;
                else if (system != null && Uri.TryCreate(declaredIn, UriKind.Absolute, out Uri? origin)
                    && Uri.TryCreate(origin, system, out Uri? resolved))
                    absoluteSystemId = resolved.AbsoluteUri;

                result.Add((string)name.GetValue(declaration)!, (absoluteSystemId, (string?)publicId.GetValue(declaration) ?? ""));
            }
            return result;
        }

        /// <summary>Xsl3: whether the bridge to the DTD's attribute types binds on this runtime (BridgeTests).</summary>
        internal static bool IdrefBridgeBinds => s_attDefs != null && s_tokenizedType != null;

        [DynamicDependency("get_UndeclaredElementDecls", "System.Xml.Schema.SchemaInfo", Asm)]
        private static List<object> AttributeLists(object dtdInfo, bool includeUndeclared)
        {
            var attrLists = new List<object>();
            foreach (object declaration in (System.Collections.IEnumerable)s_iDtdInfo!.GetMethod("GetAttributeLists")!.Invoke(dtdInfo, null)!)
                attrLists.Add(declaration);
            // An ATTLIST can declare an ID without a separate ELEMENT declaration. The parser
            // retains those attribute lists separately; they are still authoritative ID metadata.
            if (includeUndeclared && s_undeclaredElementDecls?.GetValue(dtdInfo) is System.Collections.IDictionary undeclared)
                foreach (object declaration in undeclared.Values) attrLists.Add(declaration);
            return attrLists;
        }

        private static List<(string, string, string, string)> GetIdAttributes(object dtdInfo, bool includeUndeclared = false)
        {
            var result = new List<(string, string, string, string)>();
            var attrLists = AttributeLists(dtdInfo, includeUndeclared);
            MethodInfo lookupId = s_iAttrList!.GetMethod("LookupIdAttribute")!;
            PropertyInfo listLocalName = s_iAttrList.GetProperty("LocalName")!, listPrefix = s_iAttrList.GetProperty("Prefix")!;
            PropertyInfo attrLocalName = s_iAttr!.GetProperty("LocalName")!, attrPrefix = s_iAttr.GetProperty("Prefix")!;

            foreach (object attrList in attrLists)
            {
                object? idAttribute = lookupId.Invoke(attrList, null);
                if (idAttribute != null)
                {
                    result.Add(((string)listLocalName.GetValue(attrList)!, (string)listPrefix.GetValue(attrList)!,
                                (string)attrLocalName.GetValue(idAttribute)!, (string)attrPrefix.GetValue(idAttribute)!));
                }
            }

            return result;
        }
    }
}
