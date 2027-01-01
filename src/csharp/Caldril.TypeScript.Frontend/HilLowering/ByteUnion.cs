using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.Library;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        private static List<ByteViewKind>? ByteKinds(Operand source)
        {
            if (source.TypeOf.Shape?.Value.Arms.ToArray() is not { Length: > 1 } arms) return null;
            List<ByteViewKind> kinds = [];
            foreach (var arm in arms)
            {
                if (arm == Caldril.Shapes.Ty.Null || arm == Caldril.Shapes.Ty.Undefined) continue;
                if (arm is not HilShapes.Builtin builtin || !ByteKind(builtin.Name, out var kind) || !kind.IsTypedArray()) return null;
                kinds.Add(kind);
            }
            return kinds.Count == 0 ? null : kinds;
        }

        // spec: TS-BYTES-006(3)
        private bool ByteUnionRead(Op op, IrExpression source)
        {
            // spec: TS-BYTES-006(8). Either a buffer view supplies
            // the metadata or an ordinary object supplies the field.
            if (op.Kind == OpKind.Read && op.Name is "buffer" or "byteOffset" or "byteLength" &&
                op.Operands[0].TypeOf.Shape?.Value.Arms.Any(t => t is HilShapes.Builtin { Name: "ArrayBufferView" }) == true)
            {
                if (op.Name == "buffer") owner.ByteType(ByteViewKind.ArrayBuffer);
                Gives(op, OpenProperty(KeyAction.Read, source, Text(op.Name)));
                return true;
            }
            if (source.Type.Kind != IrTypeKind.Object || ByteKinds(op.Operands[0]) is not { } kinds) return false;
            // spec: TS-BYTES-006(4). A store uses the width and
            // representation of the actual receiver.
            if (op.Kind == OpKind.WriteAt)
            {
                var held = Local("view", Any);
                body.Add(Set(held, Fit(source, Any)));
                IrStatement choose = new IrStatement.Trap(TrapCode.TypeMismatch, $"{here}: expected a typed array");
                foreach (var kind in kinds)
                {
                    var type = owner.ByteType(kind);
                    var outer = body;
                    body = [];
                    ByteAtKey(op, new IrExpression.Narrow(Get(held), type), kind);
                    choose = IfElse(new IrExpression.HasType(Get(held), type), [.. body], [choose]);
                    body = outer;
                }
                body.Add(choose);
                return true;
            }
            if (op.Kind is not (OpKind.ReadAt or OpKind.Read)) return false;
            Gives(op, OnBytes(op, source, kinds, Read));
            return true;

            IrExpression Read(IrExpression view, ByteViewKind kind)
            {
                if (op.Kind == OpKind.Read) return ByteMember(view, kind, op.Name!);
                var index = Value(op.Operands[1]);
                if (index.Type != IrType.Number) throw new NotYetException("a non-numeric key of a typed array union");
                return ByteElement(op, view, kind, index, StorageOf(op));
            }
        }

        // spec: TS-BYTES-006(5). Only the selected arm may run a callback,
        // change storage or allocate a result. Evaluate the receiver once.
        private IrExpression OnBytes(Op op, IrExpression source, List<ByteViewKind> kinds,
            Func<IrExpression, ByteViewKind, IrExpression> apply)
        {
            var held = Local("view", Any);
            var result = Local("result", StorageOf(op));
            body.Add(Set(held, Fit(source, Any)));
            IrStatement choose = new IrStatement.Trap(TrapCode.TypeMismatch, $"{here}: expected a typed array");
            var around = body;
            foreach (var kind in kinds)
            {
                var type = owner.ByteType(kind);
                body = [];
                var value = apply(new IrExpression.Narrow(Get(held), type), kind);
                body.Add(Set(result, Fit(value, result.Type)));
                choose = IfElse(new IrExpression.HasType(Get(held), type), [.. body], [choose]);
            }
            body = around;
            body.Add(choose);
            return Get(result);
        }
    }
}
