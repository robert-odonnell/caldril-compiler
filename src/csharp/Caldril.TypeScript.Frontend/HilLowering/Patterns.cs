using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

// Regular expressions, by Library/regexp.ts over the matcher of INTRINSIC-014: ECMAScript's syntax, in units, in linear time.
public sealed partial class ProgramLowering
{
    private readonly Dictionary<bool, int> patterns = [];
    private bool canHaveMatches;

    private bool IsRegex(IrType type, bool match) => patterns.TryGetValue(match, out var id) && type == IrType.Of(id);

    private int indicesClass = -1;
    private bool IsIndices(IrType type) => indicesClass >= 0 && type == IrType.Of(indicesClass);

    private IrType IndicesClass()
    {
        if (indicesClass >= 0) return IrType.Of(indicesClass);
        var pair = IrType.ArrayOf(IrType.Number).OrNull();
        var names = library.MapOf(IrType.String, pair).Type.OrNull();
        indicesClass = RuntimeClass("regexp.ts", new("RegexIndicesValue", null,
            [new("items", IrType.ArrayOf(pair)), new("groups", names)], []));
        return IrType.Of(indicesClass);
    }

    private IrType RegexClass(bool match)
    {
        if (patterns.TryGetValue(match, out var old)) return IrType.Of(old);
        var name = match ? "RegexMatchValue" : "RegexValue";
        var text = IrType.String;
        var flag = IrType.Boolean;
        IrField[] fields = match ?
            [new("captures", IrType.ArrayOf(text)), new("index", IrType.Number), new("input", text),
             new("groups", library.MapOf(text, text.OrNull()).Type.OrNull()), new("missing", IrType.ArrayOf(IrType.Number).OrNull()),
             new("indices", IndicesClass().OrNull())] :
            [new("pattern", text), new("flags", text), new("source", text), new("global", flag), new("ignoreCase", flag),
             new("multiline", flag), new("dotAll", flag), new("unicode", flag), new("sticky", flag), new("lastIndex", IrType.Number), new("hasIndices", flag)];
        var id = RuntimeClass("regexp.ts", new(name, null, [.. fields], []));
        patterns.Add(match, id);
        return IrType.Of(id);
    }

    private sealed partial class FunctionLowering
    {
        // spec: TS-REGEXP-010(2). The match and the string array
        // alias the same captures. Compare their identity without
        // reading any missing group or losing the match metadata.
        private IrExpression Identity(IrExpression value)
        {
            if (owner.IsRegex(value.Type.NonNull(), true) && !value.Type.IsNullable)
                return new IrExpression.GetField(value, 0, IrType.ArrayOf(IrType.String));
            if (value.Type.Kind == IrTypeKind.Object ? !owner.canHaveMatches : !owner.IsRegex(value.Type.NonNull(), true))
                return value;
            var match = owner.RegexClass(true);
            var saved = Local("identity", Any);
            var captures = new IrExpression.GetField(new IrExpression.Narrow(Get(saved), match), 0, IrType.ArrayOf(IrType.String));
            return new IrExpression.Let(saved, Fit(value, Any),
                Cond(new IrExpression.HasType(Get(saved), match), Fit(captures, Any), Get(saved)));
        }

        private IrExpression SameIdentity(IrExpression left, IrExpression right, bool equal = true)
        {
            // Two values of the same T already have a common equality witness.
            if (left.Type != right.Type)
                (left, right) = (InUnionCarrier(left), InUnionCarrier(right));
            if (left.Type.Kind is IrTypeKind.Object or IrTypeKind.Array || right.Type.Kind is IrTypeKind.Object or IrTypeKind.Array)
                (left, right) = (Identity(left), Identity(right));
            return equal ? Eq(left, right) : Ne(left, right);
        }

        private IrExpression.GetField IndexPairs(IrExpression indices) =>
            new IrExpression.GetField(indices, 0, owner.classes[indices.Type.Index].Fields[0].Type);

        private IrExpression RegexCall(string name, IrType result, params IrExpression[] args) =>
            owner.RuntimeCall("regexp.ts", name, result, args);

        private IrExpression RegexLiteral(string token)
        {
            var end = token.LastIndexOf('/');
            var source = token[1..end];
            var flags = token[(end + 1)..];
            return Pattern(Text(source), Text(flags));
        }

        private IrExpression Pattern(IrExpression pattern, IrExpression flags)
        {
            // spec: INTRINSIC-014(2). A direct HIL caller can also
            // supply a known pattern without going through the driver.
            if (pattern is IrExpression.String text && flags is IrExpression.String options &&
                Hil.UnitPatterns.Problem(text.Text, options.Text) is { } error)
                throw new NotYetException(error);
            return RegexCall("create", owner.RegexClass(false), pattern, flags);
        }

