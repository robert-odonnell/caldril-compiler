using Caldril.Backend.Ir;
using Caldril.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-CLASSVALUE-011(10). A factory can have one known
    // layout while each call creates a different constructor.
    private readonly Dictionary<Class, int> baseScopes = [];

    private void FindFactoryBases()
    {
        Dictionary<Function, Class> factories = [];
        foreach (var f in program.Functions)
        {
            if (f.IsAsync || f.IsGenerator) continue;
            var returns = StepsOf(f).Where(op => op.Kind == OpKind.Return).ToArray();
            if (returns is [{ Operands: [Operand.Named result] }] && localNames.TryGetValue(result.Variable, out var c))
                factories.Add(f, c);
        }
        if (factories.Count == 0) return;
        foreach (var f in program.Functions)
        {
            Dictionary<int, Class> values = [];
            foreach (var op in StepsOf(f))
            {
                if (op is { Kind: OpKind.Call, Target: Target.One direct, Result: { } temp } &&
                    factories.TryGetValue(direct.Function, out var c)) values[temp.Id] = c;
                if (op is { Kind: OpKind.Store, Variable: { Kind: VariableKind.Const } v, Operands: [Operand.Temp value] } &&
                    values.TryGetValue(value.Id, out var returned)) localNames[v] = returned;
                if (op is { Kind: OpKind.Class, Class.Base: Operand.Temp parent } &&
                    values.TryGetValue(parent.Id, out var declared)) qualifiedBases[op.Class] = declared;
            }
        }
    }

    private sealed partial class FunctionLowering
    {
        // Read extends once. A module class keeps its parent in module
        // state, just as a local class keeps it in its constructor.
        private void SaveBase(Class c)
        {
            if (!owner.baseScopes.TryGetValue(c, out var slot)) return;
            var scope = Dispatch(Value(c.Base!), ClassAction.Scope, "", [], owner.fields[slot].Type);
            body.Add(new IrStatement.SetField(State, slot, scope));
        }

        private IrExpression BaseScope(Class receiver, Class declared)
        {
            if (receiver == declared) return ScopeOf(receiver);
            var parent = owner.Parent(receiver) ?? throw new NotYetException("a base without its declaration");
            if (!parent.IsMadeAnew) return BaseScope(parent, declared);
            var context = receiver.IsMadeAnew
                ? new IrExpression.GetField(ScopeOf(receiver), owner.classScopes[receiver].Parent, owner.classScopes[parent].Type)
                : new IrExpression.GetField(State, owner.baseScopes[receiver], owner.classScopes[parent].Type);
            while (parent != declared)
            {
                var slot = owner.classScopes[parent].Parent;
                parent = owner.Parent(parent) ?? throw new NotYetException("a missing enclosing class");
                if (!parent.IsMadeAnew) return BaseScope(parent, declared);
                context = new IrExpression.GetField(context, slot, owner.classScopes[parent].Type);
            }
            return context;
        }
    }
}
