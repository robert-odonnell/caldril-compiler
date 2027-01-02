using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    private static readonly TypeRef Numbers = new("number[]", Kinds.Array)
        { Shape = new(() => new Caldril.Shapes.Sequence(Caldril.Shapes.Ty.Number)) };

    private Op? LocalNumbers(Operand.Named list) =>
        Private(list.Variable) && definitions.GetValueOrDefault(list) is { Kind: OpKind.Store, Operands: [var input] } &&
        uses.GetValueOrDefault(input) is [_] &&
        definitions.GetValueOrDefault(input) is { Kind: OpKind.Array, Relies: Relies.None } made &&
        made.Parts.All(p => p.Kind == PartKind.Item && p.Value.TypeOf.Only(Kinds.Number)) ? made : null;

    // spec: CMP-HIL-006(27). A resizable array loses both the exact length
    // and the guarantee that a particular index always supplies an element.
    private void Resize(Operand.Named tuple)
    {
        if (LocalNumbers(tuple) is not { } made || !declarations.TryGetValue(tuple.Variable, out var declaration)) return;
        var binding = new Variable(tuple.Variable.Name, VariableKind.Const, Numbers, function);
        var list = new Operand.Named(binding);
        var array = new Operand.Temp(made.Result!.Id, Numbers);
        var store = definitions[tuple];
        Dictionary<Op, Op[]> proposed = new()
        {
            [made] = [new(OpKind.Array) { Parts = made.Parts, Result = array, At = made.At }],
            [declaration] = [new(OpKind.Declare) { Variable = binding, At = declaration.At }],
            [store] = [new(OpKind.Store) { Variable = binding, Operands = [array], At = store.At }],
        };
        foreach (var use in uses[tuple])
        {
            if (use.Operands is not [var owner, ..] || owner != tuple || use.Held != null || use.IsOpen || use.Detail != null)
                return;
            switch (use)
            {
                case { Kind: OpKind.Call, Target: Target.Library { Name: "Array.push" or "Array.unshift" or
                    "Array.shift" or "Array.pop" }, Relies: Relies.DeclaredMember | Relies.SameLength }
                    when use.Parts.All(p => p.Kind == PartKind.Item && p.Value.TypeOf.Only(Kinds.Number)):
                    proposed.Add(use, [new(OpKind.Call) { Target = use.Target, Name = use.Name, Operands = [list],
                        Result = use.Result, Parts = use.Parts, Relies = Relies.DeclaredMember, At = use.At }]);
                    break;
                case { Kind: OpKind.Read, Name: "length", Relies: Relies.None, Result: { } length }:
                    var size = Temp(Number);
                    if (!Observe(length, size, proposed)) return;
                    proposed.Add(use, [new(OpKind.Read) { Name = "length", Operands = [list], Result = size, At = use.At }]);
                    break;
                case { Kind: OpKind.ReadAt, Operands: [_, var index], Relies: Relies.None, Result: { } item }
                    when Natural(index, out _):
                    var actual = Temp(Unknown);
                    if (!Observe(item, actual, proposed)) return;
                    proposed.Add(use, [new(OpKind.ReadAt) { Detail = HilBuilder.OrAbsent, Operands = [list, index],
                        Result = actual, At = use.At }]);
                    break;
                default: return;
            }
        }
        Commit(proposed);
    }

    // A gap in a fresh array can only be observed here by length or by
    // numeric iteration. For-of yields undefined at every hole, which the
    // arithmetic immediately converts to NaN. Bound the synthesized list.
    private void FillGap(Op write, Operand.Named list, int index, Operand item)
    {
        if (LocalNumbers(list) is not { } made || index <= made.Parts.Count ||
            index - made.Parts.Count > 64 || !function.Body.Contains(write) ||
            !function.Body.Contains(made) || uses[list].Count(x => x == write) != 1) return;
        foreach (var use in uses[list])
            if (use != write && use is not { Kind: OpKind.Read, Name: "length" } &&
                !(use is { Kind: OpKind.ForEach, Name: "of", Item: { } value } && NumericUse(value))) return;
        var missing = Temp(Number);
        var parts = Enumerable.Repeat(new Part(PartKind.Item, null, missing), index - made.Parts.Count)
            .Append(new(PartKind.Item, null, item)).ToArray();
        changes.Add(write, [new(OpKind.Global) { Name = "NaN", Relies = Relies.FixedGlobal, Result = missing, At = write.At },
            new(OpKind.Call) { Name = "push", Target = new Target.Library("Array.push"), Operands = [list], Parts = parts,
                Result = Temp(Number), Relies = Relies.DeclaredMember, At = write.At }]);
    }
}
