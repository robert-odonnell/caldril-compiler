using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Frontend.Projects;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: CMP-SOURCE-009(5). The guard is a private nominal interface.
    // Structural compatibility alone does not establish eligibility.
    private readonly Dictionary<HilProject.ServiceName, int> guards = [];

    private sealed partial class FunctionLowering
    {
        private void CheckComposition()
        {
            if (owner.project == null || !owner.project.Composers.TryGetValue(function, out var role)) return;
            var contract = role.Interface;
            if (!owner.guards.TryGetValue(contract, out var index))
            {
                index = owner.serviceInterfaces.Count;
                owner.guards.Add(contract, index);
                owner.serviceInterfaces.Add(new("<>compose:" + contract.Name,
                    [new(ComposedInterfaces.ComposeSlot, [], IrType.Void)]) { Namespace = [contract.File] });
            }
            var value = Get(variables[function.Parameters[role.Index]]);
            var receiver = new IrExpression.MakeInterface(value, IrType.InterfaceOf(index));
            body.Add(Do(new IrExpression.Call(new IrCallee.LocalInterface(index, 0), [receiver], IrType.Void)));
        }
    }

    private void CompositionWitnesses()
    {
        if (project == null || guards.Count == 0) return;
        foreach (var ((code, contract), reason) in project.Eligibility)
        {
            if (!indices.TryGetValue(code, out var index) || !guards.TryGetValue(contract, out var guard)) continue;
            var owner = classes[index];
            var self = new IrLocal(0, "this", IrType.Of(index));
            var method = new IrFunction($"<>compose:{guard}", IrFunctionKind.Method, index, 0, [self], IrType.Void,
                [reason == null ? new IrStatement.Return(null) : new IrStatement.Trap(TrapCode.TypeMismatch,
                    $"The class '{owner.Name}' cannot be given to '{contract.Name}': {reason}.")]);
            classes[index] = owner with { Implementations = owner.Implementations.Add(new(IrType.InterfaceOf(guard), [functions.Count])) };
            functions.Add(method);
        }
    }
}
