using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly HashSet<Class> parameterRecords = [];
    private readonly HashSet<Op> replacedDefinitions = [];

    // spec: TS-CLASS-015(2). Plain field initializers and parameter
    // defaults must not reveal this before the last store. A derived
    // declaration can clear an inherited field again.
    private bool CompleteFields(Class c)
    {
        if ( c.Base != null || c.IsMadeAnew || c.CallsFields || c.Fields.Count == 0 ||
            c.Fields.Any(f => f.IsStatic || f.IsAccessor || f.Key != null) ||
            byName.Values.Any(child => child.Base != null && child.Fields.Any(f =>
                !f.IsStatic && (f.Key != null || c.Fields.Any(slot => slot.Name == f.Name))))) return false;
        var fields = program.Functions.FirstOrDefault(f => f.Class == c && f.Kind == FunctionKind.Fields);
        if (fields == null) return false;

        var constructor = c.Functions.Find(f => f.Kind == FunctionKind.Constructor);
        if (constructor != null)
        {
            foreach (var op in Program.Walk(constructor.Body.Take(constructor.ParameterSteps)))
                if (op.Kind is not (OpKind.Missing or OpKind.If or OpKind.Give or OpKind.New or OpKind.Store) ||
                    op.Uses.Any(v => v is Operand.Named { Variable.Kind: VariableKind.This } or Operand.Code) ||
                    op.Regions.Any(r => r.Test is Operand.Named { Variable.Kind: VariableKind.This })) return false;
        }

        if (InitialData(c, fields)) return true;

        return ParameterFields(c, fields, constructor) ||
            constructor != null && ConstructorStores(c, fields, constructor);
    }

    // A branch only guarantees stores made on both paths. Reject reads,
    // calls and escapes of this before discarding the initial definitions.
    private bool ConstructorStores(Class c, Function fields, Function constructor)
    {
        if (fields.Body.Count != c.Fields.Count) return false;
        for (int i = 0; i < fields.Body.Count; i++)
            if (fields.Body[i] is not { Kind: OpKind.Write, Detail: "define", Name: var name,
                    Operands: [Operand.Named { Variable.Kind: VariableKind.This }, var value] } ||
                name != c.Fields[i].Name || value != Operand.Undefined) return false;

        var slots = c.Fields.Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
        HashSet<string> assigned = [];
        if (!Stores(constructor.Body.Skip(constructor.ParameterSteps), assigned) || !assigned.SetEquals(slots))
            return false;
        replacedDefinitions.UnionWith(fields.Body);
        return true;

        bool Stores(IEnumerable<Op> steps, HashSet<string> written)
        {
            foreach (var step in steps)
            {
                if (step is { Kind: OpKind.Write, Detail: null or "define", Name: { } field,
                        Operands: [Operand.Named { Variable.Kind: VariableKind.This },
                            Operand.Constant or Operand.Named { Variable.Kind: VariableKind.Parameter }] } &&
                    slots.Contains(field) && step.Operands[1] != Operand.Undefined)
                    written.Add(field);
                else if (step is { Kind: OpKind.If, Operands: [Operand.Named { Variable.Kind: VariableKind.Parameter }],
                    Regions: [var yes, var no] })
                {
                    HashSet<string> alternative = [.. written];
                    if (!Stores(yes.Body, written) || !Stores(no.Body, alternative)) return false;
                    written.IntersectWith(alternative);
                }
                else return false;
            }
            return true;
        }
    }

    private bool ParameterFields(Class c, Function fields, Function? constructor)
    {
        var stores = constructor?.ParameterSteps ?? 0;
        int slot = 0;
        var initialized = false;
        foreach (var step in fields.Body)
        {
            if (step.Kind == OpKind.Array && step.Parts.Count == 0 ||
                step is { Kind: OpKind.New, Target: Target.One or Target.Library, Operands.Count: 0 } &&
                step.Parts.All(p => p is { Kind: PartKind.Item, Value: Operand.Constant })) continue;
            if (slot >= c.Fields.Count ||
                step is not { Kind: OpKind.Write, Detail: "define", Name: var name,
                    Operands: [Operand.Named { Variable.Kind: VariableKind.This }, var value] } ||
                name != c.Fields[slot++].Name) return false;
            if (value != Operand.Undefined)
            {
                if (value is not (Operand.Temp or Operand.Constant)) return false;
                initialized = true;
                continue;
            }
            if (constructor == null || stores >= constructor.Body.Count ||
                constructor.Body[stores++] is not { Kind: OpKind.Write, Detail: null or "define", Name: var assigned,
                    Operands: [Operand.Named { Variable.Kind: VariableKind.This }, Operand.Named { Variable.Kind: VariableKind.Parameter }] } ||
                assigned != name) return false;
        }
        if (slot != c.Fields.Count || stores != (constructor?.Body.Count ?? 0)) return false;
        if (!initialized) parameterRecords.Add(c);
        else
            foreach (var step in fields.Body)
                if (step.Kind == OpKind.Write && step.Operands[1] == Operand.Undefined) replacedDefinitions.Add(step);
        return true;
    }

    // spec: TS-CLASS-015(2). Before the constructor body, a sequence
    // of pure initializers cannot expose the receiver. Each temporary
    // here is the result of an earlier literal in the same sequence.
    private bool InitialData(Class c, Function fields)
    {
        int slot = 0;
        foreach (var step in fields.Body)
        {
            if (step.Kind == OpKind.Array && step.Parts.Count == 0 ||
                step.Kind == OpKind.Object && step.Parts.All(p =>
                    p.Kind == PartKind.Member && p.Key == null && p.Value is Operand.Temp or Operand.Constant))
                continue;
            if (slot >= c.Fields.Count ||
                step is not { Kind: OpKind.Write, Detail: "define", Name: var name,
                    Operands: [Operand.Named { Variable.Kind: VariableKind.This }, var value] } ||
                name != c.Fields[slot].Name) return false;
            if (value == Operand.Undefined)
            {
                if (!TypeOf(c.Fields[slot].Type).IsNullable) return false;
            }
            else if (value is not (Operand.Temp or Operand.Constant)) return false;
            slot++;
        }
        return slot == c.Fields.Count;
    }
}
