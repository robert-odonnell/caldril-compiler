using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: CMP-HIL-005(8). A module-level let without an initializer
    // can be declared but still waiting for its first assignment.
    private readonly Dictionary<Variable, int> declarations = [];

    private int DeclarationFlag(Variable variable)
    {
        if (!declarations.TryGetValue(variable, out var flag))
            declarations.Add(variable, flag = InitialField($"{variable.Owner.File}.{variable.Name}.declared", False));
        return flag;
    }

    // An initializer and its declaration have the same place. A separate assignment
    // can immediately follow a declaration on a path that has no initializer.
    private static bool StartsWithValue(Variable variable)
    {
        using var steps = Program.Walk(variable.Owner.Body).GetEnumerator();
        while (steps.MoveNext())
        {
            var declaration = steps.Current;
            if (declaration.Kind != OpKind.Declare || declaration.Variable != variable) continue;
            return steps.MoveNext() && steps.Current is { Kind: OpKind.Store } first && first.Variable == variable &&
                (variable.Kind != VariableKind.Let || first.At == declaration.At);
        }
        return false;
    }

    private sealed partial class FunctionLowering
    {
        // spec: TS-ASSIGN-014(1), TS-ASSIGN-014(4)
        private IrStatement RequireDeclaration(Variable variable, IrExpression cell) =>
            IrCode.If(Not(new IrExpression.GetField(cell, 2, IrType.Boolean)),
                new IrStatement.Trap(TrapCode.NullDeref, $"{here}: FirstValue before declaration of {variable.Name}"));

        private void Declare(Variable variable)
        {
            if (owner.forward.Contains(variable))
                body.Add(new IrStatement.SetField(CellOf(variable), 2, True));
            else if (Shared(variable))
            {
                if (variable.IsPerTurn) perTurn.Add(variable);
                return;
            }
            else if (!IsKept(variable))
            {
                _ = Place(variable);
                if (assigned.TryGetValue(variable, out var flag)) body.Add(Set(flag, False));
            }
            else if (variable.Kind == VariableKind.Let && !StartsWithValue(variable))
                body.Add(new IrStatement.SetField(State, owner.DeclarationFlag(variable), True));
            if (variable.Kind is VariableKind.Let or VariableKind.Var &&
                (variable.Kind == VariableKind.Var || !StartsWithValue(variable)) &&
                variable.Type.Shape?.Value.Arms.Any(t => t == Caldril.Shapes.Ty.Undefined || t == Caldril.Shapes.Ty.Unknown) == true)
                Write(variable, new IrExpression.Null(TypeOf(variable.Type)));
        }
    }
}
