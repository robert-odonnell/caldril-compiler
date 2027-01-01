using Caldril.Backend.Ir;
using Caldril.Hil;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly HashSet<View> emptyChoices = [];
    private readonly HashSet<View> itemViews = [];
    private readonly HashSet<Ty> boxedItems = [];
    private readonly Hil.ParameterWrites boundCalls = new();

    // spec: TS-ARRAY-015(1). A flat result can contain objects from
    // different sources. The common fields describe a view of each object.
    // spec: CMP-HIL-009(1)
    private void PlanContainers()
    {
        PlanCopyViews();
        PlanPredicates();
        var open = program.Functions.Where(f => f.Class != null && f.Member != null && Open(f.Result))
            .Select(f => f.Member!).ToHashSet(StringComparer.Ordinal);
        var staticArrays = byName.Values.SelectMany(c => c.Fields)
            .Where(f => f.IsStatic && f.Type.May(Kinds.Array)).ToLookup(f => f.Name, StringComparer.Ordinal);
        Dictionary<(Function, int), Op> handlers = [];
        foreach (var (scope, op) in AllOps)
        {
            if (op.PatternError is { } error) Lacks(error.Message, error.At);
            // spec: CMP-HIL-020(9). A then function that only throws
            // gets its result slot from the field or getter declaration.
            if ((op is { Kind: OpKind.Write, Name: "then" } ||
                op.Kind == OpKind.Return && scope is { Kind: FunctionKind.Getter, Member: "then" }) &&
                op.Operands is [.., Caldril.Hil.Operand.Code { Function: var handler }] && handler.Result.Shape?.Value == Ty.Never)
            {
                if (op.Kind == OpKind.Return) PlanInput(scope.Result.Shape?.Value, handler);
                else if (op.Operands is [var instance, _] &&
                    instance.TypeOf.Shape?.Value.Arms.ToArray() is [View receiver])
                    PlanInput(receiver.Ordered.FirstOrDefault(m => m.Key.Name == "then")?.Type, handler);
            }
            if (op.Kind == OpKind.Regex || op.Target is Target.Library { Name: "RegExp.exec" or "String.match" or "String.matchAll" })
                canHaveMatches = true;
            PlanRecordFields(scope, op);
            if (op is { Kind: OpKind.Store, Variable: { } destinationVariable, Operands: [var stored] })
                PlanPromiseLists(stored.TypeOf, destinationVariable.Type);
            if (op is { Kind: OpKind.New, Target: Target.Library { Name: "Promise" or "globalThis.Promise" },
                Parts: [{ Value: Caldril.Hil.Operand.Code { Function: var executor } }], Result: { } pending } &&
                executor.Parameters is [var resolve, ..])
                foreach (var step in StepsOf(executor))
                    if (step is { Target: Target.Value { Held: Caldril.Hil.Operand.Named resolver }, Parts: [{ Value: var argument }] } &&
                        resolver.Variable == resolve)
                        PlanPromiseLists(argument.TypeOf, pending.Type);
            if (op.Target is Target.One direct)
                foreach (var (part, parameter) in op.Parts.Zip(direct.Function.Parameters))
                {
                    PlanWritableFields(part.Value.TypeOf, parameter.Type);
                    PlanPromiseLists(part.Value.TypeOf, parameter.Type);
                }
            if (op.Kind == OpKind.New && op.Target is Target.OneOf creation &&
                byName.TryGetValue(creation.Method, out var constructedClass))
                PlanMappedLists(constructedClass, op);
            // spec: TS-ASYNC-009(5). Promise.resolve keeps the original
            // literal, including optional slots writable after await.
            if (op is { Target: Target.Library { Name: "Promise.resolve" }, Parts: [{ Value: var resolved }] } &&
                resolved.TypeOf.Shape?.Value.Arms.ToArray() is [View { Tail.Kind: TailKind.Exact } fresh] &&
                op.Result?.Type.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Builtin { Arguments: [var itemType] }] &&
                op.Result is { } promise)
            {
                var assigned = StepsOf(scope).FirstOrDefault(s => s is { Kind: OpKind.Store,
                    Operands: [var value] } && value == promise)?.Variable;
                if (assigned?.Type.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: "Promise", Arguments: [var assignedType] }])
                    itemType = assignedType;
                if (itemType.Arms.ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Open } destination])
                    foreach (var m in destination.Ordered)
                        if (m is { Optional: true, Readonly: false, Kind: MemberKind.Data, Key.Kind: KeyKind.Text } &&
                            !fresh.Keys.Contains(m.Key)) additions.Add((fresh, m));
            }
            if (scope.IsAsync && op is { Kind: OpKind.Return, Operands: [var returned] } &&
                returned.TypeOf.Shape?.Value is { } actualRecord &&
                scope.Result.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: "Promise", Arguments: [var expectedRecord] }])
                PlanPromiseRecord(actualRecord, expectedRecord, []);
            if (op.Kind == OpKind.Object && op.Result is { } literal && op.Parts.Any(p => p.Value is Caldril.Hil.Operand.Code))
                handlers[(scope, literal.Id)] = op;
            // spec: TS-PATTERN-008(2). A stored generic function
            // still returns arrays built by its original body.
            if (op is { Kind: OpKind.Store, Operands: [Caldril.Hil.Operand.Code code], Variable: { } local } &&
                local.Type.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Callable signature] &&
                code.Function.Result.Shape?.Value is { } produced)
            {
                ShareItems(produced, signature.Result);
                if (local.Kind == VariableKind.Const && (!local.IsCaptured || local.Owner.Kind == FunctionKind.Module) &&
                    !code.Function.IsGenerator)
                    namedCallbacks[local] = code.Function;
            }
            // spec: TS-ARRAY-015(1). A readonly alias of mixed records
            // must check each item, including ones pushed through the source.
            if (op is { Kind: OpKind.Store, Variable: { } alias, Operands: [var sourceList] } &&
                sourceList.TypeOf.Shape?.Value.Arms.ToArray() is [Sequence { Item: Union items }] &&
                items.Arms.OfType<View>().Skip(1).Any() &&
                alias.Type.Shape?.Value.Arms.ToArray() is [Sequence { Readonly: true } list] &&
                list.Item.Arms.OfType<View>().ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Open }])
                boxedItems.Add(list.Item);
            PlanInherited(op);
            if (op.Result is not { } result) continue;
            // spec: TS-OBJECT-011(3). The inferred type of o ?? {}
            // can be the empty literal even when o is any object.
            // Keep the selected receiver through the join and return.
            if (op.Kind == OpKind.If && result.Type.Shape?.Value.Arms.ToArray() is
                    [View { ClassName: null, Tail.Kind: TailKind.Exact, Ordered: [] } empty] &&
                op.Regions.Any(r => r.Body.LastOrDefault() is { Kind: OpKind.Give, Operands: [var arm] } &&
                    arm.TypeOf.Shape?.Value.Arms.Contains(Ty.Object) == true))
                emptyChoices.Add(empty);
            if (op.Kind == OpKind.View && result.Type.Shape?.Value.Arms.ToArray() is [Sequence viewList])
                PlanReadView(viewList);
            PlanMixedItems(op);
            PlanIndexedList(op);
            if (op.Kind == OpKind.View && op.Operands is [var input] && result.Type.May(Kinds.Array))
                PlanDestination(input.TypeOf, result.Type);
            // spec: VM-LAYOUT-011(5). A field reached through a
            // structural view can hold an array of more specific records.
            if (op.Kind == OpKind.Read && result.Type.May(Kinds.Array) &&
                result.Type.Shape?.Value is { } fieldType)
            {
                if (fieldType.Arms.OfType<Sequence>().Any(s => s.Item.Arms.Any(t => t is Sequence)))
                    PlanRowRead(scope, op);
                foreach (var sequence in fieldType.Arms.OfType<Sequence>())
                    PlanReadView(sequence);
            }
            if (op.Kind == OpKind.Read && result.Type.May(Kinds.Array | Kinds.Object) && op.Operands is [var source] &&
                source.TypeOf.Shape?.Value.Arms.ToArray() is [View { ClassName: { } name }] && byName.TryGetValue(name, out var owner) &&
                owner.Fields.Find(f => f.Name == op.Name) is { } field)
            {
                Share(field.Type, result.Type);
                ShareMap(field.Type, result.Type);
            }
            // spec: TS-CLASSVALUE-011(10). A constructor can escape
            // its generic factory. Dispatch still reads the original slots.
            if (op.Kind == OpKind.Read && result.Type.May(Kinds.Array) && op.Name is { } property &&
                op.Operands is [var constructor] && constructor.TypeOf.Shape?.Value.Arms.Contains(Ty.Function) == true)
                foreach (var member in staticArrays[property])
                    Share(member.Type, result.Type);
            if (op.Kind is not (OpKind.Call or OpKind.New)) continue;
            if (op.Target is Target.Library { Name: "Array.map" or "ReadonlyArray.map" }) PlanRows(scope, op);
            PlanCallbackPack(op);
            PlanPromiseRows(op, result.Type);
            if (op.Target is Target.Through or Target.OneOf) PlanHeldCall(op, result.Type);
            switch (op.Target)
            {
                case Target.One one:
                    Call(one.Function);
                    break;
                // A const alias still consumes the original function's
                // slots, even when it has its own call signature.
                case Target.Value value when boundCalls.FunctionOf(value.Held) is { } function:
                    Call(function);
                    break;
                case Target.OneOf constructed when op.Kind == OpKind.New &&
                    byName.TryGetValue(constructed.Method, out var type) &&
                    type.Functions.Find(f => f.Kind == FunctionKind.Constructor) is { } createdBy:
                    Call(createdBy);
                    break;
                case Target.OneOf choices:
                    foreach (var method in choices.Functions) Call(method);
                    break;
                case Target.Through through when open.Contains(through.Member):
                    Box(result.Type.Shape?.Value);
                    break;
                case Target.Library { Name: "Array.flatMap" or "Array.flat" or "ReadonlyArray.flatMap" or "ReadonlyArray.flat" }:
                    if (result.Type.Shape?.Value is not { } shape) break;
                    foreach (var array in shape.Arms.OfType<Sequence>())
                        foreach (var view in array.Item.Arms.OfType<View>())
                            if (view.Tail.Kind == TailKind.Exact && view.Ordered.All(m => m.Kind == MemberKind.Data && m.Key.Kind == KeyKind.Text))
                                itemViews.Add(view);
                    break;
            }

            void Call(Function target)
            {
                if (op.Kind == OpKind.New && target.Kind != FunctionKind.Constructor) return;
                if (target.IsAsync || target.IsGenerator ||
                    target.Result.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: "Promise" }])
                {
                    // spec: TS-ITERATION-006(15). A yielded or awaited
                    // array keeps the item slots chosen by its producer.
                    if (target.Result.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: var producer, Arguments: [var produced, ..] }] &&
                        result.Type.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Builtin { Name: var other, Arguments: [var received, ..] }] && producer == other)
                    {
                        ShareItems(produced, received);
                        if (producer == "Promise")
                        {
                            PlanPromiseRecord(produced, received, []);
                        }
                    }
                }
                else
                {
                    // spec: TS-ARRAY-018(1). A decoder factory
                    // returns a callback that still builds generic lists.
                    if (target.Result.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Callable producedCall] &&
                        result.Type.Shape?.Value.Arms.ToArray() is [Hil.HilShapes.Callable usedCall])
                        ShareItems(producedCall.Result, usedCall.Result);
                    Share(target.Result, result.Type);
                    ShareMap(target.Result, result.Type);
                    ShareTableLists(target.Result, result.Type);
                    // CMP-HIL-009(3). A readonly result still aliases the producer's
                    // list. Separately decoded record views can refer to the same
                    // items. Sharing has marked the producer by now: carry its boxed
                    // layout to the call, or the lowering has to start again.
                    if (op.Kind == OpKind.Call &&
                        result.Type.Shape?.Value.Arms.ToArray() is [Sequence { Readonly: true, Item: Reference used } recipient] &&
                        target.Result.Shape?.Value.Arms.ToArray() is [Sequence { Readonly: true, Item: Reference produced } producer] &&
                        used != produced && Boxed(producer) && !runtimeUnit.Project.IsRuntimeArray(recipient) &&
                        used.Unfold() is View && produced.Unfold() is View)
                        boxedItems.Add(used);
                    // spec: TS-GENERIC-005(9). A method can give
                    // back its input through the constraint's view.
                    if (result.Type.May(Kinds.Object) && result.Type.Shape?.Value.Arms.ToArray() is
                        [View { Tail.Kind: TailKind.Exact } record] &&
                        target.Result.Shape?.Value.Arms.ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Open }])
                        itemViews.Add(record);
                }
                if (target.Class != null && Open(target.Result)) Box(result.Type.Shape?.Value);
                for (var i = 0; i < op.Parts.Count && i < target.Parameters.Count; i++)
                {
                    if (target.Parameters[i].IsRest || op.Parts[i].Kind != PartKind.Item) break;
                    Share(target.Parameters[i].Type, op.Parts[i].Value.TypeOf);
                    ShareMap(target.Parameters[i].Type, op.Parts[i].Value.TypeOf);
                    var argument = op.Parts[i].Value;
                    PlanKeyInput(target.Parameters[i], argument);
                    PlanMappedInput(target.Parameters[i], argument);
                    PlanListInput(target.Parameters[i], argument);
                    PlanListReader(scope, op, target.Parameters[i], argument);
                    PlanCallback(target.Parameters[i], argument);
                    PlanIgnoredResult(scope, op, target.Parameters[i], argument);
                    if (argument is Caldril.Hil.Operand.Temp temp && handlers.TryGetValue((scope, temp.Id), out var handlersAtCall))
                        PlanMembers(target.Parameters[i], handlersAtCall);
                }
            }
        }
        // A key reader has no need of a dictionary, and is known only now.
        foreach (var (scope, op) in AllOps) PlanRowTables(scope, op);
        if (blankRows)
        {
            admitted.Clear();
            foreach (var (scope, op) in AllOps) PlanRowTables(scope, op);
        }
        PlanListCallbacks(handlers.Values);
        PlanGrownLists();
        StoredLists();
        BoundCallbacks();
        foreach (var (parameter, callback) in callbacks)
            PlanInput((forwarded.GetValueOrDefault(parameter) ?? parameter.Type).Shape?.Value, callback);
    }

    // spec: TS-ASYNC-009(5). The task retains the producer's object.
    // Each enclosing field must also accept a replacement supplied by
    // the caller through its specialized view.
    private bool PlanPromiseRecord(Ty produced, Ty received, HashSet<(View, View)> visiting)
    {
        if (Present(produced) is not [View { Tail.Kind: TailKind.Exact } original] ||
            Present(received) is not [View { Tail.Kind: TailKind.Exact } closed] ||
            closed.Ordered.Any(m => m.Kind != MemberKind.Data || m.Key.Kind != KeyKind.Text) ||
            !visiting.Add((original, closed))) return false;
        static Ty[] Present(Ty type) => [.. type.Arms.Where(t => t != Ty.Undefined && t != Ty.Null)];
        // A presence guard on T can leave an intersection with {}.
        bool project = original.Ordered.Any(m => m.Type == Ty.Unknown ||
            m.Type.Arms.Skip(1).Any() && closed.Ordered.Any(other =>
                other.Key == m.Key && other.Type.Arms.ToArray() is [Atom]));
        foreach (var field in original.Ordered)
        {
            if (!RecordField(field) || closed.Ordered.FirstOrDefault(m => m.Key == field.Key) is not { } other ||
                !PlanPromiseRecord(field.Type, other.Type, visiting)) continue;
            unionFields.Add((original, field.Key.Name));
            project = true;
        }
        visiting.Remove((original, closed));
        if (project)
        {
            itemViews.Add(original);
            itemViews.Add(closed);
        }
        return project;
    }

    // spec: TS-ARRAY-018(1). A generic body and its caller can both
    // keep the array. Choose the same storage before either sees it.
    private static bool Open(TypeRef type) => type.Shape?.Value.Arms.Any(t =>
        t == Ty.Unknown || t is Sequence s && s.Item == Ty.Unknown) == true;

    private void Share(TypeRef formal, TypeRef actual)
    {
        if (!actual.May(Kinds.Array) || actual.Shape?.Value is not { } type || !type.Arms.Any(t => t is Sequence)) return;
        if (formal.Shape?.Value is { } given) ShareItems(given, type);
    }

    private void ShareItems(Ty given, Ty type)
    {
        foreach (var array in given.Arms.OfType<Sequence>())
        {
            PlanReadView(array);
            // spec: TS-ASSIGN-024(44). A union of arrays may
            // reach a single readonly constraint through an object.
            if (array.Readonly && type.Arms.OfType<Sequence>().Skip(1).Any())
                boxedItems.Add(array.Item);
            // spec: TS-GENERIC-007(14). The records in a generic
            // result retain their identity and their open field slots.
            if (array.Item.Arms.ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Exact } record] &&
                record.Ordered.Any(m => m.Type == Ty.Unknown))
                foreach (var sequence in type.Arms.OfType<Sequence>())
                    if (sequence.Item.Arms.ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Exact } row] &&
                        row.Ordered.All(m => m.Kind == MemberKind.Data && m.Key.Kind == KeyKind.Text))
                        itemViews.Add(row);
            if (array.Item.Arms.ToArray() is [var constraint] && LengthConstraint(constraint))
            {
                boxedItems.Add(array.Item);
                Box(type);
            }
            else if (array.Item == Ty.Unknown && !array.Readonly) Box(type);
            else if (array.Item.Arms.ToArray() is [Sequence rowType] &&
                type.Arms.OfType<Sequence>().Any(s => s.Item.Arms.Any(IsEmpty)))
                boxedItems.Add(rowType.Item);
            else if (array.Item.Arms.ToArray() is [Sequence { Item: var nested }] && nested == Ty.Unknown)
                foreach (var outer in type.Arms.OfType<Sequence>()) Box(outer.Item);
        }
    }

    // spec: TS-ASSIGN-024(1). Widening an array preserves both the
    // array and its elements. A literal may acquire a final optional
    // property through the destination. Reserve it absent at creation.
    private readonly List<(View Source, Member Field)> additions = [];

    // spec: CMP-HIL-009(4)
    private void PlanDestination(TypeRef from, TypeRef to)
    {
        if (from.Shape?.Value.Arms.ToArray() is not [Sequence source] || !Boxed(source) ||
            to.Shape?.Value.Arms.ToArray() is not [Sequence destination] ||
            source.Item.Arms.ToArray() is not [View { Tail.Kind: TailKind.Exact, ClassName: null } literal] ||
            destination.Item.Arms.ToArray() is not [View { Tail.Kind: TailKind.Open, ClassName: null } target] ||
            literal.Ordered.Any(m => m.Optional || m.Kind != MemberKind.Data || m.Key.Kind != KeyKind.Text) ||
            target.Ordered.Where(m => !literal.Keys.Contains(m.Key)).ToArray() is not
                [{ Kind: MemberKind.Data, Key.Kind: KeyKind.Text, Optional: true, Readonly: false } field]) return;
        additions.Add((literal, field));
        boxedItems.Add(destination.Item);
    }

    private View WithDestination(View literal)
    {
        Member? extra = null;
        foreach (var (source, field) in additions)
        {
            if (!source.Ordered.SequenceEqual(literal.Ordered)) continue;
            // With two new keys their order would depend on the writes.
            if (extra != null && field.Key != extra.Key) return literal;
            extra = field;
        }
        return extra == null ? literal : new View([.. literal.Ordered, extra], literal.Tail);
    }

    // spec: TS-ASSIGN-011(9). A blank record can start with
    // one variant of a writable union. Its owner can replace it
    // with any other variant through the declared return type.
    private readonly HashSet<(View, string)> unionFields = [];

    private void PlanReadView(Sequence array)
    {
        if (!array.Readonly || array.Item.Arms.ToArray() is not [View { ClassName: null } view] ||
            view.Tail.Kind == TailKind.Dictionary) return;
        if (view.Tail.Kind == TailKind.Exact)
        {
            if (!view.Ordered.All(m => m.Kind == MemberKind.Data && m.Key.Kind == KeyKind.Text)) return;
            itemViews.Add(view);
        }
        // spec: VM-LAYOUT-011(5). A writable source and its readonly
        // alias must still agree on the slots of the original array.
        // Project the record or method constraint on each read.
        boxedItems.Add(array.Item);
    }

    // spec: TS-ASSIGN-024(1). A wider primitive union can hold
    // the very same array. Include every spelling of the union,
    // even when its use comes before the call that chose the slots.
    private bool Boxed(Sequence array)
    {
        if (runtimeUnit.Project.IsRuntimeArray(array)) return false;
        var item = array.Item;
        if (boxedItems.Contains(item)) return true;
        // spec: TS-ASYNC-005(24). A generic array of optional promises
        // and every specialization share the same slots. Check the task
        // on a present read and preserve both kinds of absence.
        if (item is Union && item.Arms.Any(t => t == Ty.Null || t == Ty.Undefined) &&
            item.Arms.Any(t => t is Hil.HilShapes.Builtin { Name: "Promise" })) return true;
        if (boxedItems.Count == 0 || item is not Union) return false;
        var members = item.Arms.ToArray();
        return members.All(t => t == Ty.Number || t == Ty.Boolean || t == Ty.String) &&
            members.Any(boxedItems.Contains);
    }

    private void Box(Ty? type)
    {
        if (type == null) return;
        foreach (var array in type.Arms.OfType<Sequence>()) boxedItems.Add(array.Item);
    }

    private sealed partial class FunctionLowering
    {
        // A call immediately after a property read can use the witness
        // directly. With intervening effects the earlier read must stand.
        private readonly Dictionary<int, IrExpression> methodCalls = [];

        private bool MethodRead(Op op)
        {
            if (op is not { Result: { } result, Name: { } name, Operands: [var receiver] } || !methods.Contains(result.Id) ||
                localValues.Contains(receiver) || receiver.TypeOf.Shape == null || TypeOf(receiver.TypeOf) is not { IsShape: true, IsNullable: false } type ||
                owner.views[type.Index].Member(name) is not { Kind: IrShapeMemberKind.Property, Declared.Kind: IrTypeKind.Function } ||
                result.Type.Shape?.Value.Arms.ToArray() is not [Hil.HilShapes.Callable signature]) return false;
            // spec: TS-PATTERN-025(8). A spread stores the function
            // in a data slot that can also hold absence. Read that
            // value before the arguments, even on an immediate call.
            if (receiver.TypeOf.Shape.Value.Arms.ToArray() is [View { Tail.Kind: TailKind.Exact } row] &&
                owner.ItemView(row)) return false;
            // spec: TS-FUNCTION-012(26). Read a fixed tuple field as
            // the stored function, including the check on an optional slot.
            if (signature.Rest && Hil.HilShapes.FixedTuple(signature.Parameters[^1]) != null) return false;
            var next = owner.StepsOf(function).SkipWhile(s => s != op).Skip(1).FirstOrDefault();
            if (next is not { Target: Target.Through, Operands: [var source] } || next.Name != name || next.Held != result || source != receiver ||
                !signature.Rest && next.Parts.Count != signature.Parameters.Length || next.Parts.Any(p => p.Kind != PartKind.Item)) return false;
            // spec: TS-FUNCTION-007(29). The implementation packs the
            // supplied positions once it knows the rest item type.
            if (signature.Rest)
            {
                methodCalls.Add(result.Id, owner.Project(Fit(Receiver(receiver), Any), owner.UnionCall(name, next.Parts.Count), here));
                return true;
            }
            var member = new Caldril.Shapes.Member(new Key(name), signature, Kind: MemberKind.Method);
            var view = owner.Interface(new View([member]));
            methodCalls.Add(result.Id, owner.Project(Fit(Receiver(receiver), Any), view, here));
            return true;
        }
    }
}
