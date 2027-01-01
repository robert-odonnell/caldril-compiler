using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.Rmod;
using Caldril.TypeScript.Frontend.Library;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        private IrExpression DisplayBytes(IrExpression value, ByteViewKind kind, int depth)
        {
            if (!kind.IsTypedArray()) return Joined([Text(kind + "("), NumberText(ByteSize(value, 1)), Text(")")]);
            var list = depth >= 4 ? Text("[...]") : Display(ByteSnapshot(value, kind), depth);
            return Joined([Text(kind + "("), NumberText(ByteSize(value)), Text(") "), list]);
        }

        private IrExpression ByteSnapshot(IrExpression view, ByteViewKind kind)
        {
            var item = ByteItem(kind);
            var array = Local("items", IrType.ArrayOf(item));
            var i = Local("i", IrType.Number);
            body.Add(Set(array, ArrayOf(item)));
            body.Add(Set(i, Num(0)));
            body.Add(While(Lt(Get(i), ByteSize(view)),
                Do(new IrExpression.ArrayAppend(Get(array), ArrayOf(item, ByteRead(view, kind, Get(i))))),
                Set(i, Add(Get(i), Num(1)))));
            return Get(array);
        }

        private IrExpression ByteCall(Op op, ByteViewKind kind, string name, IrExpression[] args)
        {
            var item = ByteItem(kind);
            if (kind.IsTypedArray() && name == "of")
                return ByteNew(kind, [ArrayOf(item, [.. args.Select(a => Fit(a, item))])]);
            if (kind.IsTypedArray() && name == "from" && OpenArrayLike(op, args))
                return ByteNew(kind, [ReadNumberedItems(args[0], item)]);
            if (kind.IsTypedArray() && name == "from" && args is [var only] &&
                (only.Type.IsArray || only.Type == owner.iterator || owner.TableOf(only.Type) is { IsMap: false, IsWeak: false } ||
                 owner.ByteKind(only.Type) is { } source && source.IsTypedArray() ||
                 only.Type.Kind is IrTypeKind.Class or IrTypeKind.Shape && owner.ByteKind(only.Type) == null))
                return ByteNew(kind, args);
            if (kind.IsTypedArray() && name == "from" && args is [var input, var mapper, ..] && args.Length <= 3 && mapper.Type.Kind == IrTypeKind.Function)
            {
                var thisArg = args.Length == 3 ? args[2] : null;
                // spec: CMP-HIL-005(1). A pure identity projection
                // preserves a missing item through to numeric conversion.
                if (op.Parts is [_, { Value: Caldril.Hil.Operand.Code { Function: { IsAsync: false, IsGenerator: false,
                        Parameters: [{ IsRest: false } first], Body: [{ Kind: Caldril.Hil.OpKind.Return,
                            Operands: [Caldril.Hil.Operand.Named returned] }] } } }] && returned.Variable == first &&
                    !Defaults(first) && NumberedItems(input, item) is { } unchanged)
                    return ByteNew(kind, [unchanged]);
                if (LengthOnly(input))
                {
                    var map = ArrayCallback(mapper, [Any, IrType.Number], item, thisArg: thisArg);
                    return ByteNew(kind, [owner.library.ArrayFromMap(Sized(input), map)]);
                }
                if (NumberedItems(input, item, mapper, thisArg: thisArg) is { } numbered) return ByteNew(kind, [numbered]);
                // TypedArray.from exhausts an iterable before the first call.
                if (input.Type.IsArray) input = owner.library.ArrayCopy(input);
                else if (owner.ByteKind(input.Type) is { } other && other.IsTypedArray()) input = ByteSnapshot(input, other);
                else if (input.Type == IrType.String) input = Collect(input, IrType.ArrayOf(IrType.String));
                else if (owner.TableOf(input.Type) is { IsMap: false, IsWeak: false } set)
                    input = owner.library.CollectionKeys(set, input);
                else if (input.Type.Kind is IrTypeKind.Class or IrTypeKind.Shape && !input.Type.IsNullable)
                    input = Collect(input, IrType.ArrayOf(Any));
                else throw new NotYetException("typed array mapping from another iterable");
                var callback = ArrayCallback(mapper, [input.Type.ElementType(), IrType.Number], item, thisArg: thisArg);
                return ByteNew(kind, [owner.library.ArrayFromMap(input, callback)]);
            }
            if (op.Operands is not [var operand] || operand is Operand.Outside) throw new NotYetException(kind + "." + name);
            var view = Receiver(operand);
            if (owner.ByteKind(view.Type) != kind) throw new NotYetException("a union of byte views");
            return ByteMethod(op, view, kind, name, args);
        }

        private IrExpression ByteMethod(Op op, IrExpression view, ByteViewKind kind, string name, IrExpression[] args)
        {
            var item = ByteItem(kind);
            if (kind.IsTypedArray() && name is "entries" or "values" or "keys" or "[iterator]")
                return Cursor(op, view, name == "[iterator]" ? "values" : name);
            if (kind.IsTypedArray() && name is "find" or "findLast" or "some" or "every" or "findIndex" or "findLastIndex" or
                "reduce" or "reduceRight" && args is [{ Type.Kind: IrTypeKind.Function }, ..])
                return FoldBytes(view, kind, name, args);
            if (kind.IsTypedArray() && name is "map" or "filter" or "forEach" && args is [var action, ..])
                return VisitBytes(kind, view, action, name, args.ElementAtOrDefault(1));
            if (kind.IsTypedArray() && name is "includes" or "indexOf" or "lastIndexOf" && args.Length != 0 && args[0].Type == item)
            {
                var items = ByteSnapshot(view, kind);
                var from = ByteNumber(args, 1, name == "lastIndexOf" && args.Length < 2 ? double.PositiveInfinity : 0);
                return name switch
                {
                    "includes" => owner.library.ArrayIncludes(items, args[0], from),
                    "indexOf" => owner.library.ArrayIndexOf(items, args[0], from),
                    _ => owner.library.ArrayLastIndexOf(items, args[0], from),
                };
            }
            var start = name is "join" or "fill" or "set" or "sort" or "toSorted" ? Num(0) : ByteNumber(args, 0);
            var end = name is "slice" or "subarray" ? ByteNumber(args, 1, double.PositiveInfinity) : Num(0);
            if (kind == ByteViewKind.DataView) return DataMethod(view, name, args, start);
            IrExpression Range(IrExpression from, IrExpression to, bool alias = false) =>
                Fit(Bytes(IntrinsicId.ByteStorageRange, IrType.Object, view, from, to, alias ? True : False), view.Type);
            if (name == "slice" || name == "subarray" && kind.IsTypedArray()) return Range(start, end, name == "subarray");
            if (!kind.IsTypedArray()) throw new NotYetException(kind + "." + name);
            switch (name)
            {
                case "join" or "toString":
                    var separator = name == "join" && args.Length > 0 ? Cond(Missing(args[0]), Text(","), TextOf(args[0])) : Text(",");
                    return JoinValues(ByteSnapshot(view, kind), separator);
                case "set" when args.Length > 0:
                    SetBytes(kind, view, args[0], ByteNumber(args, 1));
                    return new IrExpression.Null(Any);
                case "copyWithin" or "fill" when args.Length > 0:
                    var by = name == "copyWithin" ? IntrinsicId.ByteStorageCopyWithin :
                        kind.IsBigInt() ? IntrinsicId.ByteStorageFillBigInt : IntrinsicId.ByteStorageFillNumber;
                    body.Add(Do(Bytes(by, IrType.Void, view, name == "copyWithin" ? start : Fit(args[0], item),
                        ByteNumber(args, 1), ByteNumber(args, 2, double.PositiveInfinity))));
                    return view;
                case "sort" or "toSorted" when args.Length == 0 || args is [{ Type.Kind: IrTypeKind.Function }]:
                    return SortedBytes(name == "sort" ? view : Range(Num(0), ByteSize(view)), kind, args);
                case "reverse" or "toReversed":
                    var reversed = Local("reversed", view.Type);
                    body.Add(Set(reversed, name == "reverse" ? view : Range(Num(0), ByteSize(view))));
                    body.Add(Do(Bytes(IntrinsicId.ByteStorageReverse, IrType.Void, Get(reversed))));
                    return Get(reversed);
                case "at" or "with":
                    var n = Cond(Ne(start, start), Num(0), Trunc(start));
                    var pos = Cond(Lt(n, Num(0)), Add(n, ByteSize(view)), n);
                    var outOfBounds = Or(Lt(pos, Num(0)), Ge(pos, ByteSize(view)));
                    if (name == "at") return Cond(outOfBounds, new IrExpression.Null(Any), Fit(ByteRead(view, kind, pos), Any));
                    if (args.Length < 2) throw new NotYetException("with without a value");
                    RangeError(outOfBounds, "Invalid index");
                    var copy = Local("copy", view.Type);
                    body.Add(Set(copy, Range(Num(0), ByteSize(view))));
                    body.Add(Do(ByteWrite(Get(copy), kind, pos, args[1])));
                    return Get(copy);
                default: throw new NotYetException(kind + "." + name);
            }
        }

        // Read at each turn. A callback can change later bytes through another view.
        private IrExpression VisitBytes(ByteViewKind kind, IrExpression view, IrExpression action, string name, IrExpression? thisArg)
        {
            var type = ByteItem(kind);
            var result = name == "map" ? type : name == "filter" ? IrType.Boolean : IrType.Void;
            var callback = ArrayCallback(action, [type, IrType.Number, view.Type], result, name == "filter", thisArg);
            var value = Local("item", type);
            var i = Local("i", IrType.Number);
            var call = Apply(callback.Function, [Get(value), Get(i), view]);
            var items = Local("items", IrType.ArrayOf(type));
            IrStatement AddItem(IrExpression item) => Do(new IrExpression.ArrayAppend(Get(items), ArrayOf(type, item)));
            body.Add(Set(items, ArrayOf(type)));
            body.Add(Set(i, Num(0)));
            body.Add(While(Lt(Get(i), ByteSize(view)), Set(value, ByteRead(view, kind, Get(i))),
                name == "map" ? AddItem(call) : name == "filter" ? IrCode.If(call, AddItem(Get(value))) : Do(call),
                Set(i, Add(Get(i), Num(1)))));
            return name == "forEach" ? new IrExpression.Null(Any) : ByteNew(kind, [Get(items)]);
        }

        // spec: INTRINSIC-013(1)
        // DataView offsets count bytes. Its default byte order is big endian.
        private IrExpression DataMethod(IrExpression view, string name, IrExpression[] args, IrExpression offset)
        {
            var write = name.StartsWith("set", StringComparison.Ordinal);
            if ((!write && !name.StartsWith("get", StringComparison.Ordinal)) || !ByteKind(name[3..] + "Array", out var kind) ||
                !kind.IsTypedArray() || kind == ByteViewKind.Uint8ClampedArray || write && args.Length < 2)
                throw new NotYetException("DataView." + name);
            var flag = write ? 2 : 1;
            var little = args.Length > flag ? Truth(args[flag]) : False;
            var index = ToIndex(offset);
            RangeError(Gt(Add(index, Num(kind.Width())), ByteSize(view, 1)), "Invalid offset");
            return write ? ByteWrite(view, kind, index, args[1], little) : ByteRead(view, kind, index, little);
        }
    }
}
