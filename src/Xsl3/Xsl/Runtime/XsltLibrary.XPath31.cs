// Licensed under the MIT license. See LICENSE.TXT in the repository root.

using System.Collections.Generic;
using System.Numerics;
using System.Xml.XPath;
using Xsl3.XPath31;
using Xsl3.XPath31.Functions;
using Xsl3.Xdm;

namespace Xsl3.Runtime
{
    /// <summary>
    /// The run-time entry points of XPath 3.1 code (docs/plan/p1-xdm-xpath.md). Compiled QIL calls these through
    /// XsltInvokeEarlyBound; they are on XsltLibrary because the IL generator routes instance calls in the empty
    /// namespace to the per-evaluation XsltLibrary object, which gives them the dynamic context.
    /// Values travel as XPathItem / IList&lt;XPathItem&gt; holding Xdm.AtomicValue objects or navigators;
    /// numeric selectors (operators, constant ids) are passed as double, the only numeric type the IL
    /// generator passes to internal library methods.
    /// </summary>
    public sealed partial class XsltLibrary
    {
        /// <summary>
        /// A result that is one of the arguments (fn:data of atomic values, say) may be a list QIL reuses for the next
        /// call (XmlQueryItemSequence.CreateOrReuse); return a copy so a variable bound to it keeps its value.
        /// </summary>
        internal static IList<XPathItem> Unshared(IList<XPathItem> result, IList<XPathItem>[] args)
        {
            foreach (IList<XPathItem> arg in args)
            {
                if (ReferenceEquals(result, arg)) return Unshared(result, arg);
            }
            return result;
        }

        internal static IList<XPathItem> Unshared(IList<XPathItem> result, IList<XPathItem> arg) =>
            ReferenceEquals(result, arg) && result is XmlQuerySequence<XPathItem> ? new List<XPathItem>(result) : result;

        public IList<XPathItem> X31Data(IList<XPathItem> value)
        {
            XmlQueryRuntime.CheckCancellation();
            return Unshared(Sequences.Atomize(value), value);
        }

        public string X31StringJoin(IList<XPathItem> values, string separator)
        {
            XmlQueryRuntime.CheckCancellation();
            return Sequences.JoinAtomicValues(Sequences.Atomize(values), separator);
        }

        private FunctionContext? _x31Context;
        private Dictionary<int, FunctionContext>? _x31Contexts;

        internal void InheritForkContext(XsltLibrary owner)
        {
            _x31Context = owner.X31Context.WithRuntime(_runtime);
            owner._groundedAccumulators ??= new();
            owner._groundedAccumulators.Share(owner._runtime.Documents.Evaluations, XmlQueryRuntime.Cancellation);
            _groundedAccumulators = owner._groundedAccumulators;
        }

        /// <summary>The dynamic context: implicit timezone, current dateTime, documents. Without static parts.</summary>
        internal FunctionContext X31Context => _x31Context ??= new FunctionContext(
            ImplicitTimezoneOverride is int minutes ? new ImplicitTimezone(minutes) : ImplicitTimezone.Local(),
            (a, b) => _runtime.ComparePosition(a, b))
        {
            Runtime = _runtime,
            FixedCurrentDateTime = _runtime.ExternalContext.GetParameter(XPath31Executable.CurrentDateTimeParam, XPath31Executable.ControlNamespace) as XsDateTime?,
        };

        /// <summary>The context for code compiled with the static context <paramref name="sc"/> (a <see cref="StaticInfo"/> id).</summary>
        internal FunctionContext X31ContextFor(double sc)
        {
            int id = (int)sc;
            _x31Contexts ??= new Dictionary<int, FunctionContext>();
            if (!_x31Contexts.TryGetValue(id, out FunctionContext? context))
            {
                _x31Contexts[id] = context = X31Context.WithStatic((StaticInfo)Constant(id));
            }
            return context;
        }

        /// <summary>Set by the caller to fix the implicit timezone (minutes); otherwise the local timezone applies.</summary>
        internal int? ImplicitTimezoneOverride => _runtime.ExternalContext.GetParameter(XPath31Executable.ImplicitTimezoneParam, XPath31Executable.ControlNamespace) as int?;

        private ImplicitTimezone Tz => X31Context.Timezone;

        private static IList<XPathItem> One(XPathItem item) => new[] { item };

        private static IList<XPathItem> Bool(bool b) => One(AtomicValue.OfBoolean(b));

