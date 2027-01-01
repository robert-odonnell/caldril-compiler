using System.Globalization;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Library;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        private static bool ByteSource(string name)
        {
            var parts = name.Split('.');
            return parts is [_] or [_, "from" or "set"] && ByteKind(parts[0], out var kind) && kind.IsTypedArray();
        }

        private IrExpression ConstructBytes(Op op, ByteViewKind kind)
        {
            var args = Arguments(op);
            if (args.Length == 1 && args[0].Type.Kind == IrTypeKind.Object &&
                op.Parts[0].Value.TypeOf.Only(Kinds.Number | Kinds.Undefined))
                args[0] = ByteNumber(args, 0);
            // spec: TS-ITERATION-006(22). Only the chosen source
            // is enumerated, with its own item storage.
            if (kind.IsTypedArray() && args is [{ Type.Kind: IrTypeKind.Object } source] &&
                op.Parts[0].Value.TypeOf.Shape?.Value.Arms.ToArray() is { Length: > 1 } arms &&
                arms.All(t => t is Caldril.Shapes.Sequence or Hil.HilShapes.Builtin { Name: "Set" or "ReadonlySet" }))
            {
                var selected = Local("items", source.Type);
                body.Add(Set(selected, source));
                var array = IrType.ArrayOf(Any);
                var items = Fit(Get(selected), array, readsOnly: true);
                foreach (var type in arms.OfType<Hil.HilShapes.Builtin>().Select(owner.TypeOf).Distinct())
                {
                    var keys = owner.library.CollectionKeys(owner.TableOf(type)!, Fit(Get(selected), type), array, (v, t) => Fit(v, t));
                    items = Cond(new IrExpression.HasType(Get(selected), type), keys, items);
                }
                args[0] = items;
            }
            if (kind.IsTypedArray() && args is [{ Type.Kind: IrTypeKind.Object } union] &&
                op.Parts[0].Value.TypeOf.Shape?.Value.Arms.ToArray() is { Length: > 1 } choices &&
                choices.All(t => t is Caldril.Shapes.Sequence || t is Hil.HilShapes.Builtin b && ByteKind(b.Name, out var k) && k.IsTypedArray()))
                args[0] = Collect(union, IrType.ArrayOf(ByteItem(kind)));
            if (kind.IsTypedArray() && OpenArrayLike(op, args))
                return ByteNew(kind, [ReadNumberedItems(args[0], ByteItem(kind))]);
            return ByteNew(kind, args);
        }

        // spec: TS-BYTES-002(13). A length-only parameter is open:
        // the actual argument can still contain numbered properties.
        private static bool OpenArrayLike(Op op, IrExpression[] args) =>
            args is [var input] && OpenArrayLike(op, input);

        private static bool OpenArrayLike(Op op, IrExpression input) =>
            input.Type.Kind == IrTypeKind.Object && op.Parts is [var source, ..] &&
            source.Value.TypeOf.Shape?.Value.Arms.ToArray() is [var view] && LengthConstraint(view);

        private IrExpression NumberedLength(IrExpression source)
        {
            var size = Local("length", IrType.Number);
            body.Add(Set(size, Fit(OpenProperty(KeyAction.Read, source, Text("length")), IrType.Number)));
            body.Add(Set(size, Cond(Gt(Get(size), Num(0)), Trunc(Get(size)), Num(0))));
            ValidLength(Get(size));
            return Get(size);
        }

        private IrExpression ReadNumberedItems(IrExpression input, IrType element)
        {
            var source = Local("source", Any);
            var items = Local("items", IrType.ArrayOf(element));
            var index = Local("index", IrType.Number);
            var item = Local("item", Any);
            body.Add(Set(source, Fit(input, Any)));
            var size = NumberedLength(Get(source));
            body.Add(Set(items, ArrayOf(element)));
            body.Add(Set(index, Num(0)));
            var read = Set(item, OpenProperty(KeyAction.Read, Get(source), NumberText(Get(index))));
            var convert = element == IrType.Number ? OpenNumber(Get(item)) : Fit(Get(item), element);
            var check = element == IrType.Number ? Is(Get(item), IrTypeOfKind.BigInt) : Not(Is(Get(item), IrTypeOfKind.BigInt));
            body.Add(While(Lt(Get(index), size), read,
                IrCode.If(check, owner.TypeError(Text("Invalid typed array element"))),
                Do(new IrExpression.ArrayAppend(Get(items), ArrayOf(element, convert))),
                Set(index, Add(Get(index), Num(1)))));
            return Get(items);
        }

        // spec: TS-BYTES-002(13)
        // The length is fixed before the first call. Each declared element
        // is read only when reached, so the mapper can change a later one.
        private IrExpression? NumberedItems(IrExpression input, IrType element, IrExpression? mapper = null, bool setting = false, IrExpression? thisArg = null)
        {
            if (input.Type.IsNullable || input.Type.Kind is not (IrTypeKind.Class or IrTypeKind.Shape)) return null;
            if (input.Type.IsShape ? owner.views[input.Type.Index].Member("[Symbol.iterator]") != null :
                !owner.classes[input.Type.Index].IsLiteral ||
                owner.classes[input.Type.Index].Fields.Any(f => f.Name == "[Symbol.iterator]")) return null;
            IrExpression? Read(string name)
            {
                if (input.Type.IsShape)
                {
                    var member = owner.views[input.Type.Index].Member(name);
                    return member is { Kind: IrShapeMemberKind.Property } ? new IrExpression.ShapeGet(input, name, member.Type) : null;
                }
                var fields = owner.classes[input.Type.Index].Fields;
                for (var j = 0; j < fields.Length; ++j)
                    if (fields[j].Name == name) return FieldRead(input, j, fields[j], here.ToString());
                return null;
            }

            // spec: TS-BYTES-002(13). Missing indices supply undefined.
            // ToNumber gives NaN, which integer stores convert to zero.
            if (mapper == null && LengthOnly(input))
            {
                var count = ReadLength(input);
                if (element == IrType.Number)
                    return new IrExpression.NewArray(IrType.ArrayOf(element), count, Num(double.NaN));
                body.Add(IrCode.If(Gt(count, Num(0)), owner.TypeError(Text("Cannot convert undefined to a BigInt"))));
                return ArrayOf(element);
            }
            if (Read("length") is not { } length) return null;
            // spec: CMP-HIL-005(1). Sparse numbered properties are
            // array-like too. Read through the actual layout on each visit.
            if (Read("0") == null)
                return setting || mapper != null ? null : ReadNumberedItems(input, element);
            var size = Local("length", IrType.Number);
            var output = Local("items", IrType.ArrayOf(element));
            body.Add(Set(size, Fit(length, IrType.Number)));
            body.Add(Set(size, Cond(Gt(Get(size), Num(0)), Trunc(Get(size)), Num(0))));
            var callback = mapper == null ? null : ArrayCallback(mapper, [Any, IrType.Number], element, thisArg: thisArg).Function;
            List<IrStatement> reads = [];
            while (Read(reads.Count.ToString(CultureInfo.InvariantCulture)) is { } item)
            {
                var index = Num(reads.Count);
                var value = callback == null ? Fit(item, element) : Apply(callback, [Fit(item, Any), index]);
                reads.Add(IrCode.If(Lt(index, Get(size)),
                    Do(new IrExpression.ArrayAppend(Get(output), ArrayOf(element, value)))));
            }
            body.Add(IrCode.If(Gt(Get(size), Num(reads.Count)), new IrStatement.Trap(TrapCode.InvalidArray,
                $"The length of this object reaches element '{reads.Count}', which its type does not declare")));
            body.Add(Set(output, ArrayOf(element)));
            body.AddRange(reads);
            return Get(output);
        }
    }
}
