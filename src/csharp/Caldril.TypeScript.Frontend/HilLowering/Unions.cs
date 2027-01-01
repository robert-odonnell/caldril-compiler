using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.Rmod;
using Caldril.Shapes;
using Operand = Caldril.Hil.Operand;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: INTRINSIC-CORE-003(1). Observe T through the linked argument.
        // The carrier preserves null and undefined and boxes scalars, including zero and false.
        private static IrExpression InUnionCarrier(IrExpression value) =>
            value.Type.IsTypeParameter ? new IrExpression.Inject(value, Any) : value;

        private static IrExpression.IsAbsence Missing(IrExpression x) => new IrExpression.IsAbsence(x, IrAbsence.Undefined);
        private static IrExpression.IsAbsence Null(IrExpression x) => new IrExpression.IsAbsence(x, IrAbsence.Null);
        private static IrExpression.TypeOf Is(IrExpression x, IrTypeOfKind kind) => new IrExpression.TypeOf(x, kind);

        private Dictionary<Caldril.Hil.Op, IrLocal>? typeTests;

        // spec: CMP-HIL-011(4). If the only observation of typeof is
        // comparison with a primitive tag, save that test at the original
        // evaluation point. "object" also includes null and needs KindOf.
        private void TypeName(Caldril.Hil.Op op)
        {
            var value = Inspect(op.Operands[0]);
            if (value.Type.IsTypeParameter)
            {
                var held = Local("observed", Any);
                body.Add(Set(held, InUnionCarrier(value)));
                value = Get(held);
            }
            if (owner.project?.Debug != true && op.Relies == Relies.None && op.Result is { } result &&
                Users[result].Take(2).ToArray() is [{ Kind: OpKind.Same, Operands: [var a, var b] } same] &&
                (a == result || b == result) && (a == result ? b : a) is Operand.Constant { Kinds: Kinds.String } literal)
            {
                IrExpression? test = Hil.HilBuilder.Unescaped(literal.Text) switch
                {
                    "boolean" => Is(value, IrTypeOfKind.Boolean),
                    "number" => Is(value, IrTypeOfKind.Number),
                    "string" => Is(value, IrTypeOfKind.String),
                    "bigint" => Is(value, IrTypeOfKind.BigInt),
                    "function" => Is(value, IrTypeOfKind.Function),
                    "undefined" => Missing(value),
                    _ => null,
                };
                if (test != null)
                {
                    var saved = Local("typeof", IrType.Boolean);
                    body.Add(Set(saved, test));
                    (typeTests ??= [])[same] = saved;
                    return;
                }
            }
            Gives(op, KindOf(value));
        }

        private IrExpression KindOf(IrExpression x) =>
            Cond(IsSymbol(x), Text("symbol"),
            Cond(Is(x, IrTypeOfKind.BigInt), Text("bigint"),
            Cond(Missing(x), Text("undefined"),
            Cond(Is(x, IrTypeOfKind.Boolean), Text("boolean"),
            Cond(Is(x, IrTypeOfKind.Number), Text("number"),
            Cond(Is(x, IrTypeOfKind.String), Text("string"),
            Cond(Is(x, IrTypeOfKind.Function), Text("function"), Text("object"))))))));

        private IrExpression Truth(IrExpression x) => x.Type.Kind switch
        {
            _ when x.Type.IsTypeParameter => OpenTruth(x),
            IrTypeKind.Boolean => x,
            IrTypeKind.BigInt when x.Type.IsNullable => And(Not(new IrExpression.IsNull(x)), BigTruth(new IrExpression.Narrow(x, IrType.BigInt))),
            IrTypeKind.BigInt => BigTruth(x),
            IrTypeKind.Number => Or(Lt(x, Num(0)), Gt(x, Num(0))),
            IrTypeKind.String when !x.Type.IsNullable => Ne(ByteLength(x), Num(0)),
            IrTypeKind.String => And(Not(new IrExpression.IsNull(x)), Truth(new IrExpression.Narrow(x, IrType.String))),
            IrTypeKind.Object => Cond(Is(x, IrTypeOfKind.BigInt), BigTruth(new IrExpression.Narrow(x, IrType.BigInt)),
                Cond(Is(x, IrTypeOfKind.Number), Truth(new IrExpression.Narrow(x, IrType.Number)),
                Cond(Is(x, IrTypeOfKind.Boolean), new IrExpression.Narrow(x, IrType.Boolean),
                Cond(Is(x, IrTypeOfKind.String), Truth(new IrExpression.Narrow(x, IrType.String)), Not(new IrExpression.IsNull(x)))))),
            _ when x.Type.IsReference => Not(new IrExpression.IsNull(x)),
            _ => throw new NotYetException($"the truth of a {x.Type.Kind}"),
        };

        private IrExpression.Let OpenTruth(IrExpression value)
        {
            var held = Local("observed", Any);
            return new IrExpression.Let(held, InUnionCarrier(value), Truth(Get(held)));
        }

        private IrExpression TextOf(IrExpression x, bool console = false) => x.Type.Kind switch
        {
            IrTypeKind.String when !x.Type.IsNullable => x,
            IrTypeKind.Number when console => Cond(And(Eq(x, Num(0)), Lt(Div(Num(1), x), Num(0))), Text("-0"), NumberText(x)),
            IrTypeKind.Number => NumberText(x),
            IrTypeKind.BigInt when x.Type.IsNullable => Cond(Missing(x), Text("undefined"), Cond(Null(x), Text("null"),
                BigText(new IrExpression.Narrow(x, IrType.BigInt), console))),
            IrTypeKind.BigInt => BigText(x, console),
            IrTypeKind.Boolean => Cond(x, Text("true"), Text("false")),
            IrTypeKind.Function when console && !x.Type.IsNullable => Text("[Function]"),
            IrTypeKind.String or IrTypeKind.Object => Cond(Missing(x), Text("undefined"), Cond(Null(x), Text("null"),
                x.Type.Kind == IrTypeKind.String ? new IrExpression.Narrow(x, IrType.String) :
                Cond(Is(x, IrTypeOfKind.BigInt), BigText(new IrExpression.Narrow(x, IrType.BigInt), console),
                Cond(Is(x, IrTypeOfKind.Number), TextOf(new IrExpression.Narrow(x, IrType.Number), console),
                Cond(Is(x, IrTypeOfKind.Boolean), TextOf(new IrExpression.Narrow(x, IrType.Boolean)),
                    new IrExpression.Narrow(x, IrType.String)))))),
            _ when x.Type == owner.date => Calendar("dateText", IrType.String, Time(x), Text("toString")),
            _ when owner.IsRegex(x.Type, false) => RegexCall("toText", IrType.String, x),
            _ => throw new NotYetException($"the text of a {x.Type.Kind}"),
        };

        private IrExpression Show(Operand operand)
        {
            var value = Value(operand);
            if (owner.TableOf(value.Type) is { IsWeak: false }) return ShowOpen(value, 0);
            if (owner.TableOf(value.Type) is { IsWeak: true }) return Display(value, 0);
            if (owner.IsRegex(value.Type, false)) return TextOf(value);
            if (value.Type.IsArray || value.Type.Kind is IrTypeKind.Class or IrTypeKind.Foreign) return Display(value, 0);
            // spec: TS-ASYNC-005(24). A missing task retains its
            // particular absence until it is displayed.
            if (value.Type.Kind == IrTypeKind.Task) return Display(value, 0);
            // spec: TS-VALUE-011(21). A void callback can return an object.
            if (value.Type.Kind == IrTypeKind.Object && (operand.TypeOf.May(Kinds.Held) || operand.TypeOf.Only(Kinds.Undefined)))
                return ShowOpen(value, 0);
            return ExplicitText(value, true);
        }

        // A carrier test alone cannot distinguish the two absences, or a literal from the rest of its kind.
        // spec: CMP-HIL-011(4)
        private IrExpression Holds(IrExpression x, Ty type)
        {
            // The positions of a tuple belong to its type as it was written, before it is taken apart.
            var whole = Hil.HilShapes.FixedTuple(type);
            var tests = type.Arms.Select(Matches).ToList();
            return tests.Count == 0 ? False : tests.Aggregate(Or);

            IrExpression Matches(Ty arm) => arm switch
            {
                Atom { Tag: Kind.Undefined } => Missing(x),
                Atom { Tag: Kind.Null } => Null(x),
                Atom { Tag: Kind.Unknown } => True,
                Atom { Tag: Kind.Never } => False,
                // spec: CMP-HIL-005(3). Compare exactly, including beyond the binary64 integer range.
                Atom { Literal: System.Numerics.BigInteger integer } => Cond(Is(x, IrTypeOfKind.BigInt),
                    Eq(new IrExpression.Int32ToNumber(Intrinsic(IntrinsicId.BigIntCompare, IrType.Int32,
                        Fit(x, IrType.BigInt), owner.BigLiteral(integer.ToString(System.Globalization.CultureInfo.InvariantCulture) + "n"))), Num(0)), False),
                Atom { Literal: string s } => Eq(x, Text(s)),
                Atom { Literal: double n } => Eq(x, Num(n)),
                Atom { Literal: bool b } => Eq(x, b ? True : False),
                Atom { Tag: Kind.BigInt, Literal: null } => Is(x, IrTypeOfKind.BigInt),
                Atom { Tag: Kind.Symbol } => IsSymbol(x),
                Atom { Tag: Kind.Number } => Is(x, IrTypeOfKind.Number),
                Atom { Tag: Kind.String } => Is(x, IrTypeOfKind.String),
                Atom { Tag: Kind.Boolean } => Is(x, IrTypeOfKind.Boolean),
                // spec: TS-ASYNC-005(7). A caught reason can be an instance of an Error subclass.
                // spec: TS-ASYNC-008(11). Check the task now. Its
                // view checks the result when the caller awaits it.
                // spec: TS-FUNCTION-012(26). A fixed tuple has the
                // ordinary call signature. Variable rest also needs
                // proof of the packing convention, absent in an object.
                Hil.HilShapes.Callable when owner.TypeOf(arm) is var fn && !owner.rest.Contains(fn.Index) =>
                    new IrExpression.HasType(Fit(x, Any), fn),
                // spec: TS-ITERATION-006(9), TS-FUNCTION-006(4).
                // The carrier proves the kind of source. Each capture
                // or yield is checked when consumed.
                Hil.HilShapes.Builtin { Name: "RegExpExecArray" or "RegExpMatchArray" } =>
                    new IrExpression.HasType(Fit(x, Any), owner.RegexClass(true)),
                // spec: CMP-HIL-005(3). Ask the iterator reader which
                // sources it accepts without consuming or replacing them.
                Hil.HilShapes.Builtin { Name: "Iterable" } => IsIterableSource(x),
                Hil.HilShapes.Builtin { Name: "Generator" } =>
                    new IrExpression.HasType(Fit(x, Any), owner.GeneratorMarker()),
                // spec: CMP-HIL-005(3), CMP-HIL-018(6). Async generators
                // use the request queue to advance their cursor.
                Hil.HilShapes.Builtin { Name: "AsyncGenerator" } =>
                    new IrExpression.HasType(Fit(x, Any), owner.AsyncIterator()),
                Hil.HilShapes.Builtin { Name: "Promise" } => new IrExpression.HasType(Fit(x, Any), owner.TypeOf(arm)),
                Hil.HilShapes.Builtin error when IsError(error.Name) => new IrExpression.InstanceOf(Fit(x, Any), owner.ErrorClass(error.Name)),
                Hil.HilShapes.Handle when owner.project != null => new IrExpression.HasType(Fit(x, Any), owner.TypeOf(arm)),
                View { ClassName: not null } => new IrExpression.HasType(x, owner.TypeOf(arm)),
                View view when CauseOnly(view) || ErrorTextView(view) =>
                    Or(new IrExpression.InstanceOf(Fit(x, Any), owner.ErrorClass("Error")), MatchesView(x, view)),
                // spec: TS-ASSIGN-011(9). A dictionary needs its
                // key and value slots as well as the dictionary marker.
                View { Ordered.Length: 0, Tail.Kind: TailKind.Dictionary } view when owner.TypeOf(arm) is var map =>
                    And(new IrExpression.HasType(Fit(x, Any), map), And(
                        Caldril.TypeScript.Runtime.RuntimeLibrary.IsDictionary(new IrExpression.Narrow(Fit(x, Any), map)),
                        view.Facts.DictionaryBound is { } held && owner.tableEntries.Contains(held) ? EntriesHold(new IrExpression.Narrow(Fit(x, Any), map), held) : True)),
                View record => MatchesView(x, record),
                Sequence list when owner.tableItems.Contains(list.Item) && owner.TypeOf(arm) == IrType.ArrayOf(Any) =>
                    ItemsHold(x, list.Item, whole ?? Hil.HilShapes.FixedTuple(list)),
                Sequence => new IrExpression.HasType(x, owner.TypeOf(arm)),
                _ => throw new NotYetException("a test of a structural type"),
            };
        }

        // Removing just the absences leaves the original value and its type intact.
        // spec: CMP-HIL-005(5)
        private static bool OnlyPresence(Caldril.Hil.Op op, TypeRef result)
        {
            if (op.Detail == "!") return true;
            if (op.From?.Shape?.Value is not { } source || result.Shape?.Value is not { } target) return false;
            return source.Arms.Any(t => t == Ty.Null || t == Ty.Undefined) &&
                source.Arms.Where(t => t != Ty.Null && t != Ty.Undefined).SequenceEqual(target.Arms);
        }

        // spec: CMP-HIL-005(8)
        private void Check(IrExpression value, TypeRef type, Relies why, Operand? result = null)
        {
            if (type.Shape?.Value is not { } shape) throw new NotYetException("a check without a shape");
            // spec: TS-ITERATION-006(9). Passing the match as an
            // iterable of strings relies on every capture being text.
            if (why == Relies.LibraryHolds && owner.IsRegex(value.Type, true) &&
                shape.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: "Iterable", Arguments: [var item, ..] }] && item == Ty.String)
            {
                body.Add(Do(Texts(value)));
                return;
            }
            var message = why == Relies.ClaimHolds ? $"{here}: expected a value of type {type.Text}" : $"{here}: {why} for {type.Text}";
            body.Add(IrCode.If(Not(Holds(value, shape)), new IrStatement.Trap(TrapCode.TypeMismatch, message)));
        }
    }
}
