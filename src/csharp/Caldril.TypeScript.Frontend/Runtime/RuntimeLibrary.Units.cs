using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Runtime;

// The string methods as JavaScript has them, by UTF-16 units, over the unit intrinsics (INTRINSIC-STRING-021 to INTRINSIC-STRING-024).
// The methods of RuntimeLibrary.Strings.cs count code points; a program uses the ones or the others.
//
// A position is a number of the program: it is cut to a whole one first, and where it lies outside the text each method says what
// happens. Only then is it an index of the VM's, which stops for one that is outside.
public sealed partial class RuntimeLibrary
{
    private static IrExpression.Convert Whole(IrExpression number) => new IrExpression.Convert(number, IrType.I32);

    private static IrExpression.Convert Counted(IntrinsicId id, params IrExpression[] arguments) => new IrExpression.Convert(Intrinsic(id, IrType.I32, arguments), IrType.Number);

    // s.length
    public static IrExpression UnitLength(IrExpression text) => Counted(IntrinsicId.StringUnitLength, text);

    // The unit at an index that is inside the text, and the units between two that are in it.
    private static IrExpression.Convert UnitThere(IrExpression text, IrExpression index) => Counted(IntrinsicId.StringUnitAt, text, Whole(index));

    private static IrExpression UnitsThere(IrExpression text, IrExpression from, IrExpression to) => Intrinsic(IntrinsicId.StringUnitSlice, IrType.String, text, Whole(from), Whole(to));

    // @caldril-difference TSD-002. Both < and default sort compare UTF-16 units.
    public static IrExpression UnitCompare(IrExpression left, IrExpression right) => Counted(IntrinsicId.StringUnitCompare, left, right);

    private static IrExpression AtLeast(IrExpression value, double least) => Cond(Lt(value, Num(least)), Num(least), value);

    private static IrExpression AtMost(IrExpression value, IrExpression most) => Cond(Gt(value, most), most, value);

    private static IrExpression IsOutside(IrLocal position, IrExpression text) => Or(Lt(Get(position), Num(0)), Ge(Get(position), UnitLength(text)));

    // s.charCodeAt(position): NaN outside the text.
    public IrExpression UnitCharCodeAt(IrExpression text, IrExpression position) => Invoke("Units.charCodeAt", IrType.Number, [text, position], f =>
    {
        var (s, at) = (f.Parameter("text", IrType.String), f.Parameter("position", IrType.Number));
        return [Set(at, ToIntegerOrInfinity(at)), Return(Cond(IsOutside(at, Get(s)), Num(NaN), UnitThere(Get(s), Get(at))))];
    });

    // s.charAt(position): "" outside the text.
    public IrExpression UnitCharAt(IrExpression text, IrExpression position) => Invoke("Units.charAt", IrType.String, [text, position], f =>
    {
        var (s, at) = (f.Parameter("text", IrType.String), f.Parameter("position", IrType.Number));
        return [Set(at, ToIntegerOrInfinity(at)), Return(Cond(IsOutside(at, Get(s)), Text(""), UnitsThere(Get(s), Get(at), Add(Get(at), Num(1)))))];
    });

    // s[index] and s.at(index), which counts a negative one from the end: undefined outside the text.
    public IrExpression UnitAtOrAbsent(IrExpression text, IrExpression index, bool fromEnd) => Invoke(fromEnd ? "Units.at" : "Units.index", IrType.String.OrNull(), [text, index], f =>
    {
        var (s, at) = (f.Parameter("text", IrType.String), f.Parameter("index", IrType.Number));
        var absent = new IrExpression.Null(IrType.String.OrNull());
        return
        [
            // `s[0.5]` is no position, and `s.at(0.5)` is 0.
            fromEnd ? Set(at, ToIntegerOrInfinity(at)) : If(Ne(Get(at), Floor(Get(at))), Return(absent)),
            .. fromEnd ? new[] { If(Lt(Get(at), Num(0)), Set(at, Add(Get(at), UnitLength(Get(s))))) } : [],
            Return(Cond(IsOutside(at, Get(s)), absent, new IrExpression.Inject(UnitsThere(Get(s), Get(at), Add(Get(at), Num(1))), IrType.String.OrNull()))),
        ];
    });

