using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Library;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: CMP-HIL-022(1)
        private IrExpression LibraryCall(Op op, string name)
        {
            var lib = owner.library;
            // spec: CMP-HIL-022(1). The two-number helper handles
            // signed zero and NaN without materializing a rest array.
            if (name is "Math.min" or "Math.max" &&
                op.Parts is [{ Kind: PartKind.Item, Value: var x }, { Kind: PartKind.Item, Value: var y }] &&
                x.TypeOf.Only(Kinds.Number) && y.TypeOf.Only(Kinds.Number))
            {
                var firstNumber = Fit(Value(x), IrType.Number);
                var secondNumber = Fit(Value(y), IrType.Number);
                return name == "Math.min" ? lib.Min(firstNumber, secondNumber) : lib.Max(firstNumber, secondNumber);
            }
            if (name is "Math.min" or "Math.max" or "Math.hypot")
            {
                var numbers = Gather(op, IrType.ArrayOf(IrType.Number));
                return name == "Math.min" ? lib.MinOf(numbers) : name == "Math.max" ? lib.MaxOf(numbers) : lib.Hypot(numbers);
            }
            if (name is "String.fromCodePoint" or "String.fromCharCode" && op.Parts.Any(p => p.Kind == PartKind.Spread))
                return SpreadPoints(op, name == "String.fromCharCode");
            name = GlobalName(name);
            if (name == "Object.assign") return AssignMembers(op);
            if (name is "setTimeout" or "setInterval" or "clearTimeout" or "clearInterval")
                return Timer(op, name);
            // spec: INTRINSIC-013(5). Gather every argument before the
            // typed constructor converts the items to its storage.
            if (name.EndsWith(".of", StringComparison.Ordinal) && ByteKind(name[..^3], out var arrayKind) &&
                arrayKind.IsTypedArray() && op.Parts.Any(p => p.Kind == PartKind.Spread))
                return ByteNew(arrayKind, [Gather(op, IrType.ArrayOf(ByteItem(arrayKind)))]);
            var args = Arguments(op);
            var first = args.FirstOrDefault() ?? new IrExpression.Null(Any);
            var second = args.Length > 1 ? args[1] : Num(0);
            // spec: TS-LIBRARY-006(7)
            if (name == "Math.sumPrecise" && args.Length == 1)
                return lib.SumPrecise(Collect(first, IrType.ArrayOf(IrType.Number)));
            if (op.Operands is [var input] && input is not Operand.Outside && op.Name is { } methodName &&
                ByteKinds(input) is { } kinds)
                return OnBytes(op, Receiver(input), kinds, (view, tag) => ByteMethod(op, view, tag, methodName, args));
            // spec: TS-BYTES-006(3). The profile declares shared methods on the typed array base.
            if (name.StartsWith("ProfileTypedArray.", StringComparison.Ordinal) && op.Operands is [var bytes] &&
                Receiver(bytes) is var view && owner.ByteKind(view.Type) is { } tag && tag.IsTypedArray())
                return ByteMethod(op, view, tag, name["ProfileTypedArray.".Length..], args);
            if (name == "BigInt" || name.StartsWith("BigInt.", StringComparison.Ordinal)) return BigMethod(op, name, args);
            if (name == "Symbol" || name.StartsWith("Symbol.", StringComparison.Ordinal)) return SymbolCall(op, name, first);
            if (name.IndexOf('.') is > 0 and var dot && ByteKind(name[..dot], out var kind))
                return ByteCall(op, kind, name[(dot + 1)..], args);
            if (name == "Date") return CurrentDateText();
            if (name.StartsWith("Date.", StringComparison.Ordinal)) return DateCall(op, name[5..], args);
            // A mapped library type such as Readonly<Date> can supply the method.
            if (op.Operands is [var receiver] && receiver.TypeOf.Shape?.Value is Hil.HilShapes.Builtin { Name: "Date" } &&
                name.LastIndexOf('.') is > 0 and var separator)
                return DateCall(op, name[(separator + 1)..], args);
            if (name == "RegExp") return NewRegex(args, construct: false);
            if (name.StartsWith("RegExp.", StringComparison.Ordinal) && op.Operands.Count > 0) return MatchRegex(name, Receiver(op.Operands[0]), args);
            if (name is "JSON.parse" or "JSON.stringify") return Json(name, args);
            if (name == "Object.hasOwn" && args.Length == 2) return OwnKey(op, first, second);
            if (name == "Object.fromEntries" && args.Length == 1) return FromEntries(op, first);
            if (name is "Object.keys" or "Object.values" or "Object.entries")
                return Enumerate(name, first, name == "Object.entries" ? StorageOf(op) : TypeOf(op.Result!.Type), op.Parts is [var only] ? only.Value : null);
            // spec: CMP-HIL-022(1). A stored constructor still
            // supplies its static methods, without a text receiver.
            if (name.StartsWith("String.", StringComparison.Ordinal) && op.Operands is [not Operand.Outside] &&
                owner.LibraryAlias(function, op.Operands[0]) != "String")
                return TextOperation(name[7..], Receiver(op.Operands[0]), args);
            if (name.StartsWith("Number.to", StringComparison.Ordinal) && op.Operands.Count == 1)
            {
                var n = Fit(Receiver(op.Operands[0]), IrType.Number);
                if (name == "Number.toString")
                {
                    if (args.Length == 0 || first is IrExpression.Number { Value: 10 }) return NumberText(n);
                    return NumberDigits(n, first);
                }
                // spec: TS-ARRAY-023(1). An omitted or undefined
                // fraction count means zero, before checking the range.
                if (name == "Number.toFixed")
                {
                    var digits = OptionalArgument(args, 0, Num(0));
                    var places = Cond(Ne(digits, digits), Num(0), Trunc(digits));
                    RangeError(Or(Lt(places, Num(0)), Gt(places, Num(100))), "Invalid digits for toFixed: use a whole number from 0 to 100.");
                    return Cond(Ge(lib.Abs(n), Num(1e21)), NumberText(n), lib.FormatNumber("toFixed", n, places));
                }
                // spec: CMP-HIL-022(9). Both methods return the
                // nonfinite spelling before testing the digit range.
                if (name is "Number.toPrecision" or "Number.toExponential")
                {
                    var ordinary = NumberText(n);
                    IrExpression DefaultFormat() => name == "Number.toPrecision" ? ordinary : ShortExponential(n);
                    var formatted = args.Length == 0 ? DefaultFormat() :
                        first.Type == IrType.Number ? lib.FormatNumber(name[7..], n, first) :
                        Cond(Missing(first), DefaultFormat(), lib.FormatNumber(name[7..], n, Fit(first, IrType.Number)));
                    return Cond(Ne(Sub(n, n), Num(0)), ordinary, formatted);
                }
            }
            if (name.StartsWith("Math.", StringComparison.Ordinal)) return MathResult(name[5..], args);
            if (name == "String.fromCodePoint")
                foreach (var arg in args)
                {
                    if (arg.Type != IrType.Number) throw new NotYetException("a code point that needs conversion");
                    RangeError(Not(And(And(Ge(arg, Num(0)), Le(arg, Num(0x10ffff))), Eq(arg, Trunc(arg)))), "Invalid code point");
                }
            return name switch
            {
                "request" when args.Length == 1 && first.Type == IrType.String =>
                    owner.RuntimeCall("isolates.ts", "request", IrType.String, [first]),
                "String" => args.Length == 0 ? Text("") : ExplicitText(first),
                "Boolean" => Truth(first),
                "Number" when first.Type == owner.date => Time(first),
                "Number" when args.Length == 0 => Num(0),
                "Number" when first.Type == IrType.Number => first,
                "Number" when first.Type == IrType.Boolean => Cond(first, Num(1), Num(0)),
                "Number" when first.Type == IrType.String => lib.ParseFloat(first, true),
                "Number" when first.Type == IrType.String.OrNull() => OpenNumber(Fit(first, Any)),
                "Number" when first.Type == IrType.BigInt => Intrinsic(Caldril.Rmod.IntrinsicId.BigIntToF64, IrType.Number, first),
                "Number" when first.Type.Kind == IrTypeKind.Object => OpenNumber(first),
                "Number.parseFloat" or "parseFloat" when first.Type == IrType.String => lib.ParseFloat(first),
                "Number.parseInt" or "parseInt" when first.Type == IrType.String && second.Type == IrType.Number =>
                    owner.RuntimeCall("number.ts", "parseInteger", IrType.Number, [first, second, True]),
                "Number.isNaN" => NumberTest(lib.IsNaN),
                "Number.isInteger" => NumberTest(lib.IsInteger),
                "Number.isSafeInteger" => NumberTest(lib.IsSafeInteger),
                "Number.isFinite" => NumberTest(lib.IsFinite),
                "isNaN" when first.Type == IrType.Number => lib.IsNaN(first),
                "isFinite" when first.Type == IrType.Number => lib.IsFinite(first),
                // spec: TS-LIBRARY-010(4). The global forms convert
                // the value before the test.
                "isFinite" => lib.IsFinite(OpenNumber(Fit(first, Any))),
                "isNaN" => lib.IsNaN(OpenNumber(Fit(first, Any))),
                "Object.is" when args.Length == 2 => SameValue(first, second),
                "String.fromCodePoint" => Joined([.. args.Select(lib.UnitFromCodePoint)]),
                "String.fromCharCode" when args.All(static arg => arg.Type == IrType.Number) => Joined([.. args.Select(lib.UnitFromCharCode)]),
                "encodeURI" or "decodeURI" or "encodeURIComponent" or "decodeURIComponent" => UriText(TextOf(first), name),
                _ => throw new NotYetException($"`{name}`"),
            };

            IrExpression NumberTest(Func<IrExpression, IrExpression> test) => first.Type == IrType.Number ? test(first)
                : first.Type.Kind == IrTypeKind.Object ? And(Is(first, IrTypeOfKind.Number), test(AsNumber(first))) : False;
        }

        // spec: TS-NUMBER-004(16)
        private IrExpression SameValue(IrExpression first, IrExpression second)
        {
            return Cond(And(Is(first, IrTypeOfKind.Number), Is(second, IrTypeOfKind.Number)),
                    owner.library.SameNumber(AsNumber(first), AsNumber(second)), SameIdentity(first, second));

        }

        private static IrExpression AsNumber(IrExpression x) => x.Type == IrType.Number ? x :
            x.Type.Kind == IrTypeKind.Object ? new IrExpression.Narrow(x, IrType.Number) : Num(0);

        // INTRINSIC-STRING-025: what leaves the program is text without halves of pairs.
        private static IrExpression WellFormed(IrExpression text) => Intrinsic(Caldril.Rmod.IntrinsicId.StringWellFormed, IrType.String, text);

        // Text by UTF-16 units, as JavaScript counts it (RuntimeLibrary.Units.cs). `for (const c of text)` alone goes by code points.
        // A forwarded optional parameter can be undefined at run time.
        // Test the saved argument before narrowing it for the library.
        private IrExpression OptionalArgument(IrExpression[] args, int index, IrExpression fallback)
        {
            if (index >= args.Length || args[index] is IrExpression.Null { Which: IrAbsence.Undefined }) return fallback;
            var value = args[index];
            var present = Fit(value, fallback.Type);
            return value.Type.IsNullable ? Cond(Missing(value), fallback, present) : present;
        }

        // spec: CMP-HIL-022(2)
        private IrExpression TextOperation(string name, IrExpression text, params IrExpression[] args)
        {
            if (name is "sort" or "toSorted") return owner.library.ArraySortStrings(text, name == "toSorted");
            if (text.Type != IrType.String) throw new NotYetException("a text method on a different value");
            var lib = owner.library;
            // spec: CMP-HIL-022(4). Prelude byte offsets retain their checked i32 operands.
            if (owner.runtimeFunctions.Contains(function) && name != "concat" && Library.StringMethods.All.TryGetValue(name, out var intrinsic))
            {
                if (args.Length != intrinsic.Parameters.Length) throw new NotYetException("the arity of String." + name);
                for (var i = 0; i < args.Length; i++)
                {
                    var type = intrinsic.Parameters[i].IsOffset ? IrType.Number : IrType.String;
                    args[i] = Library.StringMethods.Operand(name, intrinsic, i, Fit(args[i], type));
                }
                return intrinsic.Build(text, args);
            }
            if (PatternMethod(name, text, args) is { } matched) return matched;
            var end = Num(double.PositiveInfinity);
            IrExpression Arg(int i, IrExpression fallback) => OptionalArgument(args, i, fallback);
            IrExpression Position() => Arg(0, Num(0));
            IrExpression Search() => Arg(0, Text("undefined"));
            if (name == "repeat")
            {
                var count = Trunc(Position());
                RangeError(Or(Lt(count, Num(0)), Gt(count, Num(int.MaxValue))), "Invalid repeat count");
            }
            // spec: INTRINSIC-STRING-020(2). The VM sees the full context of each sigma.
            return name switch
            {
                "length" => RuntimeLibrary.UnitLength(text),
                "index" => Cond(And(And(Ge(Position(), Num(0)), Lt(Position(), RuntimeLibrary.UnitLength(text))), Eq(Trunc(Position()), Position())),
                    lib.UnitCharAt(text, Position()), new IrExpression.Trap(IrType.String, TrapCode.InvalidArray, $"{here}: InRange")),
                "compare" => RuntimeLibrary.UnitCompare(text, args[0]),
                "point" => lib.UnitPointAt(text, Position()),
                "charAt" => lib.UnitCharAt(text, Position()),
                "charCodeAt" => lib.UnitCharCodeAt(text, Position()),
                "at" => lib.UnitAtOrAbsent(text, Position(), true),
                "codePointAt" => lib.UnitCodePointAtOrAbsent(text, Position()),
                "slice" => lib.UnitSlice(text, Position(), Arg(1, end)),
                "substring" => lib.UnitSubstring(text, Position(), Arg(1, end)),
                "includes" => lib.UnitIncludes(text, Search(), Arg(1, Num(0))),
                "startsWith" => lib.UnitStartsWith(text, Search(), Arg(1, Num(0))),
                "endsWith" => lib.UnitEndsWith(text, Search(), Arg(1, end)),
                "indexOf" => lib.UnitIndexOf(text, Search(), Arg(1, Num(0))),
                "lastIndexOf" => lib.UnitLastIndexOf(text, Search(), Arg(1, end)),
                "trim" => lib.UnitTrim(text, true, true),
                "trimStart" => lib.UnitTrim(text, true, false),
                "trimEnd" => lib.UnitTrim(text, false, true),
                "toLowerCase" => RuntimeLibrary.ToLowerCase(text),
                "toUpperCase" => RuntimeLibrary.ToUpperCase(text),
                "padStart" => lib.UnitPad(text, Position(), Arg(1, Text(" ")), true),
                "padEnd" => lib.UnitPad(text, Position(), Arg(1, Text(" ")), false),
                "localeCompare" => lib.Collate(text, Search()),
                "repeat" => lib.UnitRepeat(text, Trunc(Position())),
                "split" when args is [IrExpression.String separator] => lib.UnitSplit(text, separator, Num(uint.MaxValue)),
                "split" => lib.UnitSplitOptional(text, args.Length == 0 ? new IrExpression.Null(IrType.String.OrNull()) :
                    Fit(args[0], IrType.String.OrNull()), Arg(1, Num(uint.MaxValue))),
                "toWellFormed" => WellFormed(text),
                "isWellFormed" => Eq(WellFormed(text), text),
                "toString" or "valueOf" => text,
                "concat" => Joined([text, .. args.Select(a => TextOf(a))]),
                _ => throw new NotYetException("String." + name),
            };
        }
    }
}
