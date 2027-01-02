using Caldril.Core;
using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using Operand = Caldril.Hil.Operand;
using Type = Caldril.TypeScript.Frontend.Checking.Type;

namespace Caldril.TypeScript.Frontend.Hil;

internal sealed partial class HilBuilder
{
    // Keep the original type pair only for the optional second question.
    // HIL needs a method's storage layout. The algebra also needs the
    // original TypeScript signatures for the assignment check.
    internal List<HilShapes.ViewCheck>? ViewChecks { get; init; }
}

internal sealed partial class HilShapes
{
    internal readonly record struct ViewCheck(Function Owner, Op Step, HilShapes Shapes, Type Source, Type Target);

    // spec: CMP-HIL-006(51). The outer list can lose or rearrange items.
    // An item obtained from it is still shared and has every obligation of
    // an ordinary assignment, including the signatures of its methods.
    internal bool SharedItems(Type source, Type target)
    {
        try
        {
            return checker.IsArrayType(source) && checker.IsArrayType(target) &&
                !checker.IsReadonlyArrayType(source) &&
                checker.GetTypeArguments(source) is [var from] && checker.GetTypeArguments(target) is [var to] &&
                Hides(from, to) == null && Takes(from, to, false) == null &&
                Asked(from, to, Ownership.Shared, CanBeWritten) == null;
        }
        catch (Exception error) when (IsUndecided(error)) { return false; }
    }
}

internal sealed partial class HilAlternatives
{
    // spec: CMP-HIL-006(51). Start at this particular view. A write in a
    // function that receives a different value says nothing about this one.
    private void SharedView(HilShapes.ViewCheck check)
    {
        CompilationBudget.Checkpoint();
        var view = check.Step;
        if (function.HasDirectEval || function.IsGenerator || changes.ContainsKey(view) ||
            view is not { Kind: OpKind.View, IsOpen: false, Relies: Relies.ViewHolds,
                Operands: [var source], Result: { } alias } || !Bans.Refusals(view, level).Any()) return;
        try
        {
            if (!new ViewUses(plans, exposed).Allows(this, alias) || !check.Shapes.SharedItems(check.Source, check.Target)) return;
            changes.Add(view, [new(OpKind.Narrow) { Operands = [source], From = source.TypeOf, Result = alias, At = view.At }]);
        }
        catch (Pause) { /* An unfinished proof leaves the original refusal. */ }
    }

    private sealed class ViewUses(Dictionary<Function, HilAlternatives> functions, HashSet<Caldril.Hil.Variable> visible)
    {
        private readonly Queue<(HilAlternatives Plan, Operand Value)> pending = new();
        private readonly HashSet<(HilAlternatives Plan, Operand Value)> seen = [];
        private int remaining = 1024;

        internal bool Allows(HilAlternatives owner, Operand root)
        {
            pending.Enqueue((owner, root));
            while (pending.TryDequeue(out var edge))
            {
                CompilationBudget.Checkpoint();
                if (!seen.Add(edge)) continue;
                var (plan, value) = edge;
                if (plan.uses.GetValueOrDefault(value) is not { } consumers) continue;
                foreach (var use in consumers)
                {
                    if (--remaining < 0 || use.IsOpen || plan.changes.ContainsKey(use)) return false;
                    if (use is { Kind: OpKind.Store, Operands: [var input], Variable: { } local, Relies: Relies.None } &&
                        input == value && plan.Private(local))
                        pending.Enqueue((plan, new Operand.Named(local)));
                    else if (use is { Kind: OpKind.Call, Target: Target.One target, Operands: [], Held: null,
                            Relies: Relies.None, Detail: null } && functions.TryGetValue(target.Function, out var called))
                    {
                        if (!Forward(use, value, called)) return false;
                    }
                    else if (!ArrayUse(plan, value, use)) return false;
                }
            }
            return true;
        }

        private bool Forward(Op call, Operand value, HilAlternatives called)
        {
            var target = called.Owner;
            if (target is not { Kind: FunctionKind.Function or FunctionKind.Arrow, IsAsync: false, IsGenerator: false,
                    HasDirectEval: false, ParameterSteps: 0, SharesArguments: false } || called.usesArguments ||
                call.StartsFiber || call.RunsLater || call.Parts.Count > remaining) return false;
            bool passed = false;
            for (int i = 0; i < call.Parts.Count; ++i)
            {
                var part = call.Parts[i];
                if (part.Kind != PartKind.Item || part.Key != null) return false;
                if (part.Value != value) continue;
                if (i >= target.Parameters.Count || target.Parameters[i] is not
                    { IsRest: false, Changes: false, IsCaptured: false } parameter || visible.Contains(parameter)) return false;
                pending.Enqueue((called, new Operand.Named(parameter)));
                passed = true;
            }
            return passed;
        }

        private bool ArrayUse(HilAlternatives plan, Operand value, Op use)
        {
            if (use.Operands is not [var receiver, ..] || receiver != value) return false;
            switch (use)
            {
                case { Kind: OpKind.Read, Name: "length", Relies: Relies.None, Detail: null }:
                case { Kind: OpKind.ReadAt, Operands: [_, var key] } when key.TypeOf.Only(Kinds.Number):
                case { Kind: OpKind.ForEach, Name: "of" }:
                    return true;
                case { Kind: OpKind.Read, Name: { } name, Result: { } method, Relies: Relies.None }:
                    // A method saved before an argument is evaluated must
                    // be called on this same receiver, never handed off.
                    return plan.uses.GetValueOrDefault(method) is [{ Kind: OpKind.Call, Held: { } held,
                        Target: Target.Library operation, Operands: [var owner] }] && owner == value &&
                        held == method && operation.Name == "Array." + name;
                case { Kind: OpKind.Call, Target: Target.Library library, Relies: Relies.DeclaredMember,
                    Detail: null, Operands: [_] } when use.Parts.Count <= 2 &&
                        use.Parts.All(p => p.Kind == PartKind.Item && p.Value != value):
                    switch (library.Name)
                    {
                        case "Array.pop" or "Array.shift": return use.Parts.Count == 0;
                        case "Array.at" or "Array.slice" or "Array.splice":
                            return use.Parts.All(p => p.Value.TypeOf.Only(Kinds.Number | Kinds.Undefined));
                        case "Array.includes" or "Array.indexOf" or "Array.lastIndexOf":
                            return true;
                        case "Array.reverse" when use.Parts.Count == 0:
                        case "Array.sort" when use.Parts.Count <= 1:
                            // Both methods return the same object.
                            if (use.Result != null) pending.Enqueue((plan, use.Result));
                            return true;
                    }
                    return false;
                default: return false;
            }
        }
    }
}