    // s.codePointAt(position): -1 outside the text, for which the caller gives undefined. Half of a pair is what it is.
    public IrExpression UnitCodePointAt(IrExpression text, IrExpression position) => Invoke("Units.codePointAt", IrType.Number, [text, position], f =>
    {
        var (s, at) = (f.Parameter("text", IrType.String), f.Parameter("position", IrType.Number));
        var (first, second) = (f.Local("first", IrType.Number), f.Local("second", IrType.Number));
        return
        [
            Set(at, ToIntegerOrInfinity(at)),
            If(IsOutside(at, Get(s)), Return(Num(-1))),
            Set(first, UnitThere(Get(s), Get(at))),
            If(Or(Or(Lt(Get(first), Num(0xD800)), Gt(Get(first), Num(0xDBFF))), Ge(Add(Get(at), Num(1)), UnitLength(Get(s)))), Return(Get(first))),
            Set(second, UnitThere(Get(s), Add(Get(at), Num(1)))),
            If(Or(Lt(Get(second), Num(0xDC00)), Gt(Get(second), Num(0xDFFF))), Return(Get(first))),
            Return(Add(Add(Mul(Sub(Get(first), Num(0xD800)), Num(0x400)), Sub(Get(second), Num(0xDC00))), Num(0x10000))),
        ];
    });

    public IrExpression UnitCodePointAtOrAbsent(IrExpression text, IrExpression position) => Invoke("Units.codePointAtOrAbsent", Presence.OrAbsent.Carrier(IrType.Number), [text, position], f =>
    {
        var (s, at, found) = (f.Parameter("text", IrType.String), f.Parameter("position", IrType.Number), f.Local("found", IrType.Number));
        var result = Presence.OrAbsent.Carrier(IrType.Number);
        return [Set(found, UnitCodePointAt(Get(s), Get(at))), Return(Cond(Lt(Get(found), Num(0)), new IrExpression.Null(result), new IrExpression.Inject(Get(found), result)))];
    });

    // spec: INTRINSIC-STRING-022(1). The iterator has checked
    // its position. Only a leading surrogate needs a second look.
    public IrExpression IteratedCode(IrExpression text, IrExpression index) =>
        Invoke("Units.iteratedCode", IrType.Number, [text, index], f =>
        {
            var s = Get(f.Parameter("text", IrType.String));
            var at = Get(f.Parameter("index", IrType.Number));
            var unit = f.Local("unit", IrType.Number);
            return [
                Set(unit, UnitThere(s, at)),
                If(Lt(Get(unit), Num(0xd800)), Return(Get(unit))),
                If(Gt(Get(unit), Num(0xdbff)), Return(Get(unit))),
                Return(UnitCodePointAt(s, at)),
            ];
        });

    // The code point at an index as a text: what `for (const c of s)` gives, which goes on after its units.
    public IrExpression UnitPointAt(IrExpression text, IrExpression index) => Invoke("Units.pointAt", IrType.String, [text, index], f =>
    {
        var (s, at) = (f.Parameter("text", IrType.String), f.Parameter("index", IrType.Number));
        return [Return(UnitsThere(Get(s), Get(at), Add(Get(at), Cond(Gt(IteratedCode(Get(s), Get(at)), Num(0xFFFF)), Num(2), Num(1)))))];
    });

