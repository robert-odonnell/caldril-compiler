using Caldril.Backend.Ir;
using Caldril.Rmod;

namespace Caldril.Backend.Emission;

internal sealed partial class ModuleEmitterContext
{
    internal bool HasNoOverrides(int id)
    {
        if (viewLayouts == null) IndexViewLayouts();
        return program.Exports == null && !extendedClasses!.Contains(id) &&
            program.Classes[id].ImportedDefinition == null && !IsGenericClass(id) && !HasGenericAncestor(id);
    }
}

internal sealed partial class FunctionEmitter
{
    // spec: VM-EXEC-015. A local leaf with a fixed slot can read a
    // field without dispatch. Follow only a single chain of reads,
    // with each intermediate used by the very next instruction.
    private IrExpression? LeafRead(IrCallee.Virtual call, IrExpression receiver)
    {
        if (receiver.Type != IrType.Of(call.Class) || !context.HasNoOverrides(call.Class) ||
            (uint)call.Method >= program.Functions.Length || program.Classes[call.Class].VTable[call.Slot] != call.Method ||
            program.Functions[call.Method] is not { Kind: IrFunctionKind.Method, ParameterCount: 0,
                Owner: var id, IsAsync: false, ImportedMember: null, Body: { Length: >= 1 and <= 7 } steps } ||
            id != call.Class) return null;

        IrExpression current = receiver;
        int previous = 0;
        bool Last(IrExpression value) => value is IrExpression.Local local && local.Source.Index == previous;
        IrExpression? Next(IrExpression value) => value switch
        {
            IrExpression.GetField read when previous == 0 && Last(read.Target) => read with { Target = current },
            IrExpression.ArrayLength length when Last(length.Array) => length with { Array = current },
            IrExpression.Binary { Right: IrExpression.Number } test when Last(test.Left) && current.Type == IrType.Number =>
                test with { Left = current },
            IrExpression.Intrinsic { Id: IntrinsicId.F64Remainder, Arguments: [var input, IrExpression.Number by] } rem
                when Last(input) => rem with { Arguments = [current, by] },
            IrExpression.Local local when Last(local) => current,
            _ => null,
        };

        foreach (var statement in steps)
        {
            if (statement is IrStatement.Return { Value: { } result }) return Next(result);
            if (statement is IrStatement.Assign set && set.Target.Index > 0 && Next(set.Value) is { } value)
            {
                current = value;
                previous = set.Target.Index;
            }
            else if (statement is IrStatement.If(var test, [IrStatement.Assign(var yes, IrExpression.String a)],
                         [IrStatement.Assign(var no, IrExpression.String b)]) && yes == no && Last(test))
            {
                current = new IrExpression.Conditional(current, a, b);
                previous = yes.Index;
            }
            else return null;
        }
        return null;
    }
}
