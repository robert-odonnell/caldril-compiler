using System.Collections.Immutable;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.Rmod;
using Caldril.Shapes;
using Op = Caldril.Hil.Op;
using Variable = Caldril.Hil.Variable;
using Caldril.TypeScript.Frontend.Hil;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    private readonly Dictionary<Ty, IrType> storage = [];
    private readonly HashSet<Ty> opening = [];
    private readonly List<IrFunctionType> signatures = [];
    private static readonly IrType Any = IrType.Object.OrNull();

    private IrType TypeOf(TypeRef type) => TypeOf(type.Shape?.Value ?? throw new NotYetException("a type without its shape"));

    // spec: CMP-HIL-008(2)
    private IrType TypeOf(Ty type)
    {
        if (storage.TryGetValue(type, out var known)) return known;
        // A guarded member may refer back to a view whose slots are
        // still being filled. A growing application has no such identity.
        if (opening.Contains(type))
        {
            var uses = type.Arms.Where(t => t != Ty.Null && t != Ty.Undefined && t != Ty.Never).ToArray();
            // A class layout reserves its identity before visiting fields.
            // Recursive fields (including arrays of the class) refer to that
            // identity, just as recursive structural members refer to a view.
            if (uses is [View nominal] && (nominal.ClassName ?? (nominal.Lineage is [var first, ..] ? first : null)) is { } name &&
                byName.TryGetValue(name, out var code) && indices.TryGetValue(code, out var index))
                return type.Arms.Any(t => t == Ty.Null || t == Ty.Undefined) ? IrType.Of(index).OrNull() : IrType.Of(index);
            if (uses is [View view] && viewIds.TryGetValue(view, out var id))
                return type.Arms.Any(t => t == Ty.Null || t == Ty.Undefined) ? IrType.ShapeOf(id).OrNull() : IrType.ShapeOf(id);
            // spec: TS-ASSIGN-027(3). Two instantiations of an
            // interface can have the same generic method. Its result
            // already has a view number while we fill the second one.
            if (uses is [HilShapes.Callable { Rest: false } method] &&
                method.Result.Arms.ToArray() is [View output] && viewIds.TryGetValue(output, out var target) &&
                method.Parameters.All(p => !opening.Contains(p)))
            {
                var signature = Signature([.. method.Parameters.Select(TypeOf)], IrType.ShapeOf(target));
                return type.Arms.Any(t => t == Ty.Null || t == Ty.Undefined) ? signature.OrNull() : signature;
            }
            // A recursive union has no single layout. Its discriminant
            // selects the view only after a checked member read.
            if (uses.Length > 1 && uses.OfType<View>().Any(viewIds.ContainsKey))
                return type.Arms.Any(t => t == Ty.Null || t == Ty.Undefined) ? Any : IrType.Object;
            throw new NotYetException("an unguarded recursive type");
        }
        if (opening.Count > 64) throw new TypeExpansionException("Type nesting exceeds the storage depth limit.", null, null, nesting: true);
        opening.Add(type);
        try
        {
            var arms = type.Arms.ToArray();
            var present = arms.Where(t => t != Ty.Null && t != Ty.Undefined && t != Ty.Never).ToArray();
            // The empty type literal and NonNullable<T> accept every present
            // value. They need no dedicated layout for each primitive.
            if (present.Contains(Ty.Object) && present.Contains(Ty.String) && present.Contains(Ty.Number) &&
                present.Contains(Ty.Boolean) && present.Contains(Ty.BigInt) && present.Contains(Ty.Symbol))
                return storage[type] = present.Length == arms.Length ? IrType.Object : Any;
            // spec: TS-ASSIGN-007(16). A nullable union with both
            // numbers and strings already needs a boxed slot. Following
            // its array and dictionary arms would reopen JsonValue.
            if (present.Length != arms.Length && present.Contains(Ty.Number) && present.Contains(Ty.String))
                return storage[type] = Any;
            // spec: TS-JSON-001(15). A primitive and a function,
            // list or class share only a boxed slot. Choosing that
            // slot does not require opening the recursive member.
            if (present.Any(t => t == Ty.String || t == Ty.Number || t == Ty.Boolean || t == Ty.Unknown) &&
                present.Any(t => t is Sequence or HilShapes.Callable or View or
                    HilShapes.Builtin { Name: "Map" or "ReadonlyMap" or "Set" or "ReadonlySet" }))
                return storage[type] = present.Length == arms.Length && !present.Contains(Ty.Unknown) ? IrType.Object : Any;
            // spec: TS-PATTERN-005(3). A resolver accepts both a
            // value and a thenable. Opening each generic then method
            // recursively would never reach the shared object slot.
            if (present.Length > 1 && present.All(t => t is View { ClassName: null, Tail.Kind: TailKind.Open }) &&
                present.OfType<View>().Any(v => v.Ordered.Any(m => m.Key.Name == "then" && m.Type.Arms.Any(t => t is HilShapes.Callable))))
                return storage[type] = present.Length == arms.Length ? IrType.Object : Any;
            var kinds = present.Select(Storage).Distinct().ToArray();
            // `text.match(pattern) ?? []` is a match or an array of texts, and both are one.
            if (kinds.Length > 1 && kinds.Any(k => IsRegex(k, true)) && present.All(t => t is HilShapes.Builtin || IsEmpty(t) || TypeOf(t) == IrType.ArrayOf(IrType.String)))
                kinds = [RegexClass(true)];
            var result = kinds.Length == 1 ? kinds[0] : IrType.Object;
            if (present.Length != arms.Length || kinds.Any(k => k.IsNullable)) result = result.IsReference ? result.OrNull() : Any;
            return storage[type] = result;
        }
        finally { opening.Remove(type); }
    }

    // spec: TS-VALUE-002(26). Presence is checked on the original
    // object. Imported errors cannot acquire local interface entries.
    private static bool CauseOnly(View view) =>
        view is { ClassName: null, Tail.Kind: TailKind.Open, Ordered:
            [{ Key.Name: "cause", Kind: MemberKind.Data, Readonly: true, Optional: true, Type: var item }] } &&
        item.Arms.Contains(Ty.Unknown);

    // spec: TS-VALUE-002(26). The error can belong to the runtime
    // module. Keep the original object and choose the reader at use.
    private static bool ErrorTextView(View view) =>
        view is { ClassName: null, Tail.Kind: TailKind.Open, Ordered.Length: 2 } &&
        view.Ordered.All(m => m is { Key.Kind: KeyKind.Text, Key.Name: "name" or "message",
            Kind: MemberKind.Data, Readonly: true, Optional: false } && m.Type == Ty.String);

    // spec: CMP-HIL-008(1)
    private IrType Storage(Ty arm) => arm switch
    {
        Atom { Tag: Kind.Number } => IrType.Number,
        HilShapes.Predicate { Assertion: true } => Any,
        HilShapes.Predicate or Atom { Tag: Kind.Boolean } => IrType.Boolean,
        Atom { Tag: Kind.String } => IrType.String,
        Atom { Tag: Kind.Unknown } => Any,
        Atom { Tag: Kind.Object } => IrType.Object,
        Atom { Tag: Kind.Function } => IrType.Object,
        View { ClassName: { } name } when byName.TryGetValue(name, out var c) => IrType.Of(ClassIndex(c)),
        HilShapes.Handle handle when project != null => project.Handle(handle),
        // spec: TS-BYTES-006(8). This structural type also
        // admits a record. Select the reader at the member access.
        HilShapes.Builtin { Name: "ArrayBufferView" } => IrType.Object,
        HilShapes.Builtin { Name: "ReadonlyMap" } map when map.Map != null => IrType.Object,
        HilShapes.Builtin builtin => Builtin(builtin),
        // spec: TS-ASSIGN-006(1). Narrowing an optional member
        // of an instance leaves it in its original class layout.
        View { Lineage: [var declared, ..] } when byName.TryGetValue(declared, out var guarded) => IrType.Of(ClassIndex(guarded)),
        View { Tail.Kind: TailKind.Dictionary } dictionary => DictionaryType(dictionary),
        View { Lineage.Length: > 0 } => throw new NotYetException("an instance of a library class"),
        View view when emptyChoices.Contains(view) || view.Ordered.IsEmpty && rowTables.ContainsKey(view) || errorRecords.Contains(view) || LengthConstraint(view) || IterableWithLength(view) || CauseOnly(view) || ErrorTextView(view) => IrType.Object,
        // spec: TS-SYNTAX-018(80). A symbol-only literal still
        // needs its keys. No text slot represents its dispose method.
        View view when ItemView(view) && view.Ordered.Any(m => m.Key.Kind != KeyKind.Symbol) => Interface(view),
        View { Tail.Kind: TailKind.Exact } literal => Literal(WithDestination(literal)),
        // spec: TS-ASSIGN-025(10). Symbol accesses use the evaluated key, never a text slot.
        View view when view.Ordered.All(m => m.Key.Kind == KeyKind.Symbol) => IrType.Object,
        View view => Interface(view),
        HilShapes.Callable { Rest: true } call when HilShapes.FixedTuple(call.Parameters[^1]) is { } tail =>
            Signature([.. call.Parameters[..^1].Select(TypeOf), .. tail.Select(TypeOf)], CallResult(call.Result)),
        // spec: TS-ITERATION-001(27). A rest parameter of type
        // [] | [T] holds the zero or one arguments actually supplied.
        HilShapes.Callable { Rest: true } call when call.Parameters[^1].Arms.ToArray() is [Sequence, Sequence, ..] lists &&
            lists.All(t => t is Sequence) =>
            Signature([.. call.Parameters[..^1].Select(CallInput), IrType.ArrayOf(Any)], CallResult(call.Result), true),
        HilShapes.Callable call => Signature([.. call.Parameters.Select(CallInput)], CallResult(call.Result), call.Rest),
        Sequence array => IrType.ArrayOf(ArraySlot(array)),
        Atom { Tag: Kind.Symbol } => SymbolType(),
        Atom { Tag: Kind.BigInt } => IrType.BigInt,
        _ => throw new NotYetException("a type without storage"),
    };

    // spec: TS-PATTERN-005(2). A mixed tuple, a map entry and
    // an erased list can be the same array. Keep their common slots
    // and check presence and type on each typed read.
    // spec: CMP-HIL-009(3)
    private IrType ArraySlot(Sequence array)
    {
        var item = array.Item;
        if (Boxed(array)) return Any;
        var type = TypeOf(item);
        return type == IrType.Object && item.Arms.Skip(1).Any() ? Any : ContainerItem(type);
    }

    // The type of `[]` where nothing says what it is for: an array that has no items can stand for one of any.
    private static bool IsEmpty(Ty type) => type is Sequence { Item: var item } && item == Ty.Never;

    // A default sees undefined on entry. The variable has its declared type once the prologue has run.
    private static bool Defaults(Variable p) => p.Owner.Body.Take(p.Owner.ParameterSteps).Any(s => s.Kind == OpKind.Store && s.Variable == p);

    // spec: TS-FUNCTION-009(13). A pattern tests its incoming argument,
    // then binds the chosen value without storing it back in the argument.
    private static bool DefaultInput(Variable p) => p.Owner.Body.Take(p.Owner.ParameterSteps)
        .Any(s => s.Kind == OpKind.Missing && s.Operands is [Caldril.Hil.Operand.Named n] && n.Variable == p);

    private IrType Parameter(Variable p)
    {
        if (keyInputs.Contains(p)) return IrType.Object;
        if (checkedInputs.Contains(p)) return Any;
        if (forwarded.TryGetValue(p, out var listener)) return TypeOf(listener);
        if (callbackPacks.Contains(p)) return IrType.ArrayOf(Any);
        var type = TypeOf(p.Type);
        if (!Defaults(p) && !DefaultInput(p)) return type;
        return type.IsReference ? type.OrNull() : Any;
    }

    // spec: VM-EXEC-017(6), VM-VER-017(6). A callback can return
    // a more specific promise. Pass the task itself through the call.
    // Fit checks its tag and obtains the requested view at the use.
    private IrType CallResult(Ty type)
    {
        var result = Result(type);
        // spec: TS-FUNCTION-012(16). Absence has no witness. Keep
        // it at the call boundary and project only a present receiver.
        if (result.IsShape && result.IsNullable || callbackSlots?.Results.Contains(type) == true) return Any;
        if (result.Kind != IrTypeKind.Task) return result;
        return result.IsNullable ? Any : IrType.Object;
    }

    private IrType Result(Ty type) => type == Ty.Undefined ? IrType.Void : TypeOf(type);
    private IrType Result(Function function) => resultsOf.TryGetValue(function, out var planned) ? planned :
        function.Kind == FunctionKind.Module ? IrType.Void :
        callbackResults.TryGetValue(function, out var supplied) ? TypeOf(supplied) :
        emptyRows.TryGetValue(function, out var rows) ? TypeOf(rows).ElementType() :
        undefinedResults.Contains(function) ? Any :
        Result(function.Result.Shape?.Value ?? throw new NotYetException("a result without its shape"));

    // An array parameter and a rest parameter have different callers.
    private readonly HashSet<int> rest = [];
    // spec: VM-EXEC-017(4). A call through a signature without a rest
    // parameter leaves the list out, and the function takes an empty one.
    private IrType Signature(ImmutableArray<IrType> parameters, IrType result, bool hasRest = false)
    {
        if (hasRest && parameters is [.., { IsArray: true } pack]) parameters = parameters.SetItem(parameters.Length - 1, pack.OrNull());
        for (var at = 0; at < signatures.Count; at++)
            if (rest.Contains(at) == hasRest && signatures[at].Result == result && signatures[at].Parameters.SequenceEqual(parameters))
                return IrType.FunctionOf(at);
        if (hasRest) rest.Add(signatures.Count);
        signatures.Add(new(parameters, result));
        return IrType.FunctionOf(signatures.Count - 1);
    }

    private sealed partial class FunctionLowering
    {
        private Place here;
        private IrType TypeOf(TypeRef type) => owner.TypeOf(type);

        // spec: TS-OBJECT-011(3). An empty literal needs a new object.
        // The mutable local inferred from it can later hold any present value.
        private bool EmptyLocal(Variable binding) =>
            binding is { Kind: VariableKind.Let, Changes: true, IsCaptured: false } &&
            !IsKept(binding) && !owner.forward.Contains(binding) &&
            binding.Type.Shape?.Value.Arms.ToArray() is
                [View { ClassName: null, Tail.Kind: TailKind.Exact, Ordered: [] }];

        private IrType BindingStorage(Variable binding) =>
            // spec: CMP-HIL-013(2). Captures write the environment cell in its own representation.
            binding.Owner != function && Shared(binding) ? owner.classes[owner.Captured(binding).Index].Fields[0].Type :
            EmptyLocal(binding) ? IrType.Object : owner.CallbackStorage(binding);

        // A read whose user handles undefined must keep that possibility until the use.
        // spec: CMP-HIL-008(3)
        private IrType StorageOf(Op op)
        {
            if (branchSlots.TryGetValue(op.Result!.Id, out var slots)) return slots;
            if (owner.defaultLayouts.TryGetValue(op, out var partial)) return owner.Literal(partial);
            if (owner.changedItems.TryGetValue(op, out var items)) return owner.TypeOf(items);
            var type = TypeOf(op.Result.Type);
            if (op.Kind is OpKind.Object or OpKind.Array && NestedSlots(op, type) is { } nested) return nested;
            // spec: TS-PATTERN-019(19). A nested optional tuple
            // must reach the presence test even when the inner list
            // uses narrower slots. Only index it on the present arm.
            if (op.Kind == OpKind.ReadAt && type is { IsArray: true, IsNullable: true } &&
                TestedBeforeUse(op.Result) &&
                owner.StepsOf(function).Where(s => s.Uses.Contains(op.Result)).All(s =>
                    s.Kind == OpKind.Absent || s is { Kind: OpKind.ReadAt, Operands: [var tuple, _] } && tuple == op.Result))
            {
                deferred[op.Result.Id] = IrType.ArrayOf(Any);
                return Any;
            }
            if (op.Kind == OpKind.Object)
            {
                // spec: TS-PATTERN-002(16). Context can reach an
                // empty list through a field in the enclosing row.
                if (op.Parts.Any(p => p.Value.TypeOf.Shape?.Value.Arms.ToArray() is
                    [Sequence { Item: var item }] && item == Ty.Never) &&
                    owner.StepsOf(function).Where(s => s.Uses.Contains(op.Result)).ToArray() is
                        [{ Kind: OpKind.Array, Result: { } rows }] &&
                    rows.Type.Shape?.Value.Arms.ToArray() is [Sequence context] &&
                    context.Item.Arms.ToArray() is [View { ClassName: null, Tail.Kind: TailKind.Exact } row] &&
                    !owner.ItemView(row) && row.Ordered.All(m => m.Kind == MemberKind.Data) &&
                    row.Ordered.Select(m => m.Key.Name).SequenceEqual(op.Parts.Select(p => p.Name)))
                    return owner.Literal(owner.WithDestination(row));
                return DictionaryDestination(op, type);
            }
            // spec: CMP-HIL-015(1). A generic record can supply
            // dictionary keys directly, without changing its storage.
            if (op.Kind == OpKind.Call && owner.TableOf(type.NonNull()) is { IsMap: true } &&
                owner.StepsOf(function).Where(s => s.Uses.Contains(op.Result)).ToArray() is
                    [{ Target: Target.Library { Name: "Object.keys" or "Object.entries" or "Object.values" },
                       Parts: [{ Kind: PartKind.Item, Value: var source }] }] && source == op.Result)
                return type.IsNullable ? Any : IrType.Object;
            // spec: TS-JSON-001(30). The in operator proves a key,
            // not a record layout. The holder can be a dictionary.
            if (op.Kind is OpKind.Narrow or OpKind.Load or OpKind.Read or OpKind.ReadAt && type.IsShape && op.Result.Type.Shape?.Value.Arms.ToArray() is
                [View { ClassName: null, Tail.Kind: TailKind.Open } proof] &&
                proof.Ordered.All(m => m.Kind == MemberKind.Data && m.Type == Ty.Unknown))
                return IrType.Object;
            // spec: TS-JSON-001(30). A new list can hold the
            // dictionary itself when the only proof is an in test.
            if (op.Kind == OpKind.Array && type.IsArray && type.ElementType().IsShape &&
                op.Parts.Any(p => p.Value.TypeOf.Shape?.Value.Arms.ToArray() is
                    [View { ClassName: null, Tail.Kind: TailKind.Open } entry] &&
                    entry.Ordered.All(m => m.Kind == MemberKind.Data && m.Type == Ty.Unknown)) &&
                owner.StepsOf(function).Where(s => s.Uses.Contains(op.Result)).All(s =>
                    s.Target is Target.Library { Name: "Console.log" or "JSON.stringify" }))
                return IrType.ArrayOf(Any);
            // spec: TS-ARRAY-018(1). A fresh tuple can be returned
            // through a generic result whose slots are erased.
            if (op.Kind == OpKind.Array && owner.callbackResults.ContainsKey(function) && Returned.IsArray &&
                owner.StepsOf(function).Where(s => s.Uses.Contains(op.Result)).ToArray() is [{ Kind: OpKind.Return }])
                return Returned;
            // spec: TS-PATTERN-005(2). Only the branch owns this literal.
            if (op.Kind == OpKind.Array && given.TryPeek(out var join) &&
                join?.Type is { IsArray: true, IsNullable: false } joined && type != joined &&
                owner.StepsOf(function).Where(s => s.Uses.Contains(op.Result)).ToArray() is
                    [{ Kind: OpKind.Give }] or [{ Kind: OpKind.WriteAt }, { Kind: OpKind.Give }])
                return joined;
            if (op is { Kind: OpKind.Load, Variable: { } binding } && EmptyLocal(binding) &&
                type == TypeOf(binding.Type)) return IrType.Object;
            // spec: TS-ITERATION-006(22). Array.from owns the new
            // slots. A later push may add an absent entry.
            if (op.Target is Target.Library { Name: "Array.from" } && op.Parts.Count == 1 && type.IsArray &&
                owner.StepsOf(function).Where(s => s.Uses.Contains(op.Result)).ToArray() is
                    [{ Kind: OpKind.Store, Variable: { } list }] &&
                TypeOf(list.Type) is { IsArray: true, IsNullable: false } targetList &&
                targetList.ElementType().IsNullable && targetList.ElementType().NonNull() == type.ElementType())
                return targetList;
            if (op.Kind == OpKind.New && op.Target is Target.Library { Name: "Map" or "Set" })
                return TableDestination(op, type);
            // spec: CMP-HIL-009(3). The outer array of entries is fresh.
            // Each new pair can be injected directly into its final slot.
            if (type.IsArray && op.Target is Target.Library { Name: "Array.map" or "ReadonlyArray.map" or "Object.entries" } &&
                MapDestination(op, type) is { } mapped) return mapped;
            // spec: TS-ASYNC-005(24). The common type inferred for
            // a literal can discard the return of one handler. Check
            // each closure against the single destination instead.
            if (op.Kind == OpKind.Array && type.IsArray && type.ElementType().Kind == IrTypeKind.Function &&
                op.Parts.All(part => part.Kind == PartKind.Item) &&
                owner.StepsOf(function).Where(step => step.Uses.Contains(op.Result)).ToArray() is
                    [{ Kind: OpKind.Store, Variable: { } variable }] && TypeOf(variable.Type) is { IsArray: true, IsNullable: false } target &&
                target.ElementType().Kind == IrTypeKind.Function)
                return target;
            // spec: VM-VER-017(3). A fresh array passed only to a
            // generic function can store its callbacks at that signature.
            if (op.Kind == OpKind.Array && type.IsArray && type.ElementType().Kind == IrTypeKind.Function &&
                op.Parts.All(part => part.Kind == PartKind.Item) &&
                owner.StepsOf(function).Where(step => step.Uses.Contains(op.Result)).ToArray() is
                    [{ Target: Target.One { Function: var callee } } use] &&
                use.Parts.All(p => p.Kind == PartKind.Item) && use.Uses.Count(v => v == op.Result) == 1)
                for (var i = 0; i < use.Parts.Count && i < callee.Parameters.Count; ++i)
                    if (use.Parts[i].Value == op.Result && !callee.Parameters[i].IsRest &&
                        owner.Parameter(callee.Parameters[i]) is { IsArray: true, IsNullable: false } rules &&
                        rules.ElementType().Kind == IrTypeKind.Function)
                        return rules;
            // A binding pattern has the type after its default. Its incoming item
            // must survive until the separate test for undefined.
            var optional = op.Detail == "or absent" || op.Kind is OpKind.Read or OpKind.ReadAt &&
                owner.StepsOf(function).Any(s => s.Kind is OpKind.Missing or OpKind.Absent && s.Operands[0] == op.Result);
            // spec: TS-PATTERN-002(18). For an assignment pattern
            // the branch result, not the default literal, sets the layout.
            if (optional && type.Kind == IrTypeKind.Class && owner.classes[type.Index].IsLiteral &&
                owner.StepsOf(function).Where(s => s.Uses.Contains(op.Result)).ToArray() is
                    [{ Kind: OpKind.Missing }, { Kind: OpKind.Give }])
                return Any;
            return !optional ? type : type.IsReference ? type.OrNull() : Any;
        }

        private IrExpression Receiver(Caldril.Hil.Operand source)
        {
            var value = Value(source);
            return Fit(value, value.Type.NonNull());
        }

        // spec: CMP-HIL-010(1)
        // spec: CMP-HIL-020(2)
        private IrExpression Fit(IrExpression value, IrType place, bool readsOnly = false)
        {
            var from = value.Type;
            if (owner.NativeWidens(from, place)) return Fit(Fit(value, Any), place);
            if (from == place) return value;
            if (from.Kind == IrTypeKind.Object && place.IsTypeParameter)
                throw new NotYetException("a type parameter without its declaring template");
            // spec: CMP-HIL-005(3), CMP-HIL-020(2). A generic
            // read may target a primitive or callable slot. Check the
            // actual value, including the full callable signature.
            if (from.IsTypeParameter && place.Kind is IrTypeKind.Number or IrTypeKind.String or IrTypeKind.Boolean or IrTypeKind.Function)
                return Fit(new IrExpression.Inject(value, Any), place);
            // spec: CMP-HIL-005(3), CMP-HIL-005(5). A checked projection uses the linked
            // type argument, including its representation and absence rule.
            if (place.IsTypeParameter && (from.IsShape || from.Kind is IrTypeKind.Number or IrTypeKind.String or IrTypeKind.Boolean))
                return Fit(Fit(value, Any), place);
            if (from.IsTypeParameter && (place.IsShape || place.IsArray && readsOnly))
                return Fit(new IrExpression.Inject(value, Any), place, readsOnly);
            if (from.Kind == IrTypeKind.Constructed && place.Kind == IrTypeKind.Object)
            {
                if (owner.nativeImports.Count != 0) owner.widenedNativeTables.Add(from.NonNull());
            }
            if (value is IrExpression.ArrayLiteral { Elements.IsEmpty: true } && place.IsArray)
            {
                var empty = ArrayOf(place.ElementType());
                return place.IsNullable ? new IrExpression.Inject(empty, place) : empty;
            }
            // spec: TS-ASYNC-011(4). A callback can erase the task
            // itself. Its result needs the same projection as a task
            // with an erased value slot when it settles.
            if (from.Kind == IrTypeKind.Object && place.Kind == IrTypeKind.Task && place.TaskResult() is { IsShape: true } record)
                owner.RequireProjection(record, here);
            // Narrowing a boxed task asks the VM for the view sharing its fiber and identity.
            if (from.Kind == IrTypeKind.Task && place.Kind == IrTypeKind.Task && from.NonNull() != place.NonNull())
            {
                var item = place.TaskResult();
                // spec: TS-ASYNC-014(2), CMP-HIL-009(3). A task view shares
                // the settled handle. Plan compatible slots before allocation.
                var payload = from.TaskResult();
                if (payload.IsArray && item.IsArray || owner.TableOf(payload) != null && owner.TableOf(item) != null)
                {
                    owner.ShareSlots(payload, item);
                    owner.sharedOutcome = true;
                }
                if (item.IsShape)
                {
                    var given = from.TaskResult();
                    // spec: TS-ASYNC-011(4). An erased promise can
                    // settle with any matching receiver. The task view
                    // checks the witness when the value becomes available.
                    if (given.Kind == IrTypeKind.Object || given.IsShape) owner.RequireProjection(item, here);
                    else if (given.Kind == IrTypeKind.Class) owner.Converts(given, item, here);
                    else throw new NotYetException("a promise of an open structural view");
                }
                return Fit(Fit(value, Any), place);
            }
            // spec: TS-FUNCTION-009(26). A missing callback selects
            // its default without converting a function value.
            if (value is IrExpression.Null && place.IsNullable) return AbsentAs(value, place);
            // spec: TS-FUNCTION-009(26). A fixed array parameter
            // has the same storage as a rest pack. Check the entry
            // published by the closure before checking its signature.
            if (from.Kind == IrTypeKind.Object && place.Kind == IrTypeKind.Function && owner.rest.Contains(place.Index))
            {
                var saved = Local("listener", from);
                var listener = Get(saved);
                var packed = new IrExpression.HasType(listener, owner.RestEntry(place.Index));
                var read = Cond(packed, new IrExpression.Narrow(listener, place),
                    new IrExpression.Trap(place, TrapCode.TypeMismatch, $"{here}: expected a rest function"));
                return new IrExpression.Let(saved, value, from.IsNullable && place.IsNullable
                    ? Cond(new IrExpression.IsNull(listener), new IrExpression.AbsentAs(listener, place), read)
                    : read);
            }
            // spec: VM-LAYOUT-011(5). Preserve both kinds of absence.
            // Only the present arm needs a checked read view.
            if (readsOnly && place.IsArray && place.IsNullable && (from.IsArray || from.Kind == IrTypeKind.Object))
            {
                if (!from.IsNullable) return Fit(Fit(value, place.NonNull(), true), place);
                var held = Local("optionalArray", from);
                var view = Fit(new IrExpression.Narrow(Get(held), from.NonNull()), place.NonNull(), true);
                return new IrExpression.Let(held, value, Cond(new IrExpression.IsNull(Get(held)),
                    new IrExpression.AbsentAs(Get(held), place), Fit(view, place)));
            }
            if (readsOnly && from.Kind == IrTypeKind.Object && place.IsArray && !place.IsNullable &&
                place.ElementType().Kind is IrTypeKind.Object or IrTypeKind.Class)
            {
                var array = Local("array", Any);
                return new IrExpression.Let(array, Fit(value, Any), Cond(Intrinsic(IntrinsicId.IsArray, IrType.Boolean, Get(array)),
                    new IrExpression.ArrayView(Get(array), place),
                    new IrExpression.Trap(place, TrapCode.TypeMismatch, $"{here}: expected an array")));
            }
            if (readsOnly && from.IsArray && place.IsArray && !from.IsNullable && !place.IsNullable &&
                (!from.ElementType().IsNullable || place.ElementType().IsNullable) &&
                (place.ElementType().Kind == IrTypeKind.Object ||
                 from.ElementType().Kind == IrTypeKind.Class && place.ElementType().Kind == IrTypeKind.Class &&
                 owner.Derives(from.ElementType().Index, place.ElementType().Index)))
                return new IrExpression.ArrayView(value, place);
            if (CallableAs(from, place, publish: true))
                return new IrExpression.Inject(value, place);
            if (owner.IsRegex(from.NonNull(), true) && place.NonNull() == IrType.ArrayOf(IrType.String))
            {
                if (!from.IsNullable) return Fit(Texts(value), place);
                var match = Local("match", from);
                return new IrExpression.Let(match, value, Cond(new IrExpression.IsNull(Get(match)),
                    place.IsNullable ? new IrExpression.AbsentAs(Get(match), place) : new IrExpression.Trap(place, TrapCode.TypeMismatch, $"{here}: expected {place.Kind}"),
                    Fit(Texts(new IrExpression.Narrow(Get(match), from.NonNull())), place)));
            }
            if (place.IsShape && from.Kind is IrTypeKind.Class or IrTypeKind.Shape && (!from.IsNullable || place.IsNullable))
            {
                // spec: CMP-HIL-011(2). A date supplies intrinsic
                // methods. A byte-storage role permits no interfaces.
                if (owner.ByteKind(from) != null)
                    throw new NotYetException("a structural view of byte storage");
                if (from.IsShape || from.NonNull() != owner.date && !owner.HasMembers(from.Index, owner.views[place.Index]))
                    return owner.Project(Fit(value, Any), place, here);
                owner.Converts(from, place, here);
                return new IrExpression.ToShape(value, place);
            }
            if ((!from.IsNullable || place.IsNullable) && (place.Kind == IrTypeKind.Object || from.NonNull() == place.NonNull() ||
                from.Kind == IrTypeKind.Class && place.Kind == IrTypeKind.Class && owner.Derives(from.Index, place.Index)))
                return new IrExpression.Inject(value, place);
            // spec: TS-OBJECT-016(1). After instanceof, check the
            // original receiver against the requested class.
            if (from.IsShape && place.Kind == IrTypeKind.Class)
                return Fit(Fit(value, Any), place);
            if (from.Kind == IrTypeKind.Class && place.Kind == IrTypeKind.Class && !owner.Derives(place.Index, from.Index))
                throw new NotYetException("an unrelated class as a literal");
            if (from.Kind == IrTypeKind.Object || from.NonNull() == place.NonNull() || from.Kind == IrTypeKind.Class && place.Kind == IrTypeKind.Class)
            {
                if (place.IsShape) return owner.Project(value, place, here);
                var held = Local("checked", from);
                var test = place.Kind == IrTypeKind.Object || from.NonNull() == place.NonNull()
                    ? Not(new IrExpression.IsNull(Get(held))) : new IrExpression.HasType(Get(held), place);
                return new IrExpression.Let(held, value, Cond(test, new IrExpression.Narrow(Get(held), place),
                    new IrExpression.Trap(place, TrapCode.TypeMismatch, $"{here}: expected {place.Kind}")));
            }
            // The object behind the view was made as a dictionary.
            if (owner.rowTables.Count != 0 && (from.IsShape && owner.TableOf(place.NonNull()) is { IsMap: true } ||
                place.IsShape && owner.TableOf(from.NonNull()) is { IsMap: true }))
                return Fit(Fit(value, Any), place);
            if (from.IsNullable && !place.IsNullable) return Fit(Fit(value, from.NonNull()), place);
            // spec: TS-VALUE-009(1). An erased base can have a
            // narrower override for one instantiation. The view may
            // be built for another. Check that call when it occurs.
            if (from.Kind is IrTypeKind.Boolean or IrTypeKind.String or IrTypeKind.Number &&
                place.Kind is IrTypeKind.Boolean or IrTypeKind.String or IrTypeKind.Number &&
                from.Kind != place.Kind)
                return Fit(Fit(value, Any), place);

            owner.ShareSlots(from, place);
            throw new NotYetException((from.Kind, place.Kind) switch
            {
                (IrTypeKind.Array, IrTypeKind.Array) => "arrays with different item storage",
                (IrTypeKind.Function, IrTypeKind.Function) => "a function signature needing an adapter",
                _ => $"a conversion from {from.Kind} to {place.Kind}",
            });
        }
    }
}
