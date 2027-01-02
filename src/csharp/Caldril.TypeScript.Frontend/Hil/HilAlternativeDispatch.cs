using Caldril.Core;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    // spec: CMP-HIL-006(33). For a direct, non-escaping use of boxed
    // String's interface, specialize the operations on the actual string.
    private void StringParameter(Op view, Operand value)
    {
        if (uses.GetValueOrDefault(view.Result!) is not [{ Kind: OpKind.Call, Operands: [], Held: null,
            Target: Target.Value { Held: Operand.Named name }, Parts: [{ Kind: PartKind.Item }] } call] ||
            !Private(name.Variable) || definitions.GetValueOrDefault(name) is not { Operands: [Operand.Code code] } ||
            Projection(code.Function, value, call) is not { } steps) return;
        Commit(new() { [view] = [], [call] = steps });
    }

    private void ResolveMethod(Op view, Operand.Temp receiver)
    {
        if (definitions.GetValueOrDefault(receiver) is not { Kind: OpKind.New,
                Target: Target.OneOf { And: null } target } || uses[receiver].Count != 1 ||
            own.Modules.SelectMany(m => m.Classes).FirstOrDefault(c => c.Name == target.Method) is not
                { Base: null, IsMadeAnew: false, Decorators: null } type ||
            type.Functions.Any(f => f.Kind == FunctionKind.Constructor) || type.Fields.Count != 0) return;
        Dictionary<Op, Op[]> proposed = new() { [view] = [] };
        if (AllUses(view.Result!, proposed, (value, use) =>
        {
            if (use.Operands is not [var owner] || owner != value || use.Name is not { } name ||
                type.Functions.FirstOrDefault(f => f.Kind == FunctionKind.Method && !f.IsStatic && f.Member == name)
                is not { } method) return false;
            if (use is { Kind: OpKind.Read, Detail: "method", Result: { } saved } &&
                uses.GetValueOrDefault(saved) is [{ Kind: OpKind.Call, Held: { } held }] && held == saved)
                proposed.Add(use, []);
            else if (use is { Kind: OpKind.Call, Detail: null, Parts: [{ Kind: PartKind.Item } argument] } &&
                (use.Held == null || definitions.TryGetValue(use.Held, out var read) && proposed.ContainsKey(read)) &&
                Projection(method, argument.Value, use) is { } steps) proposed.Add(use, steps);
            else return false;
            return true;
        })) Commit(proposed);
    }

    // Inline only straight-line projections whose parameter is a saved
    // primitive or fresh record. No implicit receiver or arbitrary call is
    // duplicated. In particular a missing property of a string is undefined.
    private Op[]? Projection(Function code, Operand input, Op call)
    {
        if (code.IsAsync || code.IsGenerator || code.Captures.Count != 0 || code.HasDirectEval ||
            code.Parameters is not [{ IsRest: false } parameter] || code.Body is not
                [.., { Kind: OpKind.Return, Operands: [Operand.Temp result] }] ||
            code.Body.Count < 2 || code.Body[^2].Result != result || call.Result == null ||
            result.Type.Kinds != call.Result.Type.Kinds || call.IsOpen || call.StartsFiber) return null;

        List<Op> steps = [];
        var argument = new Operand.Named(parameter);
        Dictionary<Operand, Operand> mapped = new() { [argument] = input };
        foreach (var op in code.Body.Take(code.Body.Count - 1))
        {
            CompilationBudget.Checkpoint();
            if (op.Result is not { } id || op.IsOpen || op.Held != null || op.Regions.Count != 0 ||
                op.Operands.Any(p => p is not Operand.Constant && !mapped.ContainsKey(p))) return null;
            var output = id == result ? call.Result : Temp(id.Type);
            mapped[id] = output;
            switch (op)
            {
                case { Kind: OpKind.Read, Operands: [var owner], Name: { } key, Relies: Relies.PlainMember,
                        Detail: null, Class: null } when owner == argument && OwnName(key):
                    if (input.TypeOf.Only(Kinds.String))
                    {
                        if (key == "length" && id.Type.Only(Kinds.Number))
                            steps.Add(new(OpKind.Read) { Name = key, Operands = [input], Result = output, At = call.At });
                        else if (id != result && !IsIndex(key) &&
                            checker.GetPropertyOfType(checker.GetApparentType(checker.StringType), key) == null)
                            mapped[id] = Operand.Undefined;
                        else return null;
                    }
                    else if (definitions.GetValueOrDefault(input) is { } literal && Literal(literal) &&
                        literal.Parts.Any(p => p.Name == key && p.Value.TypeOf.Only(id.Type.Kinds)))
                        steps.Add(new(OpKind.Read) { Name = key, Operands = [input], Relies = Relies.PlainMember, Result = output, At = call.At });
                    else return null;
                    break;
                case { Kind: OpKind.TypeOf, Operands: [var item], Relies: Relies.None }:
                    steps.Add(new(OpKind.TypeOf) { Operands = [Value(item)], Result = output, At = call.At });
                    break;
                case { Kind: OpKind.Binary, Name: "+", Detail: "text", Relies: Relies.None, Operands: [var left, var right] }
                    when Value(left).TypeOf.Only(Kinds.String) || Value(right).TypeOf.Only(Kinds.String):
                    steps.Add(new(OpKind.Binary) { Name = "+", Detail = "text", Operands = [Value(left), Value(right)],
                        Result = output, At = call.At });
                    break;
                default: return null;
            }
        }
        return [.. steps];
        Operand Value(Operand operand) => mapped.GetValueOrDefault(operand) ?? operand;
    }
}
