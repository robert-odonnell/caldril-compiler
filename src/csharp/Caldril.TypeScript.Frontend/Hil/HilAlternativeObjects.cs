using System.Globalization;
using Caldril.Hil;
using Ty = Caldril.Shapes.Ty;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    private static readonly TypeRef Strings = new("string[]", Kinds.Array)
        { Shape = new(() => new Caldril.Shapes.Sequence(Ty.String)) };

    // spec: CMP-HIL-006(35). The key set of a private object assembled
    // from fresh records is fixed. Order indices before names at each
    // prototype depth, and omit inherited names shadowed by an own key.
    private void KnownKeysLoop(Op loop, Operand.Named input)
    {
        if (!Private(input.Variable) || uses[input].Count != 1 ||
            !declarations.TryGetValue(input.Variable, out var declaration) ||
            definitions.GetValueOrDefault(input) is not { Operands: [var result] } store || uses[result].Count != 1 ||
            definitions.GetValueOrDefault(result) is not { Target: Target.Library { Name: "Object.assign" },
                Parts: [{ Value: var instance }, ..] } assign || !Direct(assign) ||
            assign.Parts.Any(p => p.Kind != PartKind.Item) ||
            definitions.GetValueOrDefault(instance) is not { Target: Target.Library { Name: "Object.create" },
                Parts: [{ Kind: PartKind.Item, Value: var parent }], Held: null } create || uses[instance].Count != 1 ||
            definitions.GetValueOrDefault(parent) is not { } prototype || !Literal(prototype) || uses[parent].Count != 1) return;
        List<string> ownKeys = [];
        foreach (var source in assign.Parts.Skip(1))
        {
            if (definitions.GetValueOrDefault(source.Value) is not { } from || uses[source.Value].Count != 1) return;
            if (Literal(from)) ownKeys.AddRange(from.Parts.Select(p => p.Name!));
            else if (CreatedClass(source.Value) is { } type && !type.Functions.Any(f => f.Kind == FunctionKind.Constructor) &&
                type.Fields.All(f => f.Key == null && !f.IsAccessor && !f.IsAbstract && !f.Name.StartsWith('#')) &&
                type.Functions.Where(f => f.Kind == FunctionKind.Fields).SelectMany(f => f.Body)
                    .All(step => step is { Kind: OpKind.Write, Detail: "define", Operands: [_, Operand.Constant] }))
                ownKeys.AddRange(type.Fields.Where(f => !f.IsStatic).Select(f => f.Name));
            else return;
        }
        if (ownKeys.Contains("__proto__", StringComparer.Ordinal)) return;
        var names = ownKeys.OrderBy(Order).Concat(prototype.Parts.Select(p => p.Name!).OrderBy(Order))
            .Distinct(StringComparer.Ordinal).Select(key => new Part(PartKind.Item, null, Key(key))).ToArray();
        var keys = Temp(Strings);
        Dictionary<Op, Op[]> proposed = new()
        {
            [create] = [], [assign] = [], [declaration] = [], [store] = [],
            [loop] = [
                new(OpKind.Array) { Parts = names, Result = keys, At = loop.At },
                new(OpKind.ForEach) { Name = "of", Operands = [keys], Item = loop.Item, Detail = loop.Detail,
                    Regions = loop.Regions, Relies = Relies.DeclaredMember, At = loop.At }],
        };
        if (assign.Held != null) proposed.Add(definitions[assign.Held], []);
        Commit(proposed);

        static uint Order(string name) => uint.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var index) &&
            index.ToString(CultureInfo.InvariantCulture) == name ? index : uint.MaxValue;
    }

    // spec: CMP-HIL-006(30). A sole call to the resolver with a primitive
    // can be expressed as a continuation on an already resolved task.
    // This schedules the resolver job before resuming the awaiting code.
    private void ShowThen(Op view, Operand.Named thenable)
    {
        if (!Private(thenable.Variable) || uses[thenable].Count != 1 ||
            definitions.GetValueOrDefault(thenable) is not { Operands: [var instance] } ||
            definitions.GetValueOrDefault(instance) is not { Kind: OpKind.Object } literal ||
            literal.Parts.Any(p => p.Kind is not (PartKind.Method or PartKind.Member) || p.Name == "__proto__") ||
            literal.Parts.Where(p => p.Name == "then").ToArray() is not [
                { Kind: PartKind.Method, Value: Operand.Code { Function: { Parameters: [var done], Body:
                    [{ Kind: OpKind.Call, Target: Target.Value { Held: Operand.Named called },
                        Parts: [{ Kind: PartKind.Item, Value: Operand.Constant resolved }] }],
                    IsAsync: false, IsGenerator: false, HasDirectEval: false } } }] ||
            uses[instance].Count != 1 || called.Variable != done || resolved.Kinds is not (Kinds.String or Kinds.Number or Kinds.Boolean)) return;
        var valueType = resolved.Kinds switch { Kinds.String => TypeRef.Textual, Kinds.Number => Number, _ => TypeRef.Boolean };
        var taskType = new TypeRef("Promise<" + valueType.Text + ">", Kinds.Object)
            { Shape = new(() => new HilShapes.Builtin("Promise", [valueType.Shape!.Value])) };
        Dictionary<Op, Op[]> proposed = new() { [view] = [] };
        List<(Op Resolve, Operand.Temp Promise)> jobs = [];
        if (!AllUses(view.Result!, proposed, (held, use) =>
        {
            if (use.Kind == OpKind.TypeOf)
                proposed.Add(use, [new(OpKind.TypeOf) { Operands = [thenable], Result = use.Result, At = use.At }]);
            else if (use is { Kind: OpKind.Call, Target: Target.Library { Name: "Promise.resolve" }, Held: null,
                Parts: [{ Kind: PartKind.Item } input], Result: { } task } && input.Value == held &&
                uses.GetValueOrDefault(task) is [{ Kind: OpKind.Await, Result: { } observed } wait])
            {
                var promise = Temp(taskType);
                var value = Temp(valueType);
                if (!Observe(observed, value, proposed)) return false;
                jobs.Add((use, promise));
                proposed.Add(wait, [new(OpKind.Await) { Operands = [promise], Result = value, At = wait.At }]);
            }
            else return false;
            return true;
        }) || proposed.Keys.Any(changes.ContainsKey) || jobs.Any(job => changes.ContainsKey(job.Resolve))) return;
        foreach (var (resolve, promise) in jobs)
        {
            var start = Temp(new("Promise<void>", Kinds.Object)
                { Shape = new(() => new HilShapes.Builtin("Promise", [Ty.Undefined])) });
            var job = Helper("resolve", resolve.At, valueType);
            job.Body.Add(Return(resolved, resolve.At));
            proposed.Add(resolve, [
                new(OpKind.Call) { Name = resolve.Name, Target = resolve.Target, Operands = resolve.Operands,
                    Relies = Relies.FixedGlobal, Result = start, At = resolve.At },
                new(OpKind.Function) { Function = job, At = resolve.At },
                new(OpKind.Call) { Name = "then", Target = new Target.Library("Promise.then"), Operands = [start],
                    Relies = Relies.DeclaredMember, Parts = [new(PartKind.Item, null, new Operand.Code(job))],
                    RunsLater = true, Result = promise, At = resolve.At }]);
        }
        Commit(proposed);
    }
}
