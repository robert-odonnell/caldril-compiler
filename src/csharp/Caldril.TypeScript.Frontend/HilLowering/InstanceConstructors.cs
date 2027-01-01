using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private int? instanceConstructor;

    // The classes with instances are known once everything else is made.
    private void InstanceConstructors()
    {
        if (instanceConstructor is { } id) functions[id] = new FunctionLowering(this, program.Modules[0].Start).ClassOfInstance();
    }

    private sealed partial class FunctionLowering
    {
        // spec: CMP-HIL-014(3). An object keeps the class that made it, whatever type it is read through.
        private IrExpression InstanceConstructor(IrExpression instance) =>
            IrCode.Call(owner.instanceConstructor ??= owner.Reserve(), owner.Signature([], IrType.Void), [new IrExpression.Inject(instance, Any)]);

        internal IrFunction ClassOfInstance()
        {
            var source = Get(Local("source", Any));
            // The derived class comes before its bases, so that the first to match is the object's own.
            foreach (var (made, index) in owner.indices.OrderByDescending(pair => Depth(pair.Value)).ThenBy(static pair => pair.Value).ToArray())
            {
                if (owner.classes[index] is not { IsLiteral: false } || owner.runtimeFiles.ContainsKey(made.File)) continue;
                var type = IrType.Of(index);
                IrExpression value;
                if (!made.IsMadeAnew) value = owner.Constructor(made);
                else if (owner.classScopes.TryGetValue(made, out var scope))
                    value = new IrExpression.GetField(new IrExpression.GetField(new IrExpression.Narrow(source, type), scope.Slot, scope.Type),
                        scope.Constructor, owner.Signature([], IrType.Void));
                else continue;
                body.Add(IrCode.If(new IrExpression.HasType(source, type), Return(value)));
            }
            body.Add(new IrStatement.Trap(TrapCode.TypeMismatch, "expected an instance of a class"));
            return new("<>constructorOf", IrFunctionKind.Free, null, 1, [.. locals], owner.Signature([], IrType.Void), [.. body]);

            int Depth(int index)
            {
                var depth = 0;
                for (int? at = index; at is { } layout; at = owner.classes[layout]?.Base) ++depth;
                return depth;
            }
        }
    }
}
