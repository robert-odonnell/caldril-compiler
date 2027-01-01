using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: TS-RECORD-004(15). An own key can be present with an
        // undefined value. Do not read it or invoke an accessor.
        // spec: CMP-HIL-015(2)
        private IrExpression OwnKey(Op op, IrExpression target, IrExpression name)
        {
            var key = PropertyKey(name);
            var type = target.Type;
            if (type.IsNullable) throw new NotYetException("Object.hasOwn on a possibly absent value");
            if (type.Kind is IrTypeKind.Number or IrTypeKind.Boolean or IrTypeKind.BigInt || type == owner.symbol)
                return False;
            if (type.IsArray || type == IrType.String)
            {
                if (key.Type == owner.symbol) return False;
                if (key.Type == IrType.String) return IndexedProperty(KeyAction.Own, target, key, type == IrType.String);
            }
            if (owner.TableOf(type) is { IsMap: true, IsWeak: false } table && table.Key == IrType.String &&
                (op.Parts[0].Value is Operand.Whole { Space.Kind: SpaceKind.Enum } ||
                 op.Parts[0].Value.TypeOf.Shape?.Value.Arms.All(a => a is Caldril.Shapes.View { Tail.Kind: Caldril.Shapes.TailKind.Dictionary }) == true))
            {
                if (key.Type == owner.symbol) return False;
                if (key.Type == IrType.String) return owner.library.CollectionHas(table, target, key);
            }
            if (type.Kind is IrTypeKind.Shape or IrTypeKind.Object ||
                type.Kind == IrTypeKind.Class && (owner.slots.ContainsKey(type.Index) || owner.classes[type.Index].IsLiteral))
                return KeyCall(KeyAction.Own, target, key);
            throw new NotYetException("Object.hasOwn on this value");
        }
    }
}