        // ------------------------------------------------------------ values

        // A constant of this unit (ConstantPool).
        private object Constant(int id) => ConstantPool.Get(_runtime.Constants, id);

        public XPathItem X31Constant(double id) => (XPathItem)Constant((int)id);

        public XPathItem X31BooleanItem(bool value) => AtomicValue.OfBoolean(value);

        /// <summary>A native double retained as xs:double, including signed zero and NaN.</summary>
        public XPathItem X31DoubleItem(double value) => AtomicValue.OfDouble(value);

        public XPathItem X31DoubleAsInteger(double value) => AtomicValue.OfInteger(new BigInteger(value));

        /// <summary>An external variable or the context item, supplied through the argument list.</summary>
        public IList<XPathItem> X31Variable(string localName, string namespaceUri)
        {
            object? value = _runtime.ExternalContext.GetParameter(localName, namespaceUri);
            return value switch
            {
                null => throw new XdmException("XPDY0002", $"No value supplied for ${localName}"),
                IList<XPathItem> items => items,
                XPathItem item => One(item),
                string s => One(AtomicValue.OfString(s)),
                bool b => One(AtomicValue.OfBoolean(b)),
                XPathNodeIterator nodes => Xsl3.Xdm.XdmValue.MakeValue(nodes).Items,
                // Other CLR values map to XDM values as stylesheet parameters' do.
                _ when ClrValues.TryConvert(value, out IList<XPathItem> converted) => converted,
                _ => throw new XdmException("XPTY0004", $"Unsupported value for ${localName}: {value.GetType()}"),
            };
        }

        /// <summary>The context item at the top level, or XPDY0002 when it is absent.</summary>
        public XPathItem X31ContextItem()
        {
            object? value = _runtime.ExternalContext.GetParameter(XPath31Executable.ContextItemParam, XPath31Executable.ControlNamespace);
            return value as XPathItem ?? throw new XdmException("XPDY0002", "The context item is absent");
        }

        /// <summary>The top-level context item, or the empty sequence when there is none.</summary>
        public IList<XPathItem> X31ContextItemOrEmpty() =>
            _runtime.ExternalContext.GetParameter(XPath31Executable.ContextItemParam, XPath31Executable.ControlNamespace) is XPathItem item
                ? Sequences.One(item) : Array.Empty<XPathItem>();

        /// <summary>position() and last() at the top level: 1, or XPDY0002 when there is no context item.</summary>
        public double X31TopLevelFocus()
        {
            X31ContextItem();
            return 1;
        }

        public IList<XPathItem> X31Raise(string code, string message) => throw new XdmException(code, message);

        /// <summary>An error with a value ($err:value): a terminating xsl:message's document.</summary>
        public IList<XPathItem> X31RaiseWithValue(string code, string message, IList<XPathItem> value)
        {
            if (code.StartsWith("Q{", System.StringComparison.Ordinal))
            {
                // An error code outside the err namespace (xsl:message error-code).
                int close = code.IndexOf('}');
                string local = code[(close + 1)..];
                throw new XdmException(local, message) { ErrorObject = value, Name = new QName(code[2..close], local), Description = message };
            }
            throw new XdmException(code, message) { ErrorObject = value };
        }

        public XPathItem X31RaiseItem(string code, string message) => throw new XdmException(code, message);

        /// <summary>A native QIL string (from host code) as an xs:string item.</summary>
        public XPathItem X31StringItem(string s) => AtomicValue.OfString(s);

        // ------------------------------------------------------------ booleans

        public bool X31Ebv(IList<XPathItem> seq) => Sequences.EffectiveBooleanValue(seq);

        /// <summary>A predicate: a numeric singleton selects by position, anything else by effective boolean value.</summary>
        public bool X31Predicate(IList<XPathItem> value, double position)
        {
            // (An external parameter's number is System.Xml's XmlAtomicValue.)
            if (value.Count == 1 && value[0] is { IsNode: false } and not FunctionItem && Sequences.Atomize(value[0]) is { Type.IsNumeric: true } a)
            {
                return Numeric.ToDouble(a) == position;
            }
            return Sequences.EffectiveBooleanValue(value);
        }

