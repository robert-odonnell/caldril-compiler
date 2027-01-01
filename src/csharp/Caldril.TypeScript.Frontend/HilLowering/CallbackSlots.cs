using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;
using Variable = Caldril.Hil.Variable;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private sealed class CallbackSlots
    {
        public HashSet<Variable> Inputs { get; } = [];
        public HashSet<Ty> Parameters { get; } = [];
        public HashSet<View> Records { get; } = [];
        public int Count => Inputs.Count + Results.Count + Parameters.Count + Records.Count;
        public HashSet<Ty> Results { get; } = [];
    }

    private CallbackSlots? callbackSlots;
    private IrType CallInput(Ty input) => callbackSlots?.Parameters.Contains(input) == true ? Any : TypeOf(input);

    // spec: VM-VER-017(3). A function can enter generic code
    // under several signatures. Check a more specific argument
    // inside its original closure and a result at its typed use.
    private bool ShareCallbacks(CallbackSlots plan)
    {
        if (comparedSlots == null) return false;
        var before = plan.Count;
        foreach (var (actual, slot) in comparedSlots)
        {
            var exposed = signatures[actual.Index];
            var through = signatures[slot.Index];
            foreach (var (f, entry) in environments)
            {
                if (entry.Signature.Index != actual.Index || f.Class != null ||
                    packedListeners.Contains(f) || FixedTail(f) != null) continue;
                for (int i = 0; i < Math.Min(f.Parameters.Count, through.Parameters.Length); i++)
                {
                    var p = f.Parameters[i];
                    if (p.IsRest || Defaults(p) || DefaultInput(p) || checkedInputs.Contains(p)) continue;
                    var sent = through.Parameters[i];
                    var taken = exposed.Parameters[i];
                    if (sent != taken && taken != Any &&
                        (sent.Kind is IrTypeKind.Object or IrTypeKind.Class or IrTypeKind.Shape or IrTypeKind.Function))
                    {
                        plan.Inputs.Add(p);
                        if (taken.Kind == IrTypeKind.Class && p.Type.Shape?.Value.Arms.ToArray() is
                            [View { ClassName: null, Tail.Kind: TailKind.Exact } row] &&
                            row.Ordered.All(m => m.Key.Kind == KeyKind.Text && m.Kind == MemberKind.Data))
                            plan.Records.Add(row);
                    }
                }
            }
            foreach (var (name, type) in storage)
            {
                if (type.Kind != IrTypeKind.Function) continue;
                if (type.Index == slot.Index && (through.Result == IrType.Object && exposed.Result.IsNullable ||
                    through.Result.IsShape && (exposed.Result.IsShape || exposed.Result.Kind == IrTypeKind.Object) && through.Result != exposed.Result))
                    foreach (var call in name.Arms.OfType<Hil.HilShapes.Callable>())
                        plan.Results.Add(call.Result);
                if (type.Index != actual.Index) continue;
                foreach (var call in name.Arms.OfType<Hil.HilShapes.Callable>())
                    for (int i = 0; i < call.Parameters.Length && i < through.Parameters.Length && i < exposed.Parameters.Length; ++i)
                    {
                        var sent = through.Parameters[i];
                        var taken = exposed.Parameters[i];
                        if (taken != sent && (taken.IsShape && sent.IsShape || taken == IrType.Object && sent == Any))
                            plan.Parameters.Add(call.Parameters[i]);
                    }
            }
        }
        return before != plan.Count;
    }

    private sealed partial class FunctionLowering
    {
        // spec: TS-RECORD-004(14). A present optional property
        // may hold undefined. Preserve the value of a pair read
        // through String or a test in an entries callback.
        private bool ReadsEntryValue(Op op)
        {
            if (op is not { Kind: OpKind.ReadAt, Operands: [Operand.Named { Variable: var p }, Operand.Constant { Text: "1" }] } ||
                function.Parameters.Count == 0 || function.Parameters[0] != p || p.Changes) return false;
            var code = new Operand.Code(function);
            if (owner.AllOps.Where(pair => pair.Op.Uses.Contains(code)).ToArray() is not
                [{ Function: var caller, Op: { Target: Target.Library { Name: "Array.map" }, Operands: [var entries] } }]) return false;
            return owner.StepsOf(caller).Any(step => step.Result == entries &&
                step.Target is Target.Library { Name: "Object.entries" });
        }

        // spec: TS-PATTERN-019(42). A returned rest closure knows
        // its own entry. Use it when all calls are made here.
        private bool KeepsEntry(Op op, IrType type, Operand.Temp result)
        {
            if (op.Kind != OpKind.Call || type is not { Kind: IrTypeKind.Function, IsNullable: false } ||
                TypeOf(result.Type).Kind != IrTypeKind.Function) return false;
            return owner.StepsOf(function).Where(s => s.Uses.Contains(result)).ToArray() switch
            {
                [{ Target: Target.Value { Held: var callee } } call] =>
                    callee == result && call.Parts.All(p => p.Value != result),
                [{ Kind: OpKind.Store, Variable: { } binding }] => owner.rest.Contains(type.Index) && DirectCalls(binding),
                _ => false,
            };
        }
    }
}