    // s.slice(start, end): a negative one counts from the end. An absent end is +Infinity.
    public IrExpression UnitSlice(IrExpression text, IrExpression start, IrExpression end) => Invoke("Units.slice", IrType.String, [text, start, end], f =>
    {
        var (s, from, to, length) = (f.Parameter("text", IrType.String), f.Parameter("start", IrType.Number), f.Parameter("end", IrType.Number), f.Local("length", IrType.Number));
        IrStatement Placed(IrLocal position) => IfElse(Lt(Get(position), Num(0)), [Set(position, AtLeast(Add(Get(length), Get(position)), 0))], [Set(position, AtMost(Get(position), Get(length)))]);
        return [Set(length, UnitLength(Get(s))), Set(from, ToIntegerOrInfinity(from)), Set(to, ToIntegerOrInfinity(to)), Placed(from), Placed(to), Return(Cond(Ge(Get(from), Get(to)), Text(""), UnitsThere(Get(s), Get(from), Get(to))))];
    });

    // s.substring(start, end): one below 0 is 0, and the smaller comes first.
    public IrExpression UnitSubstring(IrExpression text, IrExpression start, IrExpression end) => Invoke("Units.substring", IrType.String, [text, start, end], f =>
    {
        var (s, from, to, length) = (f.Parameter("text", IrType.String), f.Parameter("start", IrType.Number), f.Parameter("end", IrType.Number), f.Local("length", IrType.Number));
        IrStatement Placed(IrLocal position) => Set(position, AtMost(AtLeast(ToIntegerOrInfinity(position), 0), Get(length)));
        return [Set(length, UnitLength(Get(s))), Placed(from), Placed(to), Return(Cond(Gt(Get(from), Get(to)), UnitsThere(Get(s), Get(to), Get(from)), UnitsThere(Get(s), Get(from), Get(to))))];
    });

    // spec: INTRINSIC-STRING-023(1). A split resumes immediately after
    // a successful match. Its offset is already a whole unit in range.
    private static IrExpression.Convert IndexFrom(IrExpression text, IrExpression search, IrExpression from) =>
        Counted(IntrinsicId.StringUnitIndexOf, text, search, Whole(from));

    public IrExpression UnitIndexOf(IrExpression text, IrExpression search, IrExpression position)
    {
        if (position is IrExpression.Number(0)) return IndexFrom(text, search, position);
        return Invoke("Units.indexOf", IrType.Number, [text, search, position], f =>
        {
            var (s, wanted, at) = (f.Parameter("text", IrType.String), f.Parameter("search", IrType.String), f.Parameter("position", IrType.Number));
            return
            [
                Set(at, ToIntegerOrInfinity(at)), Set(at, AtLeast(Get(at), 0)),
                Return(IndexFrom(Get(s), Get(wanted), AtMost(Get(at), UnitLength(Get(s))))),
            ];
        });
    }

    // s.lastIndexOf(search, position), where an absent position and NaN are +Infinity.
    public IrExpression UnitLastIndexOf(IrExpression text, IrExpression search, IrExpression position) => Invoke("Units.lastIndexOf", IrType.Number, [text, search, position], f =>
    {
        var (s, wanted, at) = (f.Parameter("text", IrType.String), f.Parameter("search", IrType.String), f.Parameter("position", IrType.Number));
        return
        [
            If(Ne(Get(at), Get(at)), Set(at, Num(double.PositiveInfinity))),
            Return(Counted(IntrinsicId.StringUnitLastIndexOf, Get(s), Get(wanted), Whole(AtMost(AtLeast(Trunc(Get(at)), 0), UnitLength(Get(s)))))),
        ];
    });

    public IrExpression UnitIncludes(IrExpression text, IrExpression search, IrExpression position) => Ge(UnitIndexOf(text, search, position), Num(0));

