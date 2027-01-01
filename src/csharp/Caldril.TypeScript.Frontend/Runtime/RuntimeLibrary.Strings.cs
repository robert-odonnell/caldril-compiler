using Caldril.Backend.Ir;
using Caldril.Rmod;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Runtime;

// Code-point operations used by IR helpers. JavaScript operations on UTF-16
// code units bind directly to RuntimeLibrary.Units.cs from HIL lowering.
public sealed partial class RuntimeLibrary
{
    private static readonly IrType Strings = IrType.ArrayOf(IrType.String);

    // s.length: the code points of the whole string, which the VM counts once per string and
    // caches.
    public IrExpression StringLength(IrExpression text) =>
        StringExport("String.length", "length", IrType.Number, text);

    // s.charAt(position): the code point at position, or "" outside the string.
    public IrExpression CharAt(IrExpression text, IrExpression position) =>
        StringExport("String.charAt", "charAt", IrType.String, text, position);

    // s.codePointAt(position): the whole code point (never a surrogate half). Outside the string
    // the internal helper returns -1.
    public IrExpression CodePointAt(IrExpression text, IrExpression position) =>
        StringExport("String.codePointAt", "codePointAt", IrType.Number, text, position);

    // s.slice(start, end); an absent end is +Infinity.
    public IrExpression Slice(IrExpression text, IrExpression start, IrExpression end) =>
        StringExport("String.slice", "slice", IrType.String, text, start, end);

    // s.substring(start, end); an absent end is +Infinity.
    public IrExpression Substring(IrExpression text, IrExpression start, IrExpression end) =>
        StringExport("String.substring", "substring", IrType.String, text, start, end);

    // s.indexOf(search, position); an absent position is 0.
    public IrExpression IndexOf(IrExpression text, IrExpression search, IrExpression position) =>
        StringExport("String.indexOf", "indexOf", IrType.Number, text, search, position);

    // s.lastIndexOf(search, position); an absent or NaN position is +Infinity.
    public IrExpression LastIndexOf(IrExpression text, IrExpression search, IrExpression position) =>
        StringExport("String.lastIndexOf", "lastIndexOf", IrType.Number, text, search, position);

    // s.includes(search, position); an absent position is 0.
    public IrExpression Includes(IrExpression text, IrExpression search, IrExpression position) =>
        StringExport("String.includes", "includes", IrType.Boolean, text, search, position);

    // s.startsWith(search, position); an absent position is 0.
    public IrExpression StartsWith(IrExpression text, IrExpression search, IrExpression position) =>
        StringExport("String.startsWith", "startsWith", IrType.Boolean, text, search, position);

    // s.endsWith(search, endPosition); an absent end is +Infinity.
    public IrExpression EndsWith(IrExpression text, IrExpression search, IrExpression endPosition) =>
        StringExport("String.endsWith", "endsWith", IrType.Boolean, text, search, endPosition);

    // s.padStart(maxLength, fill); an absent fill is " ".
    public IrExpression PadStart(IrExpression text, IrExpression maxLength, IrExpression fill) =>
        StringExport("String.pad", "pad", IrType.String, text, maxLength, fill, True);

    // s.padEnd(maxLength, fill); an absent fill is " ".
    public IrExpression PadEnd(IrExpression text, IrExpression maxLength, IrExpression fill) =>
        StringExport("String.pad", "pad", IrType.String, text, maxLength, fill, False);

    public IrExpression Repeat(IrExpression text, IrExpression count) =>
        StringExport("String.repeat", "repeat", IrType.String, text, count);

    // s.trim(), s.trimStart() and s.trimEnd(): ECMAScript white space and line terminators
    // (U+0009..U+000D, U+0020, U+00A0, U+1680, U+2000..U+200A, U+2028, U+2029, U+202F, U+205F,
    // U+3000, U+FEFF).
    public IrExpression Trim(IrExpression text) => StringExport("String.trim", "trimSides", IrType.String, text, True, True);

    public IrExpression TrimStart(IrExpression text) => StringExport("String.trimStart", "trimSides", IrType.String, text, True, False);

    public IrExpression TrimEnd(IrExpression text) => StringExport("String.trimEnd", "trimSides", IrType.String, text, False, True);

    // s.localeCompare(other) with no locale: one fixed order, which the library holds.
    public IrExpression Collate(IrExpression text, IrExpression other) => StringExport("String.localeCompare", "collate", IrType.Number, text, other);

    // P-9, INTRINSIC-STRING-020: the VM converts the whole string, which Final_Sigma needs.
    public static IrExpression ToUpperCase(IrExpression text) => Intrinsic(IntrinsicId.StringToUpperCase, IrType.String, text);

    public static IrExpression ToLowerCase(IrExpression text) => Intrinsic(IntrinsicId.StringToLowerCase, IrType.String, text);

