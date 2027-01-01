using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.Rmod;
using Caldril.TypeScript.Frontend.Library;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: INTRINSIC-013(1)
    // The runtime class carries the role. A view never exposes its storage as an ordinary array.
    private readonly Dictionary<ByteViewKind, IrType> byteTypes = [];

    private IrType ByteType(ByteViewKind kind)
    {
        if (byteTypes.TryGetValue(kind, out var known)) return known;
        // The VM allocates a backing buffer with each newly created view,
        // even when the program never asks for the view's .buffer.
        if (kind != ByteViewKind.ArrayBuffer) ByteType(ByteViewKind.ArrayBuffer);
        var name = kind.RuntimeName();
        var type = IrType.Of(RuntimeClass("byte-views.ts", new(name, null, [], [])));
        return byteTypes[kind] = type;
    }

    private static bool ByteKind(string name, out ByteViewKind kind) =>
        Enum.TryParse(name, out kind) && Enum.IsDefined(kind) && kind.ToString() == name;

    private static int? ByteConstant(string name)
    {
        const string suffix = ".BYTES_PER_ELEMENT";
        return name.EndsWith(suffix, StringComparison.Ordinal) && ByteKind(name[..^suffix.Length], out var kind) &&
            kind.IsTypedArray() ? kind.Width() : null;
    }

    private ByteViewKind? ByteKind(IrType type)
    {
        foreach (var (kind, known) in byteTypes)
            if (known == type.NonNull()) return kind;
        return null;
    }

    private sealed partial class FunctionLowering
    {
        private IrExpression Bytes(IntrinsicId operation, IrType result, params IrExpression[] args) =>
            Intrinsic(operation, result, [.. args.Select(a => owner.ByteKind(a.Type) != null ? Fit(a, IrType.Object) : a)]);

        private IrExpression ByteSize(IrExpression view, int property = 0) =>
            Bytes(IntrinsicId.ByteStorageMetadata, IrType.Number, view, IrScalars.I32(property));

        private IrExpression ByteMember(IrExpression view, ByteViewKind kind, string name) => name switch
        {
            "length" when kind.IsTypedArray() => ByteSize(view),
            "byteLength" => ByteSize(view, 1),
            "byteOffset" when kind != ByteViewKind.ArrayBuffer => ByteSize(view, 2),
            "buffer" when kind != ByteViewKind.ArrayBuffer =>
                Fit(Bytes(IntrinsicId.ByteStorageBuffer, IrType.Object, view), owner.ByteType(ByteViewKind.ArrayBuffer)),
            "BYTES_PER_ELEMENT" when kind.IsTypedArray() => Num(kind.Width()),
            _ => throw new NotYetException(kind + "." + name),
        };

        private static IrType ByteItem(ByteViewKind kind) => kind.IsBigInt() ? IrType.BigInt : IrType.Number;

        private IrExpression ByteRead(IrExpression view, ByteViewKind kind, IrExpression index, IrExpression? little = null) =>
            Bytes(kind.IsBigInt() ? IntrinsicId.ByteStorageReadBigInt : IntrinsicId.ByteStorageReadNumber,
                ByteItem(kind), view, index, IrScalars.I32(little == null ? 0 : (int)kind), little ?? False);

        private IrExpression ByteWrite(IrExpression view, ByteViewKind kind, IrExpression index, IrExpression value, IrExpression? little = null) =>
            Bytes(kind.IsBigInt() ? IntrinsicId.ByteStorageWriteBigInt : IntrinsicId.ByteStorageWriteNumber,
                IrType.Void, view, index, Fit(value, ByteItem(kind)), IrScalars.I32(little == null ? 0 : (int)kind), little ?? False);

        private IrExpression CheckedView(ByteViewKind kind, IrExpression raw, string failure)
        {
            var held = Local("storage", raw.Type);
            body.Add(Set(held, raw));
            RangeError(new IrExpression.IsNull(Get(held)), failure);
            return Fit(Get(held), owner.ByteType(kind));
        }

        private IrExpression AllocateBytes(ByteViewKind kind, IrExpression length) =>
            CheckedView(kind, Bytes(IntrinsicId.ByteStorageNew, Any, length, IrScalars.I32((int)kind)), "Invalid buffer length");

        // @caldril-difference TSD-087. A NaN length converts to zero.
        private IrExpression ToIndex(IrExpression value)
        {
            // spec: INTRINSIC-013(1,3). Convert once, then check the
            // same index used by the bounds check and the operation.
            if (value is IrExpression.Number literal)
            {
                var n = double.IsNaN(literal.Value) ? 0 : Math.Truncate(literal.Value);
                if (n is >= 0 and <= 9007199254740991) return Num(n);
            }
            // spec: INTRINSIC-013(1). An array length scaled by an
            // element width is already an exact, nonnegative safe integer.
            if (value is IrExpression.Local indexValue && body is [..,
                IrStatement.Assign(var length, IrExpression.ArrayLength),
                IrStatement.Assign(var total, IrExpression.Binary(IrBinaryOperator.Multiply, var a, var b, _))] &&
                indexValue.Source == total && (ScaledLength(a, b, length) || ScaledLength(b, a, length)))
                return value;
            var input = Local("offset", IrType.Number);
            var converted = Local("index", IrType.Number);
            body.Add(Set(input, value));
            body.Add(Set(converted, Cond(Ne(Get(input), Get(input)), Num(0), Trunc(Get(input)))));
            var index = Get(converted);
            RangeError(Or(Lt(index, Num(0)), Gt(index, Num(9007199254740991))), "Invalid index");
            return index;
        }

        private static bool ScaledLength(IrExpression count, IrExpression width, IrLocal length) =>
            count is IrExpression.Local item && item.Source == length &&
            width is IrExpression.Number { Value: 1 or 2 or 4 or 8 };

        private IrExpression ByteNumber(IrExpression[] args, int at, double fallback = 0) =>
            args.Length <= at ? Num(fallback) : args[at].Type == IrType.Number ? args[at] :
                Cond(Missing(args[at]), Num(fallback), Fit(args[at], IrType.Number));

        private IrExpression ByteNew(ByteViewKind kind, IrExpression[] args)
        {
            if (args is [] or [IrExpression.Null] or [{ Type.Kind: IrTypeKind.Number }])
            {
                if (kind == ByteViewKind.DataView) throw new NotYetException("a DataView without a buffer");
                var length = ByteNumber(args, 0);
                return AllocateBytes(kind, ToIndex(length));
            }
            var input = args[0];
            if (kind == ByteViewKind.ArrayBuffer) throw new NotYetException("buffer options");
            if (owner.ByteKind(input.Type) == ByteViewKind.ArrayBuffer)
            {
                var offset = ToIndex(ByteNumber(args, 1));
                // spec: INTRINSIC-013(3). Zero is aligned and within every
                // buffer. ByteStorageView still checks the requested extent.
                if (offset is not IrExpression.Number { Value: 0 })
                {
                    if (kind == ByteViewKind.DataView) RangeError(Gt(offset, ByteSize(input, 1)), "Invalid offset");
                    else RangeError(Ne(Rem(offset, Num(kind.Width())), Num(0)), "Unaligned view");
                }
                var length = ToIndex(ByteNumber(args, 2));
                return CheckedView(kind, Bytes(IntrinsicId.ByteStorageView, Any, input, offset, length,
                    args.Length < 3 ? True : Missing(args[2]), IrScalars.I32((int)kind)),
                    kind == ByteViewKind.DataView ? "Invalid length" : "Invalid buffer view bounds");
            }
            if (kind == ByteViewKind.DataView || args.Length != 1) throw new NotYetException("a view without its buffer");
            if (owner.ByteKind(input.Type) is { } other && other.IsTypedArray() && other.IsBigInt() == kind.IsBigInt())
            {
                var made = AllocateBytes(kind, ByteSize(input));
                RangeError(Not(Bytes(IntrinsicId.ByteStorageSet, IrType.Boolean, made, input, Num(0))), "Invalid offset");
                return made;
            }
            if (input.Type == owner.iterator || owner.TableOf(input.Type) is { IsWeak: false, IsMap: false })
                input = Collect(input, IrType.ArrayOf(ByteItem(kind)));
            if (!input.Type.IsArray && !input.Type.IsNullable && input.Type.Kind is IrTypeKind.Class or IrTypeKind.Shape)
                input = NumberedItems(input, ByteItem(kind)) ?? Collect(input, IrType.ArrayOf(ByteItem(kind)));
            if (!input.Type.IsArray) throw new NotYetException("a typed array from another iterable");
            var items = Local("source", input.Type);
            body.Add(Set(items, input));
            input = Get(items);
            var result = AllocateBytes(kind, Length(input));
            SetBytes(kind, result, input, Num(0));
            return result;
        }

        private void SetBytes(ByteViewKind kind, IrExpression view, IrExpression input, IrExpression offset)
        {
            if (owner.ByteKind(input.Type) is { } other && other.IsTypedArray() && other.IsBigInt() == kind.IsBigInt())
            {
                RangeError(Not(Bytes(IntrinsicId.ByteStorageSet, IrType.Boolean, view, input, offset)), "Invalid offset");
                return;
            }
            if (!input.Type.IsArray)
                input = NumberedItems(input, ByteItem(kind), setting: true) ?? throw new NotYetException("typed array set from another iterable");
            var start = Cond(Ne(offset, offset), Num(0), Trunc(offset));
            RangeError(Or(Lt(start, Num(0)), Gt(Add(start, Length(input)), ByteSize(view))), "Invalid offset");
            var i = Local("index", IrType.Number);
            body.Add(Set(i, Num(0)));
            body.Add(While(Lt(Get(i), Length(input)), Do(ByteWrite(view, kind, Add(start, Get(i)), At(input, Get(i)))),
                Set(i, Add(Get(i), Num(1)))));
        }

        private void ByteAtKey(Op op, IrExpression view, ByteViewKind kind)
        {
            var i = Value(op.Operands[1]);
            if (i.Type != IrType.Number || !kind.IsTypedArray()) throw new NotYetException("a key of a byte view");
            if (op.Kind == OpKind.WriteAt)
            {
                // spec: INTRINSIC-013(4). Keep the intrinsic's bounds check even
                // for proven level 4 writes. A stale proof must never skip the store.
                var store = Do(ByteWrite(view, kind, i, Value(op.Operands[2])));
                body.Add(owner.project?.Level4For(function.File) == true
                    ? store : IrCode.If(ByteInRange(view, i), store));
                return;
            }
            Gives(op, ByteElement(op, view, kind, i, StorageOf(op)));
        }

        private IrExpression ByteInRange(IrExpression view, IrExpression i) =>
            And(And(Ge(i, Num(0)), Lt(i, ByteSize(view))), Eq(Trunc(i), i));

        private IrExpression ByteElement(Op op, IrExpression view, ByteViewKind kind, IrExpression index, IrType place)
        {
            // spec: INTRINSIC-013(3). The intrinsic checks both the
            // index and the extent. Test here only for an absent result.
            var read = Fit(ByteRead(view, kind, index), place);
            return place.IsNullable && !op.Relies.HasFlag(Relies.InRange)
                ? Cond(ByteInRange(view, index), read, new IrExpression.Null(place)) : read;
        }
    }
}