        /// <summary>
        /// E[P] for a predicate whose value is the same for every item (XPath31Compiler.FocusFree): a number selects the
        /// item at that position, anything else keeps all items or none by its effective boolean value.
        /// </summary>
        public IList<XPathItem> X31Subscript(IList<XPathItem> items, IList<XPathItem> predicate)
        {
            if (predicate.Count == 1 && predicate[0] is { IsNode: false } and not FunctionItem && Sequences.Atomize(predicate[0]) is { Type.IsNumeric: true } a)
            {
                double position = Numeric.ToDouble(a);
                return position >= 1 && position <= items.Count && position == System.Math.Floor(position) ? One(items[(int)position - 1]) : Sequences.Empty;
            }
            return Sequences.EffectiveBooleanValue(predicate) ? Unshared(items, new[] { items }) : Sequences.Empty;
        }

        // ------------------------------------------------------------ comparisons

        public IList<XPathItem> X31ValueCompare(IList<XPathItem> left, IList<XPathItem> right, double op, double sc)
        {
            AtomicValue? a = Sequences.AtomizeOptional(left, "an operand of a value comparison");
            AtomicValue? b = Sequences.AtomizeOptional(right, "an operand of a value comparison");
            if (a == null || b == null)
            {
                return Sequences.Empty;
            }
            return Bool(Comparison.Compare(a, b, (ValueComparisonOp)(int)op, Tz, X31ContextFor(sc).DefaultCollation));
        }

