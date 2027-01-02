using System.Globalization;
using Caldril.Core;
using Caldril.Hil;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    // spec: CMP-HIL-006(26,45). The supplied argument count cannot be
    // inferred from parameter values. A private function with only direct
    // calls can receive the actual count in one extra internal parameter.
    private void FixedArguments()
    {
        if (argumentReads.Count == 0 || function.Kind != FunctionKind.Function || function.SharesArguments ||
            function.IsAsync || function.Parameters.Any(p => p.IsRest) || DirectCalls() is not { } calls) return;
        Variable? count = null;
        Dictionary<Op, Op[]> proposed = [];
        foreach (var op in argumentReads)
        {
            if (changes.ContainsKey(op) || uses.GetValueOrDefault(op.Result!) is not [var read] ||
                read is not { Held: null, Detail: null, Relies: Relies.PlainMember, IsOpen: false, Result: { } result }) return;
            Variable parameter;
            switch (read)
            {
                case { Kind: OpKind.Read, Name: "length" }:
                    parameter = count ??= new("<>argc", VariableKind.Parameter, Number, function);
                    break;
                case { Kind: OpKind.ReadAt, Operands: [_, var key] } when Natural(key, out int index) &&
                        index < function.Parameters.Count && function.ParameterSteps == 0 &&
                        function.Parameters[index] is { Changes: false } original:
                    // A default, pattern or assignment may already have
                    // changed a parameter while arguments still holds the input.
                    parameter = original;
                    break;
                default: return;
            }
            proposed.Add(op, []);
            proposed.Add(read, [new(OpKind.Load) { Variable = parameter, Result = result, At = read.At }]);
        }
        if (proposed.Keys.Any(changes.ContainsKey)) return;
        if (count != null)
        {
            if (calls.Any(pair => pair.Plan.changes.ContainsKey(pair.Call) || pair.Call is not
                    { Relies: Relies.None, Detail: null, Operands: [], Held: null, IsOpen: false, StartsFiber: false,
                        RunsLater: false, Reaches: [], From: null })) return;
            // Prepend a constant so omitted optional arguments stay omitted.
            // The public length and every source argument keep their meaning.
            function.Parameters.Insert(0, count);
            foreach (var (plan, call) in calls)
            {
                var length = new Operand.Constant(call.Parts.Count.ToString(CultureInfo.InvariantCulture), Kinds.Number);
                plan.changes.Add(call, [new(OpKind.Call)
                {
                    Target = call.Target, Name = call.Name, Parts = [new(PartKind.Item, null, length), .. call.Parts],
                    Result = call.Result, At = call.At,
                }]);
            }
        }
        Commit(proposed);
    }

    private readonly List<Op> argumentReads = [];

    private List<(HilAlternatives Plan, Op Call)>? DirectCalls()
    {
        var code = new Operand.Code(function);
        if (!function.IsDeclared || own.Modules.Any(m => m.Exports.Any(e => e.Value == code) ||
                m.Globals.Any(g => g.Value == code))) return null;
        List<(HilAlternatives, Op)> calls = [];
        foreach (var (owner, step) in own.Ops)
        {
            CompilationBudget.Checkpoint();
            if (step.Uses.Contains(code) || step.Space?.Exports.Any(e => e.Value == code) == true ||
                step.Regions.Any(r => r.Test == code) || step.Target is Target.OneOf group && group.Functions.Contains(function))
                return null;
            if (step.Target is not Target.One target || target.Function != function) continue;
            if (step.Kind != OpKind.Call || step.Parts.Any(p => p.Kind != PartKind.Item) || owner.HasDirectEval ||
                owner.IsGenerator || !plans.TryGetValue(owner, out var plan)) return null;
            calls.Add((plan, step));
        }
        return calls.Count == 0 ? null : calls;
    }
}
