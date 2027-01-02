using Caldril.Hil;
using Caldril.Core;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilAlternatives
{
    private sealed partial class ViewUses
    {
        // spec: CMP-HIL-006(52). A callback parameter can have several
        // callers. Find every possible function, then check each one's
        // uses of this particular argument. An unknown caller ends the proof.
        private bool Callback(Edge edge, Op call)
        {
            string? member = null;
            Operand origin;
            switch (call)
            {
                case { Target: Target.Value target, Operands: [], Held: null } when target.Held != edge.Value:
                    origin = target.Held;
                    break;
                case { Target: Target.Through, Operands: [var receiver], Held: { } held }
                    when receiver != edge.Value && held != edge.Value && Method(edge.Plan, call, receiver) is { } name:
                    origin = receiver;
                    member = name;
                    break;
                default: return false;
            }

            Queue<(HilAlternatives Plan, Operand Value)> incoming = [];
            HashSet<(HilAlternatives Plan, Operand Value)> visited = [];
            HashSet<Function> targets = [];
            incoming.Enqueue((edge.Plan, origin));
            while (incoming.TryDequeue(out var next))
            {
                CompilationBudget.Checkpoint();
                if (--remaining < 0) return false;
                if (!visited.Add(next)) continue;
                var (plan, input) = next;
                if (input is Operand.Named { Variable: { Kind: VariableKind.Parameter, IsRest: false,
                        Changes: false, IsCaptured: false } parameter })
                {
                    var index = plan.Owner.Parameters.IndexOf(parameter);
                    if (index < 0 || plan.Owner.ParameterSteps != 0 || plan.Owner.SharesArguments || plan.usesArguments ||
                        visible.Contains(parameter) || plan.DirectCalls() is not { Count: > 0 } calls ||
                        calls.Count > remaining) return false;
                    foreach (var (caller, site) in calls)
                    {
                        if (caller.changes.ContainsKey(site) || site.Parts.Count <= index) return false;
                        incoming.Enqueue((caller, site.Parts[index].Value));
                    }
                    continue;
                }
                var definition = plan.definitions.GetValueOrDefault(input);
                if (definition != null && plan.changes.ContainsKey(definition)) return false;
                if (input is Operand.Named local && plan.Private(local.Variable) &&
                    definition is { Kind: OpKind.Store, Operands: [var initial], Detail: null, Relies: Relies.None })
                {
                    incoming.Enqueue((plan, initial));
                    continue;
                }
                if (member != null)
                {
                    if (definition is not { Kind: OpKind.Object, Detail: null, IsOpen: false, Relies: Relies.None } ||
                        definition.Parts.Count > remaining ||
                        definition.Parts.Any(p => p is not { Kind: PartKind.Member, Name: { } key, Key: null } ||
                            !OwnName(key)) ||
                        definition.Parts.Where(p => p.Name == member).ToArray() is not [var property]) return false;
                    // Also walk the holder forward, including its *other*
                    // callers. A store through any of them can replace it.
                    pending.Enqueue(new(plan, input, Field: member, Handler: true));
                    input = property.Value;
                }
                if (plan.KnownFunction(input) is not { } callback ||
                    targets.Add(callback) && !Forward(call, edge, functions[callback])) return false;
            }
            return targets.Count != 0;
        }

        private static string? Method(HilAlternatives plan, Op call, Operand receiver) =>
            call is { Kind: OpKind.Call, Held: { } method, Target: Target.Through, Detail: null,
                Relies: Relies.None, Operands: [var owner] } && owner == receiver &&
            plan.definitions.GetValueOrDefault(method) is { Kind: OpKind.Read, Name: { } name, Operands: [var self],
                Class: null, IsOpen: false, Detail: null, Relies: Relies.PlainMember } read &&
            self == receiver && OwnName(name) && !plan.changes.ContainsKey(read) ? name : null;

        private static bool HandlerUse(Edge edge, Op use)
        {
            if (use is { Kind: OpKind.Read, Result: { } method } &&
                edge.Plan.uses.GetValueOrDefault(method) is [var invoke] && invoke.Held == method)
                return Method(edge.Plan, invoke, edge.Value) == edge.Field;
            return Method(edge.Plan, use, edge.Value) == edge.Field && use.Parts.All(p => p.Value != edge.Value);
        }
    }
}