        // spec: TS-REGEXP-011(2). Only the call form can return its
        // argument. Construction copies the flags and starts at zero.
        private IrExpression NewRegex(IrExpression[] args, bool construct = true)
        {
            if (args.Length == 0 || !owner.IsRegex(args[0].Type, false))
                return Pattern(OptionalArgument(args, 0, Text("")), OptionalArgument(args, 1, Text("")));
            var from = Local("pattern", args[0].Type);
            body.Add(Set(from, args[0]));
            if (!construct && args.Length == 1) return Get(from);
            var flags = OptionalArgument(args, 1, new IrExpression.GetField(Get(from), 1, IrType.String));
            var copy = Pattern(new IrExpression.GetField(Get(from), 0, IrType.String), flags);
            return !construct && args[1].Type.IsNullable ? Cond(Missing(args[1]), Get(from), copy) : copy;
        }

        private IrExpression MatchRegex(string name, IrExpression pattern, IrExpression[] args)
        {
            if (!owner.IsRegex(pattern.Type, false)) throw new NotYetException("a method of an open regular expression");
            var text = args.Length == 0 ? Text("undefined") : TextOf(args[0]);
            return name switch
            {
                "RegExp.test" => RegexCall("test", IrType.Boolean, pattern, text),
                "RegExp.exec" => RegexCall("exec", owner.RegexClass(true).OrNull(), pattern, text),
                "RegExp.toString" => RegexCall("toText", IrType.String, pattern),
                _ => throw new NotYetException(name),
            };
        }

        // spec: TS-REGEXP-004(9,11)
        private IrExpression.Let CaptureSlice(IrExpression match, IrExpression from, IrExpression end) =>
            Promised(RegexCall("captureSlice", IrType.ArrayOf(IrType.String).OrNull(), match, from, end));

        private void CaptureAtKey(Op op, IrExpression list)
        {
            var match = Local("match", list.Type);
            body.Add(Set(match, list));
            if (op.Operands[1] is Operand.Constant { Text: var rest } && rest.EndsWith("...", StringComparison.Ordinal))
            {
                var first = Num(int.Parse(rest.AsSpan(0, rest.Length - 3), System.Globalization.CultureInfo.InvariantCulture));
                Gives(op, CaptureSlice(Get(match), first, RegexCall("count", IrType.Number, Get(match))));
                return;
            }
            var key = Fit(Value(op.Operands[1]), IrType.Number);
            if (op.Kind == OpKind.ReadAt)
            {
                Gives(op, RegexCall("captured", IrType.String.OrNull(), Get(match), key));
                return;
            }
            var index = Local("index", IrType.Number);
            body.Add(Set(index, key));
            var valid = And(Ge(Get(index), Num(0)), Eq(Trunc(Get(index)), Get(index)));
            body.Add(IrCode.If(Not(And(valid, Le(Get(index), RegexCall("count", IrType.Number, Get(match))))),
                new IrStatement.Trap(TrapCode.InvalidArray, $"{here}: NoHoles")));
            body.Add(Do(RegexCall("putCapture", IrType.Void, Get(match), Get(index), Fit(Value(op.Operands[2]), IrType.String))));
        }

        // A match as the string[] that its type says it is. The type leaves out that a group can have taken no part.
        private IrExpression.Let Texts(IrExpression match) =>
            Promised(RegexCall("texts", IrType.ArrayOf(IrType.String).OrNull(), match));

        private IrExpression.Let Promised(IrExpression texts)
        {
            var held = Local("texts", texts.Type);
            var type = texts.Type.NonNull();
            return new IrExpression.Let(held, texts, Cond(new IrExpression.IsNull(Get(held)),
                new IrExpression.Trap(type, TrapCode.TypeMismatch, $"{here}: LibraryHolds, a group of the pattern took no part"), new IrExpression.Narrow(Get(held), type)));
        }

        // spec: TS-REGEXP-010(2). Only a direct destination can change
        // the capture contract. Check the library result against that slot.
        private bool SplitCaptures(Op op)
        {
            if (op.Operands is not [var source] || op.Result is not { } result ||
                op.Relies != (Relies.DeclaredMember | Relies.LibraryHolds) ||
                op.Parts is not [{ Value: var separator }, ..] || op.Parts.Count > 2 ||
                op.Parts.Any(p => p.Kind != PartKind.Item) ||
                owner.StepsOf(function).Where(s => s.Uses.Contains(result)).ToArray() is not
                    [{ Kind: OpKind.Store, Variable: { } list }] ||
                list.Type.Shape?.Value.Arms.ToArray() is not [Caldril.Shapes.Sequence { Item: var item }] ||
                !item.Arms.Contains(Caldril.Shapes.Ty.Undefined) || item.Arms.Contains(Caldril.Shapes.Ty.Null) ||
                TypeOf(list.Type) != IrType.ArrayOf(IrType.String.OrNull())) return false;
            var pattern = Value(separator);
            if (!owner.IsRegex(pattern.Type, false)) return false;
            var limit = OptionalArgument(Arguments(op), 1, Num(uint.MaxValue));
            var pieces = Local("pieces", TypeOf(list.Type));
            body.Add(Set(pieces, RegexCall("splitCaptures", pieces.Type, Receiver(source), pattern, limit)));
            Check(Get(pieces), list.Type, Relies.LibraryHolds);
            results[result.Id] = Get(pieces);
            return true;
        }

