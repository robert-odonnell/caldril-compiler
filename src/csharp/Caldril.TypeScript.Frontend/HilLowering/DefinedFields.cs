using Caldril.Backend.Ir;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-LIBRARY-011(35). A definition without an initializer
    // makes an own property. The typed slot is still unreadable until
    // assignment. Keep this distinction out of the exported layout.
    private readonly Dictionary<IrField, int> definitions = new(ReferenceEqualityComparer.Instance);

    private sealed partial class FunctionLowering
    {
        private void DefineEmpty(IrExpression target, IrField field)
        {
            body.Add(new IrStatement.SetField(target, field.AssignedFlag!.Value, False));
            if (!owner.definitions.TryGetValue(field, out var index))
            {
                index = owner.InitialField("<>defined" + owner.fields.Count, RuntimeLibrary.NewWeakTable());
                owner.definitions.Add(field, index);
            }
            var table = new IrExpression.GetField(State, index, IrType.Object);
            body.Add(Do(RuntimeLibrary.WeakEntrySet(table, Fit(target, IrType.Object), Fit(True, Any))));
        }

        private IrExpression Defined(IrExpression target, IrField field)
        {
            if (field.AssignedFlag is not { } flag) return True;
            var assigned = new IrExpression.GetField(target, flag, IrType.Boolean);
            if (!owner.definitions.TryGetValue(field, out var index)) return assigned;
            var table = new IrExpression.GetField(State, index, IrType.Object);
            return Or(assigned, Not(new IrExpression.IsNull(RuntimeLibrary.WeakEntry(table, Fit(target, IrType.Object)))));
        }

        private IrExpression OwnField(IrExpression target, int slot, IrField field, string site)
        {
            var value = Fit(FieldRead(target, slot, field, site), Any);
            return field.AssignedFlag is { } flag
                ? Cond(new IrExpression.GetField(target, flag, IrType.Boolean), value, new IrExpression.Null(Any))
                : value;
        }
    }
}
