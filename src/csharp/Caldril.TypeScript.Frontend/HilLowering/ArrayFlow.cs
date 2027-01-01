using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed partial class FunctionLowering
    {
        // spec: VM-LAYOUT-011(5). A branch, return, or callback
        // passes along the same array. Follow all known consumers.
        private bool ArrayFlow(Function scope, Op op, Operand alias, Queue<(Function, Operand)> pending)
        {
            // spec: VM-LAYOUT-011(5). A containing literal retains
            // the same array. Follow each element read to its consumers.
            if (op is { Kind: OpKind.Array, Result: { } outer } &&
                op.Parts.All(p => p.Kind == PartKind.Item) &&
                owner.Consumers(scope, outer) is
                    [{ Kind: OpKind.Store, Variable: { Kind: VariableKind.Const, IsCaptured: false } container }] &&
                !IsKept(container) && !owner.forward.Contains(container))
            {
                var name = new Operand.Named(container);
                foreach (var read in owner.StepsOf(scope))
                {
                    if (read.Kind == OpKind.Load && read.Variable == container) return false;
                    if (!read.Uses.Contains(name)) continue;
                    if (read is not { Kind: OpKind.ReadAt, Operands: [var containerRead, _], Result: { } extracted } || containerRead != name)
                        return false;
                    pending.Enqueue((scope, extracted));
                }
                return true;
            }
            // spec: VM-LAYOUT-011(5). Set reads each element and retains
            // the elements alone. No alias to the input array escapes.
            if (op is { Kind: OpKind.New, Target: Target.Library { Name: "Set" or "globalThis.Set" },
                Parts: [{ Kind: PartKind.Item, Value: var itemsOfSet }] } && itemsOfSet == alias) return true;
            if (op.Target is Target.Library { Name: "JSON.stringify" } && op.Parts is [{ Value: var serialized }] && serialized == alias)
                return true;
            if (op.Target is Target.Library { Name: "Array.isArray" } || ReadsEntries(op, alias) ||
                ErasedUse(scope, op, alias)) return true;
            // spec: TS-JSON-001(1). An array built solely for
            // serialization does not write through its elements.
            if (op is { Kind: OpKind.Array, Result: { } rows } &&
                op.Parts.All(p => p.Kind == PartKind.Item) &&
                owner.Consumers(scope, rows) is
                    [{ Target: Target.Library { Name: "JSON.stringify" }, Parts: [{ Kind: PartKind.Item, Value: var inputRows }] }] &&
                inputRows == rows) return true;
            if (op.Target is Target.Library { Name: "Console.log" or "Console.error" or "Console.warn" } &&
                op.Parts.All(p => p.Kind == PartKind.Item)) return true;
            // spec: VM-LAYOUT-011(5). Destructuring reads the
            // source. Its rest array is a fresh slice.
            if (op is { Kind: OpKind.Items, Item: { } items, Operands: [var input] } && input == alias)
                return owner.Consumers(scope, items)
                    .All(s => s.Kind == OpKind.ReadAt && s.Operands[0] == items);
            // Follow the same set of overrides as ReadsSlot. Enqueue
            // them here so that mutually recursive calls terminate.
            if (op is { Kind: OpKind.Call, Target: Target.OneOf methods } &&
                !op.Operands.Contains(alias) && op.Parts.All(p => p.Kind == PartKind.Item))
            {
                var found = false;
                foreach (var method in owner.program.Functions)
                {
                    if (method.Kind != FunctionKind.Method || method.Member != methods.Method || method.IsStatic) continue;
                    if (method.Parameters.Any(p => p.IsRest)) return false;
                    for (var i = 0; i < op.Parts.Count && i < method.Parameters.Count; ++i)
                    {
                        if (op.Parts[i].Value != alias) continue;
                        if (!ReadonlyList(method.Parameters[i].Type)) return false;
                        pending.Enqueue((method, new Operand.Named(method.Parameters[i])));
                        found = true;
                    }
                }
                return found;
            }
            // spec: VM-LAYOUT-011(5). A helper can forward an array
            // to a constructor. Follow the receiving parameter as well.
            if (op is { Kind: OpKind.New, Target: Target.OneOf creation } &&
                owner.byName.TryGetValue(creation.Method, out var type) &&
                type.Functions.Find(f => f.Kind == FunctionKind.Constructor) is { } constructor &&
                !op.Operands.Contains(alias) && op.Parts.All(p => p.Kind == PartKind.Item) &&
                !constructor.Parameters.Any(p => p.IsRest))
            {
                for (var i = 0; i < op.Parts.Count && i < constructor.Parameters.Count; i++)
                    if (op.Parts[i].Value == alias)
                        pending.Enqueue((constructor, new Operand.Named(constructor.Parameters[i])));
                return true;
            }
            if (op.Kind == OpKind.Give)
            {
                var branch = owner.StepsOf(scope).FirstOrDefault(s =>
                    s.Kind == OpKind.If && s.Regions.Any(r => r.Body.Contains(op)));
                if (branch?.Result == null) return false;
                pending.Enqueue((scope, branch.Result));
                return true;
            }
            if (op.Kind == OpKind.Write && op.Operands is [Operand.Named { Variable.Kind: VariableKind.This }, var item] &&
                item == alias && scope is { Kind: FunctionKind.Constructor, Class: { } c } &&
                c.Fields.Any(f => f.Name == op.Name && f.IsReadonly && ReadonlyList(f.Type)))
            {
                foreach (var (caller, read) in owner.ReadsOf(op.Name))
                    if (read.Result is { } value)
                        pending.Enqueue((caller, value));
                return true;
            }
            // spec: VM-LAYOUT-011(5). Follow an inline selector
            // whose only caller reads the array that it returns.
            if (op.Kind == OpKind.Return && scope.Kind == FunctionKind.Arrow && !scope.IsAsync &&
                !scope.IsGenerator)
            {
                var code = new Operand.Code(scope);
                var uses = owner.UsesOfCode(scope).ToArray();
                if (DirectArrowCall(scope) is { } called)
                {
                    pending.Enqueue(called);
                    return true;
                }
                if (uses is not [{ Op: { Target: Target.One direct } use }] ||
                    use.Parts.Any(p => p.Kind != PartKind.Item) || use.Uses.Count(p => p == code) != 1 ||
                    direct.Function.Parameters.Any(p => p.IsRest)) return false;
                var i = use.Parts.ToList().FindIndex(p => p.Value == code);
                if (i < 0 || i >= direct.Function.Parameters.Count) return false;
                var parameter = direct.Function.Parameters[i];
                var binding = new Operand.Named(parameter);
                if (parameter.Changes || parameter.IsCaptured ||
                    owner.StepsOf(direct.Function).Where(s => s.Uses.Contains(binding) || s.Variable == parameter)
                        .ToArray() is not [{ Target: Target.Value fn, Result: { } result } invoke] ||
                    fn.Held != binding || invoke.Parts.Any(p => p.Value == binding)) return false;
                pending.Enqueue((direct.Function, result));
                return true;
            }
            if (scope.Kind != FunctionKind.Function || scope.IsAsync || scope.IsGenerator || owner.closures.Contains(scope))
                return false;
            if (op.Kind == OpKind.Return && ReadonlyList(scope.Result))
            {
                var found = false;
                foreach (var (caller, site) in owner.CallsOf(scope))
                    if (site.Result is { } value)
                    {
                        pending.Enqueue((caller, value));
                        found = true;
                    }
                return found;
            }
            if (op.Target is not Target.Value { Held: Operand.Named callback } ||
                op.Parts is not [{ Kind: PartKind.Item } part] || part.Value != alias || callback.Variable.Changes)
                return false;
            var position = scope.Parameters.IndexOf(callback.Variable);
            if (position < 0) return false;
            var supplied = false;
            foreach (var (_, site) in owner.CallsOf(scope))
            {
                if (site.Parts.Count <= position || site.Parts.Any(p => p.Kind != PartKind.Item) ||
                    site.Parts[position].Value is not Operand.Code { Function: var called } ||
                    called.Parameters is not [{ IsRest: false, Changes: false } formal]) return false;
                pending.Enqueue((called, new Operand.Named(formal)));
                supplied = true;
            }
            return supplied;
        }

        // spec: VM-LAYOUT-011(5). With a virtual call every possible
        // receiver must be known to read the array without writing it.
        private bool ReadsSlot(Function method, int position)
        {
            if (method.Member == null ||
                !ReadonlyList(method.Parameters[position].Type)) return false;
            foreach (var other in owner.program.Functions)
            {
                if (other.Kind != method.Kind || other.Member != method.Member || other.IsStatic ||
                    position >= other.Parameters.Count) continue;
                if (other.Parameters[position].IsRest || !ReadsOnly(other.Parameters[position])) return false;
            }
            return true;
        }

        private (Function, Operand)? DirectArrowCall(Function arrow)
        {
            if (arrow.Kind != FunctionKind.Arrow || arrow.IsAsync || arrow.IsGenerator) return null;
            var code = new Operand.Code(arrow);
            return !owner.CallsOf(arrow).Any() && owner.UsesOfCode(arrow).ToArray() is
                [{ Function: var caller, Op: { Target: Target.Value { Held: var invoked }, Result: { } result } call }] &&
                invoked == code && arrow.Within == caller && call.Uses.Count(p => p == code) == 1
                ? (caller, result) : null;
        }

        private bool ReadsResult()
        {
            if (function.Kind != FunctionKind.Function || function.IsAsync ||
                function.IsGenerator || owner.closures.Contains(function)) return false;
            var sites = owner.CallsOf(function).ToArray();
            return sites.Length > 0 && sites.All(pair => pair.Op.Result is { } value && ReadsOnly(pair.Function, value));
        }

        private static bool ReadonlyList(TypeRef type) => type.Shape?.Value is { } shape && ReadonlyList(shape);

        private static bool ReadonlyList(Caldril.Shapes.Ty type) => type.Arms
            .Where(t => t != Caldril.Shapes.Ty.Null && t != Caldril.Shapes.Ty.Undefined).ToArray()
                is [Caldril.Shapes.Sequence { Readonly: true }];
    }
}