    // s.startsWith(search, position) and s.endsWith(search, end), where an absent end is +Infinity.
    public IrExpression UnitStartsWith(IrExpression text, IrExpression search, IrExpression position)
    {
        // A single initial unit needs no temporary substring.
        if (position is IrExpression.Number(0) && search is IrExpression.String { Text.Length: 1 } unit)
            return Invoke("Units.startsWithUnit", IrType.Boolean, [text, Num(unit.Text[0])], f =>
            {
                var s = Get(f.Parameter("text", IrType.String));
                var code = Get(f.Parameter("unit", IrType.Number));
                return [Return(And(Gt(UnitLength(s), Num(0)), Eq(UnitThere(s, Num(0)), code)))];
            });
        return Invoke("Units.startsWith", IrType.Boolean, [text, search, position], f =>
        {
            var (s, wanted, at, to) = (f.Parameter("text", IrType.String), f.Parameter("search", IrType.String), f.Parameter("position", IrType.Number), f.Local("to", IrType.Number));
            return
            [
                Set(at, ToIntegerOrInfinity(at)), Set(at, AtLeast(Get(at), 0)), Set(at, AtMost(Get(at), UnitLength(Get(s)))),
                Set(to, Add(Get(at), UnitLength(Get(wanted)))),
                Return(And(Le(Get(to), UnitLength(Get(s))), Eq(UnitsThere(Get(s), Get(at), Get(to)), Get(wanted)))),
            ];
        });
    }

    public IrExpression UnitEndsWith(IrExpression text, IrExpression search, IrExpression end) => Invoke("Units.endsWith", IrType.Boolean, [text, search, end], f =>
    {
        var (s, wanted, to, at) = (f.Parameter("text", IrType.String), f.Parameter("search", IrType.String), f.Parameter("end", IrType.Number), f.Local("at", IrType.Number));
        return
        [
            Set(to, AtMost(AtLeast(ToIntegerOrInfinity(to), 0), UnitLength(Get(s)))), Set(at, Sub(Get(to), UnitLength(Get(wanted)))),
            Return(And(Ge(Get(at), Num(0)), Eq(UnitsThere(Get(s), Get(at), Get(to)), Get(wanted)))),
        ];
    });

    // s.padStart(length, fill) and s.padEnd(length, fill), where an absent fill is " ".
    public IrExpression UnitPad(IrExpression text, IrExpression length, IrExpression fill, bool atStart)
    {
        // spec: CMP-HIL-022(2). A bounded run of a single unit
        // needs one prefix. Keep the ordinary path for surrogate halves.
        if (length is IrExpression.Number { Value: >= 1 and <= 32 } width &&
            fill is IrExpression.String { Text.Length: 1 } unit && !char.IsSurrogate(unit.Text[0]))
            return Invoke(atStart ? "Units.prefix" : "Units.suffix", IrType.String,
                [text, Num((int)width.Value), Text(new string(unit.Text[0], (int)width.Value))], f =>
            {
                var value = Get(f.Parameter("text", IrType.String));
                var size = Get(f.Parameter("width", IrType.Number));
                var run = Get(f.Parameter("padding", IrType.String));
                var count = f.Local("missing", IrType.Number);
                var added = UnitsThere(run, Num(0), Get(count));
                return [
                    Set(count, Sub(size, UnitLength(value))),
                    If(Le(Get(count), Num(0)), Return(value)),
                    Return(atStart ? Concat(added, value) : Concat(value, added)),
                ];
            });
        return PadUnits(text, length, fill, atStart);
    }

    private IrExpression PadUnits(IrExpression text, IrExpression length, IrExpression fill, bool atStart) => Invoke(atStart ? "Units.padStart" : "Units.padEnd", IrType.String, [text, length, fill], f =>
    {
        var (s, wanted, by) = (f.Parameter("text", IrType.String), f.Parameter("length", IrType.Number), f.Parameter("fill", IrType.String));
        var (missing, each, added) = (f.Local("missing", IrType.Number), f.Local("each", IrType.Number), f.Local("added", IrType.String));
        return
        [
            Set(missing, Sub(ToIntegerOrInfinity(wanted), UnitLength(Get(s)))), Set(each, UnitLength(Get(by))),
            If(Or(Le(Get(missing), Num(0)), Eq(Get(each), Num(0))), Return(Get(s))),
            Set(added, Concat(UnitRepeat(Get(by), Floor(Div(Get(missing), Get(each)))), UnitsThere(Get(by), Num(0), Rem(Get(missing), Get(each))))),
            Return(atStart ? Concat(Get(added), Get(s)) : Concat(Get(s), Get(added))),
        ];
    });