        /// <summary>A general comparison (XPath 3.1 §3.7.2): true if any pair of atomised items compares true.</summary>
        public bool X31GeneralCompare(IList<XPathItem> left, IList<XPathItem> right, double op, double sc)
        {
            var opv = (ValueComparisonOp)(int)op;
            IComparer<string> collation = X31ContextFor(sc).DefaultCollation;
            if (StringOperands(left) && StringOperands(right))
            {
                // Xsl3 (perf): nodes (untyped) and strings compare as strings under the collation, whatever the pairing;
                // compared here without atomizing into new values.
                for (int i = 0; i < left.Count; i++)
                {
                    string x = StringOperand(left[i]);
                    for (int j = 0; j < right.Count; j++)
                    {
                        if (StringResult(collation.Compare(x, StringOperand(right[j])), opv))
                        {
                            return true;
                        }
                    }
                }
                return false;
            }
            IList<XPathItem> a = Sequences.Atomize(left), b = Sequences.Atomize(right);
            System.Xml.IXmlNamespaceResolver? namespaces = ((StaticInfo)Constant((int)sc)).Namespaces;
            foreach (XPathItem x in a)
            {
                foreach (XPathItem y in b)
                {
                    if (GeneralPair((AtomicValue)x, (AtomicValue)y, opv, collation, namespaces))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        // xs:untypedAtomic is cast to the other operand's type: xs:double against a numeric, xs:string against
        // xs:untypedAtomic or xs:string, else the other type itself.
        private bool GeneralPair(AtomicValue x, AtomicValue y, ValueComparisonOp op, IComparer<string> collation, System.Xml.IXmlNamespaceResolver? namespaces = null)
        {
            bool ux = x.Type.Primitive == Primitive.UntypedAtomic, uy = y.Type.Primitive == Primitive.UntypedAtomic;
            if (ux && uy)
            {
                x = Casting.Cast(x, AtomicTypes.String);
                y = Casting.Cast(y, AtomicTypes.String);
            }
            else if (ux)
            {
                x = Casting.Cast(x, y.Type.IsNumeric ? AtomicTypes.Double : y.Type.Primitive is Primitive.String or Primitive.AnyUri ? AtomicTypes.String : AtomicTypes.Of(y.Type.Primitive), namespaces);
            }
            else if (uy)
            {
                y = Casting.Cast(y, x.Type.IsNumeric ? AtomicTypes.Double : x.Type.Primitive is Primitive.String or Primitive.AnyUri ? AtomicTypes.String : AtomicTypes.Of(x.Type.Primitive), namespaces);
            }
            return Comparison.Compare(x, y, op, Tz, collation);
        }

        // Items whose general comparisons are string comparisons: nodes (untyped, or string-typed for comments, PIs and
        // namespace nodes) and xs:string or xs:untypedAtomic values.
        private static bool StringOperands(IList<XPathItem> items)
        {
            for (int i = 0; i < items.Count; i++)
            {
                // (A typed node, P6, compares by its typed value.)
                if (items[i] is XPathNavigator node ? Xsl3.Schema.SchemaTypes.TypeOf(node) != null : items[i] is not StringValue { Type.Primitive: Primitive.String or Primitive.UntypedAtomic })
                {
                    return false;
                }
            }
            return true;
        }

        private static string StringOperand(XPathItem item) => item is StringValue s ? s.String : item.Value;

        private static bool StringResult(int compared, ValueComparisonOp op) => op switch
        {
            ValueComparisonOp.Eq => compared == 0,
            ValueComparisonOp.Ne => compared != 0,
            ValueComparisonOp.Lt => compared < 0,
            ValueComparisonOp.Le => compared <= 0,
            ValueComparisonOp.Gt => compared > 0,
            _ => compared >= 0,
        };

        /// <summary><c>is</c>, <c>&lt;&lt;</c>, <c>&gt;&gt;</c> (op 0, 1, 2).</summary>
        public IList<XPathItem> X31NodeCompare(IList<XPathItem> left, IList<XPathItem> right, double op)
        {
            if (left.Count == 0 || right.Count == 0)
            {
                return Sequences.Empty;
            }
            if (left.Count > 1 || right.Count > 1 || left[0] is not XPathNavigator a || right[0] is not XPathNavigator b)
            {
                throw Err.XPTY0004("Each operand of a node comparison must be a single node");
            }
            int cmp = _runtime.ComparePosition(a, b);
            return Bool(op switch { 0 => cmp == 0, 1 => cmp < 0, _ => cmp > 0 });
        }

        // ------------------------------------------------------------ arithmetic and strings

        // An arithmetic expression produces only atomic values, including
        // durations. Keep fn:sum's validation, promotion, overflow and empty zero.
        public XPathItem X31SumArithmetic(IList<XPathItem> values, double sc)
        {
            XmlQueryRuntime.CheckCancellation();
            return values.Count == 0 ? AtomicValue.OfInteger(0) : Aggregates.Sum(values, null, X31ContextFor(sc));
        }

        public IList<XPathItem> X31Arithmetic(IList<XPathItem> left, IList<XPathItem> right, double op)
        {
            if (left is NodeConversion xValue && right is NodeConversion yValue)
                return One(Xdm.Arithmetic.Apply((ArithmeticOp)(int)op, xValue.Atom, yValue.Atom, Tz));

            if (left.Count == 1 && right.Count == 1)
            {
                // Cast results and numeric literals are already atomized. Avoid
                // walking both operand lists again for each row of a group.
                XPathItem first = left[0];
                if (first is AtomicValue xAtom && right[0] is AtomicValue yAtom)
                    return One(Xdm.Arithmetic.Apply((ArithmeticOp)(int)op, xAtom, yAtom, Tz));

                if (first is XPathNavigator l && right[0] is XPathNavigator r && (ArithmeticOp)(int)op != ArithmeticOp.IntegerDivide)
                {
                    // Xsl3 (P4): two nodes (untyped, so both xs:untypedAtomic, cast to xs:double): double arithmetic.
                    double x = UntypedDouble(l.Value), y = UntypedDouble(r.Value);
                    return One(AtomicValue.OfDouble((ArithmeticOp)(int)op switch
                    {
                        ArithmeticOp.Add => x + y,
                        ArithmeticOp.Subtract => x - y,
                        ArithmeticOp.Multiply => x * y,
                        ArithmeticOp.Divide => x / y,
                        _ => x % y,
                    }));
                }
            }
            AtomicValue? a = Sequences.AtomizeOptional(left, "an arithmetic operand");
            AtomicValue? b = Sequences.AtomizeOptional(right, "an arithmetic operand");
            if (a == null || b == null)
            {
                return Sequences.Empty;
            }
            return One(Xdm.Arithmetic.Apply((ArithmeticOp)(int)op, a, b, Tz));
        }

        // ------------------------------------------------------------ XPath 1.0 compatibility mode (XPath 2.0 §3)

        // fn:number of one atomic value: NaN when it isn't castable to xs:double.
        private static AtomicValue CompatDouble(AtomicValue v) =>
            v.Type.IsNumeric ? v : Casting.IsCastable(v, AtomicTypes.Double) ? Casting.Cast(v, AtomicTypes.Double) : AtomicValue.OfDouble(double.NaN);

        /// <summary>
        /// An operand of an arithmetic operator in XPath 1.0 compatibility mode (XPath 2.0 §3.4): its first atomized
        /// item as an xs:double (fn:number); NaN for the empty sequence.
        /// </summary>
        public IList<XPathItem> X31CompatNumeric(IList<XPathItem> operand)
        {
            if (operand.Count == 0)
            {
                return One(AtomicValue.OfDouble(double.NaN));
            }
            AtomicValue v = CompatDouble(Sequences.Atomize(operand[0]));
            return One(v.Type.Primitive == Primitive.Double ? v : Casting.Cast(v, AtomicTypes.Double));
        }

        /// <summary>
        /// A function argument in XPath 1.0 compatibility mode (XPath 2.0 §3.1.5) where one atomic value is expected:
        /// its first item, as fn:string (<paramref name="kind"/> 1, for xs:string), fn:number (2, for xs:double and
        /// xs:numeric) or atomized (3).
        /// </summary>
        public IList<XPathItem> X31CompatArgument(IList<XPathItem> argument, double kind)
        {
            XPathItem? first = argument.Count == 0 ? null : argument[0];
            return (int)kind switch
            {
                1 => One(AtomicValue.OfString(first == null ? "" : first is XPathNavigator n ? n.Value : Sequences.Atomize(first).Value)),
                2 => One(first == null ? AtomicValue.OfDouble(double.NaN) : CompatDouble(Sequences.Atomize(first))),
                4 => first == null ? Sequences.Empty : One(first),
                _ => first == null ? Sequences.Empty : One(Sequences.Atomize(first)),
            };
        }

        /// <summary>The atomized items as xs:string values (backwards-compatible key values).</summary>
        public IList<XPathItem> X31CompatStrings(IList<XPathItem> items)
        {
            IList<XPathItem> atomized = Sequences.Atomize(items);
            var result = new XPathItem[atomized.Count];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = AtomicValue.OfString(atomized[i].Value);
            }
            return result;
        }

        /// <summary>
        /// A general comparison in XPath 1.0 compatibility mode (XPath 2.0 §3.5.2): a boolean operand makes the other
        /// its effective boolean value; &lt;, &lt;=, &gt; and &gt;= compare numbers; a number compared with anything
        /// else compares it as a number.
        /// </summary>
        public bool X31CompatGeneralCompare(IList<XPathItem> left, IList<XPathItem> right, double op, double sc)
        {
            bool relational = (ValueComparisonOp)(int)op is not (ValueComparisonOp.Eq or ValueComparisonOp.Ne);
            if (left is [AtomicValue { Type.Primitive: Primitive.Boolean }] || right is [AtomicValue { Type.Primitive: Primitive.Boolean }])
            {
                left = One(AtomicValue.OfBoolean(Sequences.EffectiveBooleanValue(left)));
                right = One(AtomicValue.OfBoolean(Sequences.EffectiveBooleanValue(right)));
            }
            IList<XPathItem> a = Sequences.Atomize(left), b = Sequences.Atomize(right);
            foreach (XPathItem x in a)
            {
                foreach (XPathItem y in b)
                {
                    AtomicValue p = (AtomicValue)x, q = (AtomicValue)y;
                    if (relational || p.Type.IsNumeric || q.Type.IsNumeric)
                    {
                        p = CompatDouble(p);
                        q = CompatDouble(q);
                    }
                    if (X31GeneralCompare(One(p), One(q), op, sc))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public IList<XPathItem> X31Unary(IList<XPathItem> operand, bool minus)
        {
            AtomicValue? a = Sequences.AtomizeOptional(operand, "the operand of a unary operator");
            return a == null ? Sequences.Empty : One(Xdm.Arithmetic.Unary(minus, a));
        }

        /// <summary><c>a || b</c>: string concatenation, the empty sequence counting as "".</summary>
        public IList<XPathItem> X31StringConcat(IList<XPathItem> left, IList<XPathItem> right)
        {
            AtomicValue? a = Sequences.AtomizeOptional(left, "an operand of ||");
            AtomicValue? b = Sequences.AtomizeOptional(right, "an operand of ||");
            return One(AtomicValue.OfString((a?.Value ?? "") + (b?.Value ?? "")));
        }

        /// <summary><c>a to b</c>.</summary>
        /// <summary>
        /// <c>$x = (lo to hi)</c> without building the range: whether some numeric item of <paramref name="items"/> is an
        /// integer from lo to hi. Items of other types take the general comparison.
        /// </summary>
        public bool X31InRange(IList<XPathItem> items, IList<XPathItem> lo, IList<XPathItem> hi, double sc)
        {
            var start = (IntegerValue?)Coerce(lo, AtomicTypes.Integer, "to");
            var end = (IntegerValue?)Coerce(hi, AtomicTypes.Integer, "to");
            if (start == null || end == null || start.Integer > end.Integer)
            {
                return false;
            }
            IList<XPathItem> atoms = Sequences.Atomize(items);
            foreach (XPathItem item in atoms)
            {
                var a = (AtomicValue)item;
                if (!a.Type.IsNumeric && a.Type.Primitive != Primitive.UntypedAtomic)
                {
                    return X31GeneralCompare(atoms, X31Range(lo, hi), (double)ValueComparisonOp.Eq, sc);
                }
            }
            foreach (XPathItem item in atoms)
            {
                var a = (AtomicValue)item;
                BigInteger value;
                switch (a)
                {
                    case IntegerValue i:
                        value = i.Integer;
                        break;
                    case DecimalValue d when decimal.Truncate(d.Decimal) == d.Decimal:
                        value = new BigInteger(d.Decimal);
                        break;
                    case DecimalValue:
                        continue;
                    default:
                        // xs:double, xs:float, and xs:untypedAtomic (cast to xs:double, FORG0001 if it can't be).
                        double v = a.Type.Primitive == Primitive.UntypedAtomic ? Numeric.ToDouble(Casting.Cast(a, AtomicTypes.Double)) : Numeric.ToDouble(a);
                        if (double.IsNaN(v) || double.IsInfinity(v) || System.Math.Floor(v) != v)
                        {
                            continue;
                        }
                        value = new BigInteger(v);
                        break;
                }
                if (value >= start.Integer && value <= end.Integer)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// $x &lt; (a to b) and the like: some integer of the range compares so with $x exactly when its last one does
        /// (for &lt; and &lt;=) or its first one (for &gt; and &gt;=), so the range isn't materialised (RangeExpr-409d).
        /// </summary>
        public bool X31RangeCompare(IList<XPathItem> items, IList<XPathItem> lo, IList<XPathItem> hi, double op, double sc)
        {
            var start = (IntegerValue?)Coerce(lo, AtomicTypes.Integer, "to");
            var end = (IntegerValue?)Coerce(hi, AtomicTypes.Integer, "to");
            if (start == null || end == null || start.Integer > end.Integer)
            {
                return false;
            }
            BigInteger bound = (ValueComparisonOp)(int)op is ValueComparisonOp.Lt or ValueComparisonOp.Le ? end.Integer : start.Integer;
            return X31GeneralCompare(items, Sequences.One(AtomicValue.OfInteger(bound)), op, sc);
        }

        public IList<XPathItem> X31Range(IList<XPathItem> left, IList<XPathItem> right)
        {
            var start = (IntegerValue?)Coerce(left, AtomicTypes.Integer, "to");
            var end = (IntegerValue?)Coerce(right, AtomicTypes.Integer, "to");
            if (start == null || end == null || start.Integer > end.Integer)
            {
                return Sequences.Empty;
            }
            BigInteger count = end.Integer - start.Integer + 1;
            if (count > 100_000_000)
            {
                throw new XdmException("XPDY0130", $"The range {start.Value} to {end.Value} is too large to materialise");
            }
            var result = new XPathItem[(int)count];
            for (int i = 0; i < result.Length; i++)
            {
                result[i] = AtomicValue.OfInteger(start.Integer + i);
            }
            return result;
        }

        private static AtomicValue? Coerce(IList<XPathItem> seq, AtomicType type, string op)
        {
            AtomicValue? a = Sequences.AtomizeOptional(seq, $"an operand of '{op}'");
            if (a == null)
            {
                return null;
            }
            if (a.Type.Primitive == Primitive.UntypedAtomic)
            {
                return Casting.Cast(a, type);
            }
            if (!a.Type.DerivesFrom(type))
            {
                throw Err.XPTY0004($"An operand of '{op}' must be {type.Name}, not {a.Type.Name}");
            }
            return a;
        }

        // ------------------------------------------------------------ nodes and paths

        /// <summary>Requires every item to be a node, raising <paramref name="code"/> (XPTY0019, XPTY0004, …) otherwise.</summary>
        public IList<XPathNavigator> X31Nodes(IList<XPathItem> seq, string code)
        {
            var nodes = new XPathNavigator[seq.Count];
            for (int i = 0; i < nodes.Length; i++)
            {
                nodes[i] = seq[i] as XPathNavigator ?? throw new XdmException(code, "A node was expected, but an atomic value was found");
            }
            return new XmlQueryNodeSequence(nodes, nodes.Length); // the IL generator treats node sequences as XmlQueryNodeSequence
        }

        /// <summary>The context item of an axis step, which must be a node (XPTY0020).</summary>
        public XPathNavigator X31Node(XPathItem item) =>
            item as XPathNavigator ?? throw new XdmException("XPTY0020", "An axis step needs a node as its context item, but it is an atomic value");

        /// <summary>
        /// The result of E1/E2 when E2 isn't statically known to return nodes: nodes are put in document order
        /// without duplicates, atomic values are returned as they are, and a mix is XPTY0018.
        /// </summary>
        public IList<XPathItem> X31PathResult(IList<XPathItem> seq)
        {
            bool nodes = false, atomics = false;
            foreach (XPathItem item in seq)
            {
                if (item.IsNode) nodes = true; else atomics = true;
            }
            if (nodes && atomics)
            {
                throw new XdmException("XPTY0018", "The last step of a path returned both nodes and atomic values");
            }
            return nodes ? DocumentOrder(seq) : seq;
        }

        private IList<XPathItem> DocumentOrder(IList<XPathItem> seq)
        {
            var list = new List<XPathNavigator>(seq.Count);
            foreach (XPathItem item in seq)
            {
                list.Add((XPathNavigator)item);
            }
            list.Sort((a, b) => _runtime.ComparePosition(a, b));
            var result = new List<XPathItem>(list.Count);
            for (int i = 0; i < list.Count; i++)
            {
                if (i == 0 || _runtime.ComparePosition(list[i - 1], list[i]) != 0)
                {
                    result.Add(list[i]);
                }
            }
            return result;
        }

        /// <summary><c>union</c>, <c>intersect</c>, <c>except</c> (op 0, 1, 2), over nodes only.</summary>
        public IList<XPathItem> X31SetOp(IList<XPathItem> left, IList<XPathItem> right, double op)
        {
            X31Nodes(left, "XPTY0004");
            X31Nodes(right, "XPTY0004");
            if (op == 0)
            {
                var all = new List<XPathItem>(left.Count + right.Count);
                all.AddRange(left);
                all.AddRange(right);
                return DocumentOrder(all);
            }
            IList<XPathItem> l = DocumentOrder(left), r = DocumentOrder(right);
            var result = new List<XPathItem>();
            bool intersect = op == 1;
            int i = 0, j = 0;
            XmlQueryRuntime.CheckCancellation();
            // Both operands are already ordered and distinct. Advance each cursor only
            // forwards, rather than searching the entire right operand for each node.
            while (i < l.Count && (!intersect || j < r.Count))
            {
                int comparison = j < r.Count ? _runtime.ComparePosition((XPathNavigator)l[i], (XPathNavigator)r[j]) : -1;
                XmlQueryRuntime.CheckCancellation();
                if (comparison > 0)
                {
                    j++;
                    continue;
                }
                if ((comparison == 0) == intersect)
                {
                    result.Add(l[i]);
                }
                i++;
                if (comparison == 0) j++;
            }
            return result;
        }

        // ------------------------------------------------------------ types

        // Compact input trees intern short strings. Reuse their immutable
        // conversions in this transform only. The singleton must be immutable
        // because multiple variables may refer to it after a cache hit.
        private sealed class NodeConversion(AtomicValue atom) : ListBase<XPathItem>
        {
            internal AtomicValue Atom => atom;
            public override int Count => 1;
            public override XPathItem this[int index]
            {
                get => index == 0 ? atom : throw new System.ArgumentOutOfRangeException(nameof(index));
                set => throw new System.NotSupportedException();
            }
        }

        private (string Source, NodeConversion Value)[]? _nodeAtoms;
        private int _shortValueUses;

        private IList<XPathItem> NodeConversionFor(XPathNavigator node, AtomicType type)
        {
            if (node is not Tree.CompactNavigator compact || compact.Document._pool != null)
                return One(ConvertNodeValue(node.Value, type));

            int index = compact.StoredValueIndex();
            if (index < 0) return One(ConvertNodeValue(node.Value, type));
            string text = compact.Document._values[index];
            // Defer the table on small inputs and never retain long values.
            if (text.Length > Tree.CompactDocument.Builder.ShortValue ||
                (_nodeAtoms == null && ++_shortValueUses <= 512))
                return One(ConvertNodeValue(text, type));

            var atoms = _nodeAtoms ??= new (string, NodeConversion)[2048];
            ref var slot = ref atoms[index & (atoms.Length - 1)];
            // Value indexes can collide across documents and across conversions.
            if (!ReferenceEquals(slot.Source, text) || slot.Value.Atom.Type != type)
                slot = (text, new NodeConversion(ConvertNodeValue(text, type)));
            return slot.Value;
        }

        private static AtomicValue ConvertNodeValue(string text, AtomicType type) =>
            type == AtomicTypes.String ? AtomicValue.OfString(CodepointKeyString(text)) :
            type == AtomicTypes.Integer ? IntegerFromNode(text) : Casting.FromString(text, type);

        private static AtomicValue IntegerFromNode(string text) =>
            Lexical.TryParseInteger(text, out BigInteger value)
                ? AtomicValue.OfInteger(value)
                : Casting.FromString(text, AtomicTypes.Integer);

        public IList<XPathItem> X31Cast(IList<XPathItem> seq, double targetId, bool allowEmpty)
        {
            var target = (CastTarget)Constant((int)targetId);
            // A single untyped node can be converted without an intermediate atom.
            if (target.Kind == CastKind.Atomic && (target.Type == AtomicTypes.Integer || target.Type == AtomicTypes.Decimal) &&
                seq.Count == 1 && seq[0] is XPathNavigator node && Xsl3.Schema.SchemaTypes.TypeOf(node) == null)
            {
                // Integer casts alone (e.g. sequential row IDs) do not justify
                // probing the tree cache. Reuse it once a key or decimal built it.
                if (target.Type == AtomicTypes.Integer && _nodeAtoms == null)
                    return One(IntegerFromNode(node.Value));
                return NodeConversionFor(node, target.Type);
            }
            AtomicValue? a = Sequences.AtomizeOptional(seq, "the operand of a cast");
            if (a == null)
            {
                return allowEmpty ? Sequences.Empty : throw Err.XPTY0004($"An empty sequence can't be cast to {target.Name}");
            }
            return target.Apply(a);
        }

        public bool X31Castable(IList<XPathItem> seq, double targetId, bool allowEmpty)
        {
            var target = (CastTarget)Constant((int)targetId);
            IList<XPathItem> atomized = Sequences.Atomize(seq);
            if (atomized.Count == 0)
            {
                return allowEmpty;
            }
            return atomized.Count == 1 && target.IsCastable((AtomicValue)atomized[0]);
        }

        public bool X31InstanceOf(IList<XPathItem> seq, double typeId) => ((SequenceTypeTest)Constant((int)typeId)).Matches(seq);

        public IList<XPathItem> X31Treat(IList<XPathItem> seq, double typeId)
        {
            var type = (SequenceTypeTest)Constant((int)typeId);
            return type.Matches(seq) ? seq : throw new XdmException("XPDY0050", $"The value does not match the type {type} required by 'treat as'");
        }

        // ------------------------------------------------------------ function calls

        public IList<XPathItem> X31Call0(double id, double sc) => Call(id, sc);

        public IList<XPathItem> X31Call1(double id, double sc, IList<XPathItem> a) => Call(id, sc, a);

        public IList<XPathItem> X31Call2(double id, double sc, IList<XPathItem> a, IList<XPathItem> b) => Call(id, sc, a, b);

        public IList<XPathItem> X31Call3(double id, double sc, IList<XPathItem> a, IList<XPathItem> b, IList<XPathItem> c) => Call(id, sc, a, b, c);

        public IList<XPathItem> X31Call4(double id, double sc, IList<XPathItem> a, IList<XPathItem> b, IList<XPathItem> c, IList<XPathItem> d) => Call(id, sc, a, b, c, d);

        public IList<XPathItem> X31Call5(double id, double sc, IList<XPathItem> a, IList<XPathItem> b, IList<XPathItem> c, IList<XPathItem> d, IList<XPathItem> e) => Call(id, sc, a, b, c, d, e);

        private IList<XPathItem> Call(double id, double sc, params IList<XPathItem>[] args)
        {
            // Long XPath loops call functions, not templates: honour cancellation here too.
            XmlQueryRuntime.CheckCancellation();
            IList<XPathItem> result = FunctionLibrary.ById((int)id).Invoke(X31ContextFor(sc), args);
            return Unshared(result, args);
        }
    }
}