    // A string | undefined crosses as a nullable string. A wider union first
    // narrows in the caller, where its carrier and member witnesses are known.
    public IrExpression SplitOptional(IrExpression text, IrExpression separator, IrExpression limit) =>
        separator.Type == IrType.String.OrNull()
            ? StringExport("String.split", "split", Strings, text, separator, limit)
            : Invoke(Name("String.splitOptional", separator.Type), Strings, [text, separator, limit], f =>
            {
                var s = f.Parameter("text", IrType.String);
                var by = f.Parameter("separator", separator.Type);
                var most = f.Parameter("limit", IrType.Number);
                var nullable = IrType.String.OrNull();
                var value = Cond(new IrExpression.IsNull(Get(by)), new IrExpression.Null(nullable),
                    new IrExpression.Inject(new IrExpression.Narrow(Get(by), IrType.String), nullable));
                return [Return(StringExport("String.split", "split", Strings, Get(s), value, Get(most)))];
            });

    public IrExpression Split(IrExpression text, IrExpression separator, IrExpression limit) =>
        SplitOptional(text, new IrExpression.Inject(separator, IrType.String.OrNull()), limit);

    // String.fromCodePoint rejects invalid code points and lone surrogates
    // (U+D800..U+DFFF), which UTF-8 cannot hold.
    public IrExpression FromCodePoint(IrExpression codePoint) =>
        CodePointText(StringExport("String.fromCodePoint", "checkedCodePoint", IrType.Number, codePoint));

    // The UTF-8 text of a code point already checked.
    public IrExpression CodePointText(IrExpression codePoint) =>
        Invoke("String.fromCodePoint", IrType.String, [codePoint], f =>
        {
            var c = f.Parameter("codePoint", IrType.Number);
            IrExpression Bits(double divisor) => Add(Num(128), Rem(Floor(Div(Get(c), Num(divisor))), Num(64)));
            IrExpression Bytes(params IrExpression[] bytes) =>
                new IrExpression.StringFromBytes(new IrExpression.ArrayLiteral(IrType.Bytes, [.. bytes]));
            return
            [
                If(Lt(Get(c), Num(0x80)), Return(Bytes(Get(c)))),
                If(Lt(Get(c), Num(0x800)), Return(Bytes(Add(Num(0xC0), Floor(Div(Get(c), Num(64)))), Bits(1)))),
                If(Lt(Get(c), Num(0x10000)), Return(Bytes(Add(Num(0xE0), Floor(Div(Get(c), Num(4096)))), Bits(64), Bits(1)))),
                Return(Bytes(Add(Num(0xF0), Floor(Div(Get(c), Num(262144)))), Bits(4096), Bits(64), Bits(1))),
            ];
        });

    // ---- the profile's read that traps outside the string ----------------------
    // 19-runtime-library-start.md: the profile's declaration of s[i] has no undefined in its
    // result type, so a position outside the string traps (InvalidString, by reading the byte
    // there), as an array read outside the array does (profile Q2). s.at(i) and s.codePointAt(p)
    // give the absent value there instead (RuntimeLibrary.Absent.cs; phase-3/14, item 16).

    // s[index]: the code point at index, which must be an integer from 0 to the length less one,
    // as an array index must.
    public IrExpression StringIndex(IrExpression text, IrExpression index) =>
        StringExport("String.index", "indexed", IrType.String, text, index);

    // The code point whose lead byte is at byte offset `at`, as a string: one step of
    // `for (const c of s)`, which then advances by its byte length. Reading the lead byte traps
    // outside the string (InvalidString), as s[i] must.
    public IrExpression CodePointStringAt(IrExpression text, IrExpression at) =>
        StringExport("String.codePointStringAt", "codePointStringAt", IrType.String, text, at);

    // String.fromCodePoint(...codePoints): each converted in order, the first
    // invalid one failing as FromCodePoint does.
    public IrExpression FromCodePoints(IrExpression codePoints) =>
        Invoke("String.fromCodePoints", IrType.String, [codePoints], f =>
        {
            var points = f.Parameter("codePoints", IrType.ArrayOf(IrType.Number));
            var result = f.Local("result", IrType.String);
            var index = f.Local("index", IrType.Number);
            return
            [
                Set(result, Text("")),
                Set(index, Num(0)),
                While(Lt(Get(index), IrCode.Length(Get(points))),
                    Set(result, Concat(Get(result), FromCodePoint(IrCode.At(Get(points), Get(index))))),
                    Set(index, Add(Get(index), Num(1)))),
                Return(Get(result)),
            ];
        });

    // A call of the export `name` of the runtime library's string.ts, for the member `member`.
    private IrExpression StringExport(string member, string name, IrType result, params IrExpression[] arguments) =>
        Export(member, "string.ts", name, result, arguments);
}