    // s.repeat(count), for a whole count that is not below 0: by doubling, so that long texts are not copied for each turn.
    public IrExpression UnitRepeat(IrExpression text, IrExpression count) => Invoke("Units.repeat", IrType.String, [text, count], f =>
    {
        var (piece, left, made) = (f.Parameter("text", IrType.String), f.Parameter("count", IrType.Number), f.Local("made", IrType.String));
        return
        [
            Set(made, Text("")),
            If(Eq(IrCode.ByteLength(Get(piece)), Num(0)), Return(Get(made))),
            While(Gt(Get(left), Num(0)),
                If(Eq(Rem(Get(left), Num(2)), Num(1)), Set(made, Concat(Get(made), Get(piece)))),
                Set(left, Floor(Div(Get(left), Num(2)))),
                If(Gt(Get(left), Num(0)), Set(piece, Concat(Get(piece), Get(piece))))),
            Return(Get(made)),
        ];
    });

    // White space and line terminators of the standard: every one of them is a unit.
    private IrExpression IsSpace(IrExpression unit) => Invoke("Units.isSpace", IrType.Boolean, [unit], f =>
    {
        var code = f.Parameter("unit", IrType.Number);
        IrExpression Within(double from, double to) => And(Ge(Get(code), Num(from)), Le(Get(code), Num(to)));
        IrExpression Is(double one) => Eq(Get(code), Num(one));
        return
        [
            If(Lt(Get(code), Num(0x80)), Return(Or(Is(0x20), Within(0x09, 0x0D)))),
            Return(Or(Or(Or(Is(0xA0), Is(0x1680)), Or(Within(0x2000, 0x200A), Within(0x2028, 0x2029))), Or(Or(Is(0x202F), Is(0x205F)), Or(Is(0x3000), Is(0xFEFF))))),
        ];
    });

    // s.trim(), s.trimStart() and s.trimEnd()
    public IrExpression UnitTrim(IrExpression text, bool atStart, bool atEnd) => Invoke(atStart ? atEnd ? "Units.trim" : "Units.trimStart" : "Units.trimEnd", IrType.String, [text], f =>
    {
        var (s, from, to) = (f.Parameter("text", IrType.String), f.Local("from", IrType.Number), f.Local("to", IrType.Number));
        return
        [
            Set(from, Num(0)), Set(to, UnitLength(Get(s))),
            .. atStart ? new[] { While(And(Lt(Get(from), Get(to)), IsSpace(UnitThere(Get(s), Get(from)))), Set(from, Add(Get(from), Num(1)))) } : [],
            .. atEnd ? new[] { While(And(Lt(Get(from), Get(to)), IsSpace(UnitThere(Get(s), Sub(Get(to), Num(1))))), Set(to, Sub(Get(to), Num(1)))) } : [],
            Return(UnitsThere(Get(s), Get(from), Get(to))),
        ];
    });

    // s.split(separator, limit): the whole text for undefined, and each unit of it for "". An absent limit is 2 ** 32 - 1.
    public IrExpression UnitSplitOptional(IrExpression text, IrExpression separator, IrExpression limit) => Invoke("Units.splitOptional", Strings, [text, separator, limit], f =>
    {
        var (s, by, most) = (f.Parameter("text", IrType.String), f.Parameter("separator", IrType.String.OrNull()), f.Parameter("limit", IrType.Number));
        return
        [
            Set(most, new IrExpression.Binary(IrBinaryOperator.UnsignedShiftRight, Get(most), Num(0), IrType.Number)),
            If(Not(new IrExpression.IsNull(Get(by))), Return(UnitSplit(Get(s), new IrExpression.Narrow(Get(by), IrType.String), Get(most)))),
            Return(Cond(Eq(Get(most), Num(0)), ArrayOf(IrType.String), ArrayOf(IrType.String, Get(s)))),
        ];
    });

