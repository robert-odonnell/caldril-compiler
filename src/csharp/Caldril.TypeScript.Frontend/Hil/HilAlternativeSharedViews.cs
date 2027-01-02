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
    internal bool SharedItems(Type source, Type target, bool exposesItems)
    {
        try
        {
            return checker.IsArrayType(source) && checker.IsArrayType(target) &&
                !checker.IsReadonlyArrayType(source) &&
                checker.GetTypeArguments(source) is [var from] && checker.GetTypeArguments(target) is [var to] &&
                Hides(from, to) == null && Takes(from, to, false) == null &&
                (!exposesItems && checker.IsTypeAssignableTo(from, to) ||
                    Asked(from, to, Ownership.Shared, CanBeWritten) == null);
        }
        catch (Exception error) when (IsUndecided(error)) { return false; }
    }

    // spec: CMP-HIL-006(52). The use walk checks each write against its
    // actual receiver. Keep all other assignment obligations, including
    // the presence of members, method signatures and hidden accessors.
    internal bool SharedFields(Type source, Type target, Func<Ty, bool> uses) =>
        Proves(source, original => original.Arms.All(a => a is View { Tail.Kind: TailKind.Open or TailKind.Exact }) &&
            uses(original) && Hides(source, target) == null && Takes(source, target, false) == null &&
            Asked(source, target, Ownership.Shared, static (_, _, _) => false) == null);

    internal bool Proves(Type source, Func<Ty, bool> check)
    {
        asked = 0;
        try { return check(Of(source)); }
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
            if (view.Detail == HilShapes.CanChange)
            {
                DictionaryFields(check, source, alias);
                return;
            }
            var graph = new ViewUses(plans, exposed);
            if (alias.Type.Kinds == Kinds.Array)
            {
                if (!graph.Allows(this, alias) || !check.Shapes.SharedItems(check.Source, check.Target, graph.ExposesItems)) return;
            }
            else if (!check.Shapes.SharedFields(check.Source, check.Target, type => graph.Allows(this, alias, type)))
            {
                // A private handoff can use a map only for a concrete
                // data contract. Its erased layout cannot stand in for T.
                if (view.Detail == HilShapes.IsWrittenSo && check.Shapes.Proves(check.Source, DataType))
                    PrivateParameter(source);
                return;
            }
            changes.Add(view, [new(OpKind.Narrow) { Operands = [source], From = source.TypeOf, Result = alias, At = view.At }]);
        }
        catch (Pause) { /* An unfinished proof leaves the original refusal. */ }
    }

    private sealed partial class ViewUses(Dictionary<Function, HilAlternatives> functions, HashSet<Caldril.Hil.Variable> visible)
    {
        // A path through a fresh container carries the same receiver when
        // its member is read. A callback holder must remain unmodified.
        private readonly record struct Edge(HilAlternatives Plan, Operand Value, Ty? Source = null,
            string? Field = null, bool Handler = false)
        {
            internal Edge As(HilAlternatives plan, Operand value) => this with { Plan = plan, Value = value };
        }

        private readonly Queue<Edge> pending = new();
        private readonly HashSet<Edge> seen = [];
        private int remaining = 1024;
        internal bool ExposesItems { get; private set; }

        internal bool Allows(HilAlternatives owner, Operand root, Ty? original = null)
        {
            pending.Enqueue(new(owner, root, original));
            while (pending.TryDequeue(out var edge))
            {
                CompilationBudget.Checkpoint();
                if (!seen.Add(edge)) continue;
                var plan = edge.Plan;
                var value = edge.Value;
                if (plan.uses.GetValueOrDefault(value) is not { } consumers) continue;
                foreach (var use in consumers)
                {
                    if (--remaining < 0 || use.IsOpen || plan.changes.ContainsKey(use)) return false;
                    if (use is { Kind: OpKind.Store, Operands: [var input], Variable: { } local, Relies: Relies.None } &&
                        input == value && plan.Private(local))
                        pending.Enqueue(edge.As(plan, new Operand.Named(local)));
                    else if (use is { Kind: OpKind.Call, Target: Target.One target, Operands: [], Held: null,
                            Relies: Relies.None, Detail: null } && functions.TryGetValue(target.Function, out var called))
                    {
                        if (!Forward(use, edge, called)) return false;
                    }
                    else if (edge.Handler)
                    {
                        if (!HandlerUse(edge, use)) return false;
                    }
                    else if (use is { Kind: OpKind.Call, Target: Target.Value or Target.Through, Relies: Relies.None,
                        Detail: null } && use.Parts.Any(p => p.Value == value))
                    {
                        if (!Callback(edge, use)) return false;
                    }
                    else if (edge.Source == null)
                    {
                        if (!ArrayUse(plan, value, use)) return false;
                    }
                    else if (!ObjectUse(edge, use, edge.Source)) return false;
                }
            }
            return true;
        }

        private bool Forward(Op call, Edge edge, HilAlternatives called)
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
                if (part.Value != edge.Value) continue;
                if (i >= target.Parameters.Count || target.Parameters[i] is not
                    { IsRest: false, Changes: false, IsCaptured: false } parameter || visible.Contains(parameter)) return false;
                pending.Enqueue(edge.As(called, new Operand.Named(parameter)));
                passed = true;
            }
            return passed;
        }

        // spec: CMP-HIL-006(52). Never give a value a narrower type on
        // the strength of the alias. Check what the original field contains
        // and what is actually stored. Follow nested objects as shared.
        private bool ObjectUse(Edge edge, Op use, Ty source)
        {
            var (plan, value, _, field, _) = edge;
            if (use.Class != null || use.Detail != null || use.Held != null) return false;
            switch (use)
            {
                case { Kind: OpKind.Same or OpKind.Absent or OpKind.Missing or OpKind.TypeOf,
                    Relies: Relies.None }:
                    return true;
                case { Kind: OpKind.Object, Relies: Relies.None, Result: { } packet } when field == null:
                    // The new literal itself is private. Only reading the
                    // corresponding data member can recover this alias.
                    if (use.Parts.Count > remaining || use.Parts.Any(p =>
                            p is not { Kind: PartKind.Member, Name: { } key, Key: null } || !OwnName(key)) ||
                        use.Parts.Where(p => p.Value == value).ToArray() is not [{ Name: { } containerKey }] ||
                        use.Parts.Count(p => p.Name == containerKey) != 1) return false;
                    pending.Enqueue(new(plan, packet, source, containerKey));
                    return true;
                case { Kind: OpKind.Write, Operands: [var receiver, var item], Name: { } name, Relies: Relies.PlainMember }
                    when field == null && receiver == value && OwnName(name) && item.TypeOf.Only(Kinds.Primitive):
                    return Proven(Evidence.Writable(source, name, HilShapes.StoredType(item)));
                case { Kind: OpKind.Read, Operands: [var receiver], Name: { } name, Relies: Relies.PlainMember,
                    Result: { } result } when receiver == value && OwnName(name):
                    if (field != null)
                    {
                        if (name != field) return true;
                        if (!result.Type.Only(Kinds.Object)) return false;
                        pending.Enqueue(new(plan, result, source));
                        return true;
                    }
                    if (Evidence.Member(source, name) is not Resolved<ReadSummary> { Evidence.Status: Status.Proven } member)
                        return false;
                    var actual = member.Value.Present;
                    // Comparing a saved value with undefined cannot expose
                    // even an uninstantiated type parameter for mutation.
                    if (result.Type.IsOpen && plan.uses.GetValueOrDefault(result) is { } readers &&
                        readers.All(r => r is { Kind: OpKind.Same or OpKind.Missing or OpKind.TypeOf or OpKind.Absent,
                            IsOpen: false, Relies: Relies.None }))
                        return Proven(Evidence.Readable(source, name, Ty.Unknown));
                    if (result.Type.Only(Kinds.Primitive) || result.Type.IsOpen)
                        return ScalarType(actual) && result.Type.Shape?.Value is { } expected &&
                            Proven(Evidence.Readable(source, name, expected));
                    if (member.Value.MayBeMissing || !result.Type.Only(Kinds.Object) ||
                        actual.Arms.Any(arm => arm is not View) ||
                        !Proven(Evidence.Readable(source, name, Ty.Unknown))) return false;
                    pending.Enqueue(new(plan, result, actual));
                    return true;
                default: return false;
            }
        }

        private bool ArrayUse(HilAlternatives plan, Operand value, Op use)
        {
            if (use.Operands is not [var receiver, ..] || receiver != value) return false;
            switch (use)
            {
                case { Kind: OpKind.Read, Name: "length", Relies: Relies.None, Detail: null }:
                    return true;
                case { Kind: OpKind.ReadAt, Operands: [_, var key] } when key.TypeOf.Only(Kinds.Number):
                case { Kind: OpKind.ForEach, Name: "of" }:
                    ExposesItems = true;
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
                    // Discarding the removed value gives nobody a new
                    // view of that item. A module can also export a result.
                    if (library.Name is "Array.pop" or "Array.shift" or "Array.at" or "Array.splice" or "Array.slice")
                        ExposesItems |= plan.Owner.Kind == FunctionKind.Module ||
                            use.Result != null && plan.uses.ContainsKey(use.Result);
                    switch (library.Name)
                    {
                        case "Array.pop" or "Array.shift": return use.Parts.Count == 0;
                        case "Array.at" or "Array.slice" or "Array.splice":
                            return use.Parts.All(p => p.Value.TypeOf.Only(Kinds.Number | Kinds.Undefined));
                        case "Array.includes" or "Array.indexOf" or "Array.lastIndexOf":
                            return true;
                        case "Array.reverse" when use.Parts.Count == 0:
                        case "Array.sort" when use.Parts.Count <= 1:
                            ExposesItems |= library.Name == "Array.sort";
                            // Both methods return the same object.
                            if (use.Result != null) pending.Enqueue(new(plan, use.Result));
                            return true;
                    }
                    return false;
                default: return false;
            }
        }
    }
}
