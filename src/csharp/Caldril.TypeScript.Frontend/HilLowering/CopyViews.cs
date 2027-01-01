using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly HashSet<Function> copyFactories = [];

    // spec: TS-PATTERN-025(5). An open input can have own
    // properties beyond every name listed by the constraint.
    private static bool OpenSpread(Op op)
    {
        // An absent arm contributes no keys. A choice between
        // complete layouts needs only the union of their members.
        static bool Open(Caldril.Hil.Operand from) => from.TypeOf.Shape?.Value.Arms.Any(t =>
            t == Ty.Object || t == Ty.Unknown || t is View { Tail.Kind: not TailKind.Exact }) != false;
        return op.Kind == OpKind.Rest ? Open(op.Operands[0]) :
            op.Parts.Any(p => p.Kind == PartKind.Spread && Open(p.Value));
    }

    // spec: TS-PATTERN-004(4), TS-PATTERN-025(8). The inferred type
    // of the destination can reorder fields or widen literal values.
    // Give the destination a view too, leaving key order on the object.
    private void PlanCopyViews()
    {
        PlanDefaults();
        PlanChangedFields();
        HashSet<(Function, int)> copies = [];
        foreach (var (scope, op) in AllOps)
            if (op.Result is { } result && (op.Detail == "fresh assignment" ||
                op.Kind is OpKind.Object or OpKind.Rest && (FunctionLowering.CopiesInherited(op) || OpenSpread(op)) ||
                op.Kind == OpKind.If && Reordered(op)))
            {
                copies.Add((scope, result.Id));
                ViewOf(result.Type, copy: true);
            }
        // spec: TS-ASSIGN-016(5). A branch can prove the fields
        // of an inferred object without proving its physical layout.
        foreach (var (_, op) in AllOps)
        {
            if (op.Kind == OpKind.Call && op.Target is not Target.Library && op.Result is { } generic)
                ViewOf(generic.Type);
            // spec: TS-ASSIGN-016(5). A spread can combine objects
            // whose own fields hold nested records of different layouts.
            if (op.Kind == OpKind.Array && op.Parts.Any(p => p.Kind == PartKind.Spread) &&
                op.Result?.Type.Shape?.Value.Arms.ToArray() is [Sequence list] &&
                list.Item.Arms.ToArray() is [View { Tail.Kind: TailKind.Exact } row] &&
                row.Ordered.Any(RecordField)) mixedItems.Add(row);
            // A load can narrow a changing binding just as a test
            // narrows a constant. Neither changes its original fields.
            if ((op.Kind is OpKind.Narrow or OpKind.ReadAccessor || op is { Kind: OpKind.Load, From: not null }) &&
                op.Result is { } refined)
                ViewOf(refined.Type);
            if (op.Kind == OpKind.ForEach && op.Item is { } item) ViewOf(item.Type);
            // spec: TS-ASSIGN-016(5). The items of a list that began empty keep the layouts they were made with. The
            // callback that visits them has their final type, whose inner records can be views.
            if (VisitsOpenItems(op))
                foreach (var part in op.Parts)
                    if (part.Value is Caldril.Hil.Operand.Code { Function: var visit })
                        foreach (var p in visit.Parameters) ViewOf(p.Type);
            // spec: TS-PATTERN-021(3). The empty default can gain
            // keys through the optional fields of the chosen view.
            if (op.Kind == OpKind.If && op.Result?.Type.Shape?.Value.Arms.ToArray() is
                [View { ClassName: null, Tail.Kind: TailKind.Open } target] &&
                target.Ordered.Any(m => m.Optional && !m.Readonly))
                foreach (var region in op.Regions)
                    if (region.Body is [.., { Kind: OpKind.Object, Parts.Count: 0, Result: { } made },
                        { Kind: OpKind.Give, Operands: [var value] }] && made == value)
                        ViewOf(made.Type);
            // spec: TS-PATTERN-010(19). A default and the source
            // can supply objects with different optional fields.
            if (op.Kind is OpKind.If or OpKind.Read or OpKind.ReadAt or OpKind.View && op.Result is { } valueRead)
                ViewOf(valueRead.Type);
        }
        if (copies.Count == 0) return;
        // A choice gives the copy that one of its sides made, as in `u && { ...u }`. The inner choices come first.
        for (var more = true; more;)
        {
            more = false;
            foreach (var (scope, op) in AllOps)
                if (op is { Kind: OpKind.If, Result: { } chosen } && !copies.Contains((scope, chosen.Id)) &&
                    op.Regions.Any(region => region.Body.LastOrDefault() is { Kind: OpKind.Give, Operands: [Caldril.Hil.Operand.Temp given] } &&
                        copies.Contains((scope, given.Id))))
                {
                    copies.Add((scope, chosen.Id));
                    ViewOf(chosen.Type, copy: true);
                    more = true;
                }
        }
        // spec: TS-PATTERN-010(21). An open copy can have the same
        // fields as a closed literal and a different layout. A list
        // of such copies must read each through the common view.
        foreach (var (scope, op) in AllOps)
            if (op.Kind == OpKind.Array && op.Parts.Any(p => p.Kind == PartKind.Item &&
                p.Value is Caldril.Hil.Operand.Temp element && copies.Contains((scope, element.Id))) &&
                op.Result?.Type.Shape?.Value.Arms.ToArray() is [Sequence elements] &&
                elements.Item.Arms.ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Exact } record] &&
                record.Ordered.All(m => m.Kind == MemberKind.Data && m.Key.Kind == KeyKind.Text))
                itemViews.Add(record);
        // spec: TS-ASSIGN-024(64). A generic copy can be returned
        // through a local. No one layout describes every invocation.
        foreach (var (scope, op) in AllOps)
            if (op is { Kind: OpKind.Store, Variable: { } local, Operands: [Caldril.Hil.Operand.Temp held] } &&
                copies.Contains((scope, held.Id)) && StepsOf(scope).Any(s =>
                    s.Kind == OpKind.Return && s.Operands is [Caldril.Hil.Operand.Named named] && named.Variable == local))
            {
                copyFactories.Add(scope);
                ViewOf(scope.Result, copy: true);
            }
        foreach (var (scope, op) in AllOps)
            if (op.Kind == OpKind.Return && op.Operands is [Caldril.Hil.Operand.Temp returned] &&
                copies.Contains((scope, returned.Id)))
            {
                copyFactories.Add(scope);
                ViewOf(scope.Result, copy: true);
            }
        foreach (var (scope, op) in AllOps)
        {
            // spec: TS-ASSIGN-024(64). A generic setter can return a
            // fresh spread as T. Its inferred index signature describes
            // the computed name, not a dictionary promised to the caller.
            if (op is { Kind: OpKind.Object, Result: { } literal } &&
                scope.Body is [.., { Kind: OpKind.Return, Operands: [var value] }] && value == literal &&
                scope.Result.Shape?.Value.Arms.ToArray() is [View record])
                foreach (var part in op.Parts)
                    if (part is { Kind: PartKind.Member, Name: { } name, Value: Caldril.Hil.Operand.Code { Function: var factory } } &&
                        copyFactories.Contains(factory) && factory.Kind == FunctionKind.Arrow &&
                        factory.Result.Shape?.Value.Arms.ToArray() is [View { Tail.Kind: TailKind.Dictionary }] &&
                        record.Ordered.FirstOrDefault(m => m.Key.Name == name)?.Type.Arms.ToArray() is
                            [Hil.HilShapes.Callable { Result: var result }] && result == Ty.Unknown &&
                        literal.Type.Shape?.Value.Arms.ToArray() is [View { Tail.Kind: TailKind.Exact } layout])
                    {
                        callbackResults[factory] = Ty.Unknown;
                        handlerFields[(layout, name)] = factory;
                    }
            if (op.Result is { } called && (op.Target is Target.One direct && copyFactories.Contains(direct.Function) ||
                op.Kind is OpKind.Call or OpKind.Read && op.Target is not Target.Library &&
                    called.Type.Shape?.Value.Arms.ToArray() is [View { Tail.Kind: TailKind.Exact }]))
            {
                copies.Add((scope, called.Id));
                ViewOf(called.Type, copy: true);
            }
            if (op is { Kind: OpKind.Store, Variable: { } local, Operands: [Caldril.Hil.Operand.Temp held] } &&
                copies.Contains((scope, held.Id)))
                ViewOf(local.Type, copy: true);
        }

        // A field, a task and a generator give the copy at a type of their own.
        foreach (var (scope, op) in AllOps)
            if (op.Operands is [.., Caldril.Hil.Operand.Temp kept] && copies.Contains((scope, kept.Id)))
            {
                if (op is { Kind: OpKind.Write, Name: { } field, Operands: [var into, _] })
                {
                    foreach (var view in into.TypeOf.Shape?.Value.Arms.OfType<View>() ?? []) Held(view.Ordered.FirstOrDefault(m => m.Key.Name == field)?.Type);
                    if (scope.Class is { } home && home.Fields.Find(f => f.Name == field) is { } own) Held(own.Type.Shape?.Value);
                }
                else if (op.Kind is OpKind.Return or OpKind.Yield && (scope.IsAsync || scope.IsGenerator) &&
                    scope.Result.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Builtin { Arguments: [var given, ..] }]) Held(given);
                else continue;
                Held(kept.TypeOf.Shape?.Value);
            }

        // spec: CMP-HIL-015(4). A record can hold the copy, and every type that describes the record has its own
        // description of that member. All of them read it through the common view, and so the record itself.
        HashSet<(Function, int)> holders = [.. copies];
        HashSet<Caldril.Hil.Variable> named = [];
        foreach (var (scope, op) in AllOps)
            if (op is { Kind: OpKind.Store, Variable: { } local, Operands: [Caldril.Hil.Operand.Temp held] } && copies.Contains((scope, held.Id))) named.Add(local);
        foreach (var (scope, op) in AllOps)
            if (op is { Kind: OpKind.Object, Result: { Type.Shape: { } holder } whole })
                foreach (var part in op.Parts)
                    if (part is { Kind: PartKind.Member, Name: { } member } && (part.Value is Caldril.Hil.Operand.Temp value && holders.Contains((scope, value.Id)) ||
                        part.Value is Caldril.Hil.Operand.Named source && named.Contains(source.Variable)))
                    {
                        Held(part.Value.TypeOf.Shape?.Value);
                        foreach (var view in holder.Value.Arms.OfType<View>()) Held(view.Ordered.FirstOrDefault(m => m.Key.Name == member)?.Type);
                        Held(holder.Value);
                        holders.Add((scope, whole.Id));
                    }

        void Held(Ty? type)
        {
            if (type?.Arms.Where(t => t != Ty.Undefined && t != Ty.Null).ToArray() is [View record]) ReadByView(record);
        }

        // spec: CMP-HIL-015(4). A copy can select one of several
        // records. Even when the arms share a physical layout, the
        // copy keeps presence bits for the fields it actually received.
        void ViewOf(TypeRef type, bool copy = false)
        {
            // Nothing is read through the absence beside a copy.
            if (type.Shape?.Value.Arms.Where(t => !copy || t != Ty.Undefined && t != Ty.Null).ToArray() is not { } arms || !copy && arms.Length != 1 ||
                arms.Any(t => t is not View { ClassName: null, Tail.Kind: TailKind.Exact } view ||
                    view.Ordered.Any(m => m.Key.Kind != KeyKind.Text || m.Kind != MemberKind.Data))) return;
            foreach (var view in arms.Cast<View>())
            {
                if (view.Ordered.Length == 0) emptyChoices.Add(view);
                else itemViews.Add(view);
            }
        }

        static bool Reordered(Op branch) => branch.Result!.Type.Shape?.Value.Arms.ToArray() is
            [View { ClassName: null, Tail.Kind: TailKind.Exact } result] && branch.Regions.Any(r =>
                r.Body.LastOrDefault() is { Kind: OpKind.Give, Operands: [var input] } &&
                input.TypeOf.Shape?.Value.Arms.ToArray() is [View { Tail.Kind: TailKind.Exact } source] &&
                !source.Keys.SequenceEqual(result.Keys) && source.Keys.ToHashSet().SetEquals(result.Keys));
    }
}