    // spec: CMP-HIL-022(2). The caller supplies a present separator
    // and a limit already converted to uint32.
    internal IrExpression UnitSplit(IrExpression text, IrExpression separator, IrExpression limit) => Invoke("Units.split", Strings, [text, separator, limit], f =>
    {
        var (s, by, most) = (f.Parameter("text", IrType.String), f.Parameter("separator", IrType.String), f.Parameter("limit", IrType.Number));
        var (made, from, next, length, each) = (f.Local("made", Strings), f.Local("from", IrType.Number), f.Local("next", IrType.Number), f.Local("length", IrType.Number), f.Local("each", IrType.Number));
        IrStatement Append(IrExpression piece) => Do(new IrExpression.ArrayAppend(Get(made), ArrayOf(IrType.String, piece)));
        return
        [
            Set(made, ArrayOf(IrType.String)), Set(from, Num(0)), Set(length, UnitLength(Get(s))), Set(each, UnitLength(Get(by))),
            If(Eq(Get(most), Num(0)), Return(Get(made))),
            If(Eq(Get(each), Num(0)),
                While(And(Lt(Get(from), Get(length)), Lt(Length(Get(made)), Get(most))), Append(UnitsThere(Get(s), Get(from), Add(Get(from), Num(1)))), Set(from, Add(Get(from), Num(1)))),
                Return(Get(made))),
            Set(next, IndexFrom(Get(s), Get(by), Num(0))),
            While(Ge(Get(next), Num(0)),
                Append(UnitsThere(Get(s), Get(from), Get(next))),
                If(Ge(Length(Get(made)), Get(most)), Return(Get(made))),
                Set(from, Add(Get(next), Get(each))),
                Set(next, IndexFrom(Get(s), Get(by), Get(from)))),
            Append(UnitsThere(Get(s), Get(from), Get(length))),
            Return(Get(made)),
        ];
    });

    // String.fromCharCode(unit), by the low 16 bits of the number, and String.fromCodePoint(point), which may be half of a pair.
    public IrExpression UnitFromCharCode(IrExpression unit) => Invoke("Units.fromCharCode", IrType.String, [unit], f =>
    {
        var code = f.Parameter("unit", IrType.Number);
        return [Return(Intrinsic(IntrinsicId.StringFromUnit, IrType.String, Whole(new IrExpression.Binary(IrBinaryOperator.BitwiseAnd, Get(code), Num(0xFFFF), IrType.Number))))];
    });

    public IrExpression UnitFromCodePoint(IrExpression point) => Invoke("Units.fromCodePoint", IrType.String, [point], f =>
    {
        var code = f.Parameter("point", IrType.Number);
        IrExpression Unit(IrExpression unit) => Intrinsic(IntrinsicId.StringFromUnit, IrType.String, Whole(unit));
        return
        [
            If(Or(Or(Ne(Get(code), Floor(Get(code))), Lt(Get(code), Num(0))), Or(Gt(Get(code), Num(0x10FFFF)), Ne(Get(code), Get(code)))), FailRange("Invalid code point")),
            If(Lt(Get(code), Num(0x10000)), Return(Unit(Get(code)))),
            Return(Concat(Unit(Add(Num(0xD800), Floor(Div(Sub(Get(code), Num(0x10000)), Num(0x400))))), Unit(Add(Num(0xDC00), Rem(Sub(Get(code), Num(0x10000)), Num(0x400)))))),
        ];
    });
}
