using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.Shapes;
using Operand = Caldril.Hil.Operand;
using Op = Caldril.Hil.Op;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // spec: TS-ASSIGN-007(33). A computed property can refer to
    // the same list through the index signature and through the type
    // of the selected key. Share slots and project records on read.
    private void PlanIndexedList(Op op)
    {
        if (op.Kind is not (OpKind.ReadAt or OpKind.WriteAt) ||
            op.Operands[0].TypeOf.Shape?.Value.Arms.ToArray() is not [View { Tail.Kind: TailKind.Dictionary } table] ||
            table.Facts.DictionaryBound?.Arms.OfType<Sequence>().ToArray() is not [var list] ||
            list.Item.Arms.ToArray() is not [View { ClassName: null }]) return;
        var item = op.Kind == OpKind.ReadAt ? op.Result?.Type : op.Operands[^1].TypeOf;
        if (item?.Shape?.Value.Arms.OfType<Sequence>().ToArray() is not [var selected] ||
            selected.Item == list.Item || selected.Item.Arms.ToArray() is not [View { ClassName: null }]) return;
        boxedItems.Add(list.Item);
        boxedItems.Add(selected.Item);
    }

    // spec: TS-ASSIGN-024(42,52). Each list selected from a mapped
    // record shares its slots with the reader or writer in the callee.
    private void PlanMappedInput(Caldril.Hil.Variable parameter, Operand argument, Class? home = null)
    {
        if (parameter.Type.Shape?.Value.Arms.ToArray() is not [View { ClassName: null, Ordered: [] }] ||
            argument.TypeOf.Shape?.Value.Arms.ToArray() is not [View { ClassName: null } record] ||
            !record.Ordered.Any(m => m.Type.Arms.Any(t => t is Sequence))) return;
        // Forwarding does not create a new record. The first actual
        // argument and every reader of its lists need the same slots.
        HashSet<Caldril.Hil.Variable> seen = [];
        Stack<Caldril.Hil.Variable> pending = new([parameter]);
        while (pending.TryPop(out var input))
        {
            if (!seen.Add(input) || input.Type.Shape?.Value is not { } mapped) continue;
            var accesses = input == parameter && home != null ? home.Functions.SelectMany(f => StepsOf(f)) :
                StepsOf(input.Owner);
            foreach (var access in accesses)
            {
                var target = access.Target switch
                {
                    Target.One one => one.Function,
                    Target.Value value => boundCalls.FunctionOf(value.Held),
                    _ => null,
                };
                if (target != null)
                    foreach (var (formal, part) in target.Parameters.Zip(access.Parts))
                    {
                        if (formal.IsRest || part.Kind != PartKind.Item) break;
                        // A saved reference has the same mapped shape
                        // as a direct argument or an indexed read.
                        if (part.Value.TypeOf.Shape?.Value == mapped &&
                            formal.Type.Shape?.Value.Arms.ToArray() is [View { ClassName: null, Ordered: [] }])
                            pending.Push(formal);
                    }
                if (access.Kind is not (OpKind.ReadAt or OpKind.WriteAt) ||
                    access.Operands[0].TypeOf.Shape?.Value != mapped) continue;
                var stored = access.Kind == OpKind.ReadAt ? access.Result?.Type : access.Operands[^1].TypeOf;
                if (stored?.Shape?.Value.Arms.ToArray() is not [Sequence list]) continue;
                boxedItems.Add(list.Item);
                foreach (var member in record.Ordered) Box(member.Type);
            }
        }
    }

    // Follow an implicit constructor to the declaration owning the map.
    private void PlanMappedLists(Class type, Op creation)
    {
        // This pass precedes class alias and runtime base resolution.
        // Only a direct declaration supplies a constructor here.
        if (creation.Parts.Count == 0) return;
        HashSet<Class> seen = [];
        for (Class? at = type; at != null && seen.Add(at); at = (at.Base as Operand.Made)?.Class)
        {
            if (at.Functions.Find(f => f.Kind == FunctionKind.Constructor) is not { } ctor) continue;
            foreach (var (parameter, part) in ctor.Parameters.Zip(creation.Parts))
                PlanMappedInput(parameter, part.Value, at);
            break;
        }
    }

    private sealed partial class FunctionLowering
    {
        // spec: TS-ASSIGN-016(5). A push narrows the type of later
        // reads. It cannot change the slots of the original empty list.
        private bool EvolvingList(Caldril.Hil.Variable binding) =>
            binding.Owner == function && !binding.IsCaptured &&
            owner.StepsOf(function).Where(s => s.Kind == OpKind.Store && s.Variable == binding)
                .ToArray() is { Length: > 0 } writes && writes.All(s =>
                    s.Operands[0].TypeOf.Shape?.Value.Arms.ToArray() is [var type] && IsEmpty(type));

        // spec: TS-PATTERN-005(2). A generic tuple may carry an array
        // of erased items. Keep the actual storage for a local reader.
        private IrType ReadList(Op op, IrType source, IrType target)
        {
            // spec: TS-VALUE-001(2). Presence and identity need
            // the array itself, without a claim on its item layout.
            if (op.Kind == OpKind.Read && target.IsArray && source.Kind == IrTypeKind.Object && op.Result is { } maybe &&
                owner.StepsOf(function).Where(s => s.Uses.Contains(maybe)).All(s =>
                    s.Kind is OpKind.Truth or OpKind.Absent or OpKind.Missing or OpKind.Same or OpKind.TypeOf))
                return target.IsNullable ? IrType.ArrayOf(Any).OrNull() : IrType.ArrayOf(Any);
            // spec: TS-ARRAY-018(1). NonNullable<T>[] returned by an
            // erased function keeps its object slots. A local append
            // boxes its argument just as the producer would.
            if (op is { Kind: OpKind.Call, Result: { } list } && source == IrType.ArrayOf(IrType.Object) &&
                target.IsArray && !target.IsNullable && source != target &&
                owner.StepsOf(function).Where(s => s.Uses.Contains(list)).ToArray() is
                    [{ Kind: OpKind.Store, Variable: { Kind: VariableKind.Const, IsCaptured: false, Changes: false } binding }] &&
                !IsKept(binding) && !owner.forward.Contains(binding) &&
                owner.StepsOf(function).Where(s => s.Kind == OpKind.Load && s.Variable == binding)
                    .All(load => load.Result is { } use && (ReadsHere(use) ||
                        owner.StepsOf(function).Where(s => s.Uses.Contains(use)).All(s =>
                            s is { Target: Target.Library { Name: "Array.push" }, Operands: [var receiver] } &&
                            receiver == use && s.Parts.All(p => p.Value != use && !p.Value.TypeOf.May(Kinds.Null | Kinds.Undefined))))))
            {
                localValues.Add(list);
                return source;
            }
            if (source == target || target is not { IsArray: true, IsNullable: false } ||
                source.Kind is not (IrTypeKind.Array or IrTypeKind.Object) || (op.Kind == OpKind.ForEach ? op.Item : op.Result) is not { } result ||
                op.Kind is not (OpKind.ReadAt or OpKind.Read or OpKind.Call or OpKind.ReadAccessor or OpKind.Narrow or OpKind.ForEach) ||
                source.IsArray && source.ElementType().Kind != IrTypeKind.Object && !source.ElementType().IsShape ||
                !ReadsOnly(function, result)) return target;
            var actual = source.IsArray ? source.NonNull() : IrType.ArrayOf(Any);
            if (actual == target) return target;
            if (owner.StepsOf(function).Where(s => s.Uses.Contains(result)).ToArray() is
                [{ Kind: OpKind.Store, Variable: { Kind: VariableKind.Const or VariableKind.Parameter, IsCaptured: false, Changes: false } local }] &&
                !IsKept(local) && !owner.forward.Contains(local) &&
                (local.Kind == VariableKind.Const || !function.Parameters.Contains(local)) &&
                ReadsHere(new Operand.Named(local)) &&
                owner.StepsOf(function).Where(s => s.Kind == OpKind.Load && s.Variable == local)
                    .All(load => load.Result is { } use && ReadsHere(use)))
            {
                localValues.Add(result);
                return actual;
            }
            return ReadsHere(result) ? actual : target;
        }

        // spec: VM-LAYOUT-011(5). A reader may pass the array to a
        // typed function or copy it. Both still need the declared slots.
        private bool ReadsHere(Operand source) => ReadsItems(source) &&
            owner.StepsOf(function).Where(s => s.Uses.Contains(source)).All(s =>
                s.Target is not Target.Library || s.Name is "join" or "map" or "forEach" or "some" or "every" or
                    "reduce" or "reduceRight" or "indexOf" or "lastIndexOf" or "includes" or "at");
    }
}