        // The text methods that take a pattern. A text given to match, matchAll or search is a pattern too.
        private IrExpression? PatternMethod(string name, IrExpression text, IrExpression[] args)
        {
            if (args.Length == 0) return null;
            var isRegex = owner.IsRegex(args[0].Type, false);
            if (name is "match" or "matchAll" or "search")
            {
                var pattern = isRegex ? args[0] : Pattern(TextOf(args[0]), Text(name == "matchAll" ? "g" : ""));
                var match = owner.RegexClass(true);
                return name switch
                {
                    "match" => RegexCall("match", match.OrNull(), text, pattern),
                    // spec: TS-REGEXP-011(2). Iteration and next share the cursor.
                    "matchAll" => Cursor(RegexCall("matchAll", IrType.ArrayOf(match), text, pattern), "values", match),
                    _ => RegexCall("search", IrType.Number, text, pattern),
                };
            }
            if (name == "split" && isRegex)
                return Promised(RegexCall("split", IrType.ArrayOf(IrType.String).OrNull(), text, args[0],
                    OptionalArgument(args, 1, Num(uint.MaxValue))));
            if (name is not ("replace" or "replaceAll") || args.Length != 2) return null;
            var isAll = name == "replaceAll" ? True : False;
            var search = isRegex ? args[0] : TextOf(args[0]);
            if (args[1].Type.Kind != IrTypeKind.Function)
                return RegexCall(isRegex ? "replace" : "replaceText", IrType.String, text, search, TextOf(args[1]), isAll);
            return ReplaceBy(text, RegexCall(isRegex ? "replaced" : "replacedText", IrType.ArrayOf(owner.RegexClass(true)), text, search, isAll), args[1]);
        }

        // Every match is found before the function is called for the first.
        private IrExpression ReplaceBy(IrExpression text, IrExpression matches, IrExpression function)
        {
            var signature = owner.signatures[function.Type.Index];
            if (function.Type.IsNullable) throw new NotYetException("an optional replacement function");
            var rest = owner.rest.Contains(function.Type.Index) ? signature.Parameters.Length - 1 : -1;
            if (rest >= 0 && signature.Parameters[rest].NonNull() != IrType.ArrayOf(Any))
                throw new NotYetException("a replacement function with a narrower rest type");
            var (source, by) = (Local("source", IrType.String), Local("replacement", function.Type));
            var (found, match) = (Local("matches", matches.Type), Local("match", matches.Type.ElementType()));
            var (pieces, at, from) = (Local("pieces", IrType.ArrayOf(IrType.String)), Local("at", IrType.Number), Local("from", IrType.Number));
            body.AddRange([Set(source, text), Set(found, matches), Set(by, function), Set(pieces, ArrayOf(IrType.String)), Set(at, Num(0)), Set(from, Num(0))]);
            var outer = body;
            body = [Set(match, At(Get(found), Get(at)))];
            var index = new IrExpression.GetField(Get(match), 1, IrType.Number);
            var whole = At(new IrExpression.GetField(Get(match), 0, IrType.ArrayOf(IrType.String)), Num(0));
            Append(owner.library.UnitSlice(Get(source), Get(from), index));
            Append(TextOf(Apply(Get(by), [.. signature.Parameters.Select((_, i) => i == rest
                ? RegexCall("callbackRest", IrType.ArrayOf(Any), Get(match), Num(i))
                : i == 0 ? whole : RegexCall("argument", Any, Get(match), Num(i)))], packed: true)));
            body.Add(Set(from, Add(index, Caldril.TypeScript.Runtime.RuntimeLibrary.UnitLength(whole))));
            outer.Add(new IrStatement.Loop(Lt(Get(at), Length(Get(found))), [.. body], [Set(at, Add(Get(at), Num(1)))]));
            body = outer;
            Append(owner.library.UnitSlice(Get(source), Get(from), Num(double.PositiveInfinity)));
            return owner.library.ArrayJoin(Get(pieces), Text(""));

            void Append(IrExpression piece) => body.Add(Do(new IrExpression.ArrayAppend(Get(pieces), ArrayOf(IrType.String, piece))));
        }
    }
}
