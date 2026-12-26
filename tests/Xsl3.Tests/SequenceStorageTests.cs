// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;
using System.Xml.XPath;
using Xsl3.IlGen;
using Xsl3.Qil;
using Xsl3.Runtime;
using Xsl3.Xdm;
using Xunit;

namespace Xsl3.Tests;

public class SequenceStorageTests
{
    [Fact]
    public void SingletonHasConsistentListAndCopySemanticsAcrossGrowthAndReuse()
    {
        var seq = new XmlQuerySequence<string?>();
        IList list = seq;
        Assert.Empty(seq);
        seq.Add(null);
        Assert.Null(Assert.Single(seq));
        Assert.Null(list[0]);
        Assert.Equal(0, list.IndexOf(null));
        Assert.Throws<IndexOutOfRangeException>(() => seq[-1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => list[1]);
        var copy = new object?[] { "before", "replace", "after" };
        ((ICollection)seq).CopyTo(copy, 1);
        Assert.Equal(new object?[] { "before", null, "after" }, copy);

        Assert.Same(seq, XmlQuerySequence<string?>.CreateOrReuse(seq, "b"));
        var typed = new string?[2];
        seq.CopyTo(typed, 1);
        Assert.Equal("b", typed[1]);
        seq.Add("a");
        seq.SortByKeys(new[] { 2, 1 });
        Assert.Equal(new[] { "a", "b" }, seq.ToArray());
        seq.Clear();
        Assert.False(list.Contains("a"));
        for (int i = 0; i < 40; i++) seq.Add(i % 2 == 0 ? "even" : "odd");
        Assert.Equal(40, seq.Count);
        Assert.Equal("odd", list[39]);
        Assert.Equal("even", Assert.Single(XmlQuerySequence<string?>.CreateOrReuse(seq, "even")));
    }

    [Fact]
    public void ValueTypesAndCallerOwnedBackingArraysKeepTheirContents()
    {
        var singleton = new XmlQuerySequence<decimal>(decimal.MaxValue);
        var boxed = new object[1];
        ((ICollection)singleton).CopyTo(boxed, 0);
        Assert.Equal(decimal.MaxValue, boxed[0]);
        singleton.Add(decimal.MinValue);
        Assert.Equal(new[] { decimal.MaxValue, decimal.MinValue }, singleton.ToArray());

        int[] storage = { 7, 8 };
        var seq = new XmlQuerySequence<int>(storage, 1);
        storage[0] = 6;
        seq.Add(4);
        Assert.Equal(4, storage[1]);
        seq.Add(2);
        Assert.Equal(new[] { 6, 4, 2 }, seq.ToArray());
    }

    [Fact]
    public void NavigatorSnapshotsSurvivePromotionAndCursorMovement()
    {
        XPathNavigator cursor = new XPathDocument(new StringReader("<doc><a/><b/></doc>")).CreateNavigator();
        Assert.True(cursor.MoveToChild("doc", ""));
        var items = new XmlQueryItemSequence(cursor);
        Assert.True(cursor.MoveToFirstChild());
        items.AddClone(cursor);
        Assert.True(cursor.MoveToNext());
        Assert.Equal("doc", ((XPathNavigator)items[0]).Name);
        Assert.Equal("a", ((XPathNavigator)items[1]).Name);
        var nodes = new XmlQueryNodeSequence();
        nodes.AddClone(cursor);
        IList<XPathItem> view = nodes;
        Assert.True(cursor.MoveToParent());
        Assert.Equal("b", ((XPathNavigator)view[0]).Name);
        Assert.True(nodes.IsDocOrderDistinct);
        nodes.AddClone(cursor);
        Assert.False(nodes.IsDocOrderDistinct);
    }

    [Fact]
    public void ArrayConstructionAndPersistentUpdatesKeepPublishedSnapshots()
    {
        var data = new XmlQueryStaticData(new XmlWriterSettings(), Array.Empty<WhitespaceRule>(), new StaticDataManager()) { Xslt2 = true };
        var library = new XmlQueryRuntime(data, XslCompiledTransform.AbsentInput, XmlResolver.ThrowingResolver, null, new XmlCachedSequenceWriter()).XsltFunctions;
        XPathItem builder = library.X31ArrayNew();
        var member = new XmlQueryItemSequence(AtomicValue.OfString("first"));
        var empty = (ArrayItem)library.X31ArrayDone(builder);
        library.X31ArrayMember(builder, member);
        var one = (ArrayItem)library.X31ArrayDone(builder);
        member.Clear();
        library.X31ArrayMember(builder, member);
        var pair = (ArrayItem)library.X31ArrayDone(builder);
        member.Add(AtomicValue.OfString("third"));
        library.X31ArrayMember(builder, member);
        var three = (ArrayItem)library.X31ArrayDone(builder);
        Assert.Empty(empty.Members);
        Assert.Equal("first", Assert.Single(Assert.Single(one.Members)).Value);
        Assert.Equal(2, pair.Count);
        Assert.Empty(pair.Get(2));
        Assert.Equal("third", Assert.Single(three.Get(3)).Value);
        Assert.Equal("FOAY0001", Assert.Throws<XdmException>(() => pair.Get(3)).Code);

        IList<XPathItem> more = Sequences.One(AtomicValue.OfString("new"));
        Assert.Equal("new", one.Append(more).Get(2)[0].Value);
        Assert.Equal("new", pair.Put(1, more).Get(1)[0].Value);
        Assert.Equal("new", pair.Insert(0, more).Get(1)[0].Value);
        Assert.Empty(Assert.Single(pair.RemoveAt(0).Members));
        Assert.Empty(Assert.Single(pair.Sub(1, 1).Members));
        Assert.Equal("first", pair.Get(1)[0].Value);
        Assert.Empty(pair.Get(2));
    }

    [Theory]
    [InlineData(false)]
#if NET9_0_OR_GREATER
    [InlineData(true)]
#endif
    public void CallbackCapturesAndNestedFoldsKeepEarlierArguments(bool saved)
    {
        const string source = """
            <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform"
                xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:array="http://www.w3.org/2005/xpath-functions/array">
              <xsl:output method="text"/>
              <xsl:template match="/">
                <xsl:variable name="callbacks" select="fold-left(doc/i, (), function($acc,$node){ ($acc, function(){ string($node) }) })"/>
                <xsl:value-of select="for-each($callbacks, function($f){ $f() })" separator=","/>
                <xsl:text>|</xsl:text>
                <xsl:variable name="values" select="filter(doc/i, function($n){ xs:integer($n) gt 1 })"/>
                <xsl:value-of select="for-each-pair($values, (4,5,6), function($a as xs:integer,$b){
                  fold-right(($a,$b), 0, function($v,$s){$v + $s}) })" separator=","/>
                <xsl:text>|</xsl:text>
                <xsl:value-of select="array:fold-right([(1,2),(),3], (), function($m,$a){($a,count($m))})" separator=","/>
              </xsl:template>
            </xsl:stylesheet>
            """;
        using var sheet = XmlReader.Create(new StringReader(source));
        var settings = new XsltSettings { StreamedExecution = false };
        var transform = new XslCompiledTransform();
#if NET9_0_OR_GREATER
        if (saved)
        {
            using var assembly = new MemoryStream();
            transform.CompileToAssembly(sheet, settings, null, "Fold", "Saved.Fold", assembly);
            transform.Load(Assembly.Load(assembly.ToArray()).GetType("Saved.Fold", true)!);
        }
        else
#endif
        {
            Assert.False(saved);
            transform.Load(sheet, settings, null);
        }
        using var xml = XmlReader.Create(new StringReader("<doc><i>1</i><i>2</i><i>3</i></doc>"));
        using var result = new StringWriter();
        transform.Transform(xml, null, result);
        Assert.Equal("1,2,3|6,8|1,0,2", result.ToString());
    }
}
