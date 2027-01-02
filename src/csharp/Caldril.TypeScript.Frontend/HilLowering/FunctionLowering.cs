using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Caldril.Backend.Ir;
using Caldril.Bytecode;
using Caldril.Hil;
using Caldril.Rmod;
using Caldril.TypeScript.Frontend.Hil;
using Caldril.TypeScript.Runtime;
using static Caldril.Backend.Ir.IrCode;

namespace Caldril.TypeScript.Frontend.HilLowering;

public sealed partial class ProgramLowering
{
    // One function of the HIL. Each result of a step is a local, and so is each variable that no other function uses; the back end finds
    // out which of them can share a register.
    private sealed partial class FunctionLowering(ProgramLowering owner, Function function, Class? through = null, bool optionalResult = false)
    {
        private readonly List<IrLocal> locals = [];
        private readonly Dictionary<Variable, IrLocal> variables = [];
        private readonly Dictionary<int, IrExpression> results = [];
        // What a region that is worth something gives it to.
        private readonly Stack<IrLocal?> given = new();
        private readonly HashSet<IrLocal> loopTests = [];
        private readonly Dictionary<string, (int Leave, int Next)> labels = [];
        private List<IrStatement> body = [];
        private Class? StaticReceiver => through ?? function.Class;
        private int nextLabel;

        // A method fixed by its declaration can be taken at the call. Its receiver is already a value.
        private readonly HashSet<int> methods = [.. owner.StepsOf(function)
            .Where(op => op.Target is Target.OneOf or Target.Library or Target.Through or Target.Package)
            .Select(op => op.Held).OfType<Operand.Temp>().Select(t => t.Id)];

        internal IrFunction Lower(bool withReceiver = false) => NamedFunction(LowerBody(withReceiver));

        // spec: CMP-HIL-012(8)
        private IrFunction LowerBody(bool withReceiver)
        {
            int? home = function.Class is { } c && !function.IsStatic ? owner.ClassIndex(c) : null;
            if (environment is null && function is { IsStatic: true, Class: { IsMadeAnew: true } localClass })
                home = owner.classScopes[localClass].Type.Index;
            else if (environment is not null) home = environment.Index;
            else if (owner.closures.Contains(function))
            {
                environment = owner.EnvironmentOf(function);
                home = environment.Index;
            }
            if (!withReceiver && environment is not null && NeedsReceiver(function)) return LiteralMethod(environment);
            if (home is { } index)
                self = Local("this", IrType.Of(index));
            if (withReceiver) receiverArgument = Local("receiver", Any);
            var parameterCount = function.Parameters.Count;
            if (owner.packedListeners.Contains(function))
            {
                // spec: TS-PATTERN-019(42). Keep fixed positions
                // in front of the freshly collected rest arguments.
                var prefix = owner.listenerPrefix[function];
                parameterCount = prefix + 1;
                var fixedArgs = Enumerable.Range(0, prefix).Select(i => Get(Local("argument" + i, Any))).ToArray();
                var args = Get(Pack(IrType.ArrayOf(Any), "arguments"));
                for (var i = 0; i < function.Parameters.Count; ++i)
                {
                    var parameter = function.Parameters[i];
                    var local = Local(parameter.Name, owner.Parameter(parameter));
                    variables[parameter] = local;
                    body.Add(Set(local, Fit(i < prefix ? fixedArgs[i] : Supplied(args, i - prefix), local.Type)));
                }
            }
            else
            {
                var fixedTail = owner.FixedTail(function);
                foreach (var parameter in function.Parameters)
                {
                    if (parameter.IsRest && fixedTail != null)
                    {
                        parameterCount += fixedTail.Length - 1;
                        PackTuple(parameter, fixedTail);
                    }
                    // Only a closure is called through a signature.
                    else if (parameter.IsRest && environment is not null && !withReceiver && owner.Parameter(parameter) is { IsArray: true } pack)
                        variables[parameter] = Pack(pack, parameter.Name);
                    else variables[parameter] = Local(parameter.Name, owner.Parameter(parameter));
                }
            }
            CheckComposition();
            if (Async && !function.IsGenerator && owner.StepsOf(function).Any(step =>
                step is { Kind: OpKind.Return, Operands: [var value] } && PromiseLike(value.TypeOf)))
                Destination(owner.Result(function));
            foreach (var parameter in function.Parameters)
                if (owner.checkedInputs.Contains(parameter)) ReceiveInput(parameter);
            if (owner.missingAccessors.Contains(function)) return MissingAccessor(home!.Value);
            if (owner.backing.TryGetValue(function, out var slot)) return AutoMethod(slot);
            if (owner.abstractMethods.Contains(function))
            {
                var kind = environment is null ? IrFunctionKind.Method : IrFunctionKind.Closure;
                return new IrFunction(function.Name, kind, home, function.Parameters.Count, [.. locals], owner.Result(function),
                    [new IrStatement.Trap(TrapCode.TypeMismatch, $"{function.At}: DeclaredMember for {function.Name}")]);
            }
            foreach (var parameter in function.Parameters.Where(p => Shared(p) && !Defaults(p))) StartCell(parameter, Get(variables[parameter]));
            if (!function.IsGenerator) StartForward();
            Steps(function.Body.Take(function.ParameterSteps));
            if (function.IsGenerator) return Generator(home, withReceiver);
            if (!Async && !isolated && function.Kind != FunctionKind.Module && owner.early.Count != 0)
                initialArrays = [];
            Steps(function.Body.Skip(function.ParameterSteps), moduleBody: function.Kind == FunctionKind.Module);
            if (initialArrays is { Count: > 0 })
                body.InsertRange(0, initialArrays.Values.Select(pair => Set(pair.Local, pair.Read)));
            var result = Returned;
            if (result != IrType.Void && !Verifier.Ends(function.Body))
            {
                if (!result.IsNullable || !MayFallThrough())
                    body.Add(new IrStatement.Trap(TrapCode.FellOffEnd, $"{function.At}: the function ended without a value"));
                else if (destination == null) body.Add(Return(new IrExpression.Null(result)));
                else body.AddRange(Deliver(new IrExpression.Null(result)));
            }
            Adopt();
            var name = function.Kind == FunctionKind.Module ? "<>start" : owner.SourceName(function.File, function.Name);
            if (through != null) name = owner.SourceName(through.File, through.Name) + "/" + name;
            if (optionalResult) name += "<>optional";
            var lowered = new IrFunction(name,
                environment is not null && !withReceiver ? IrFunctionKind.Closure : home is null ? IrFunctionKind.Free : IrFunctionKind.Method,
                home, parameterCount + (withReceiver ? 1 : 0), [.. locals], owner.Result(function), [.. body]) { IsAsync = Async, Namespace = [function.File] };
            return destination == null ? lowered : ReturningLike(lowered);
        }

        // The rest parameter of a closure, which a shorter call leaves out.
        private IrLocal Pack(IrType type, string name)
        {
            var supplied = Local(name + "/supplied", type.OrNull());
            var pack = Local(name, type);
            body.Add(Set(pack, Cond(new IrExpression.IsNull(Get(supplied)), ArrayOf(type.ElementType()), new IrExpression.Narrow(Get(supplied), type))));
            return pack;
        }

        private IrType Returned => Async ? owner.Result(function).TaskResult() : owner.Result(function);

        private IrLocal Local(string name, IrType type)
        {
            var made = new IrLocal(locals.Count, name, type);
            locals.Add(made);
            return made;
        }

        // The steps of a region, apart from those around it.
        private ImmutableArray<IrStatement> Apart(IEnumerable<Op> steps)
        {
            var around = body;
            body = [];
            Steps(steps);
            var made = body.ToImmutableArray();
            body = around;
            return made;
        }

        private void Steps(IEnumerable<Op> steps, bool moduleBody = false)
        {
            var region = steps as IReadOnlyList<Op> ?? [.. steps];
            // All sibling functions and forward references in this activation share
            // slots. A later turn must not overwrite the cells a closure retained.
            foreach (var step in region)
            {
                if (step.Kind == OpKind.Function && owner.repeated.Contains(step.Function!) &&
                    functionSlots.TryGetValue(step.Function!, out var slot))
                    body.Add(Set(slot, new IrExpression.InitializeObject(slot.Type.Index, [])));
                if (step.Kind == OpKind.Declare && step.Variable is { } v && owner.turns.Contains(v) && owner.forward.Contains(v))
                {
                    var binding = shared[v];
                    body.Add(Set(binding, new IrExpression.New(binding.Type.Index, null, [])));
                }
            }
            if (region.Any(s => s.Kind == OpKind.Using)) Resources(region);
            else foreach (var step in region)
            {
                Step(step);
                // spec: TS-INIT-003(4). Only a completed declaration directly
                // in this module body dominates all its subsequent steps.
                if (moduleBody && owner.project?.Debug != true && step is { Kind: OpKind.Class, Class: { IsMadeAnew: false } declared })
                    (readyHere ??= []).Add(declared);
            }
        }

        // `[]`, whose own type says nothing of its items: where a branch gives one, it is an array of what the whole gives.
        private readonly HashSet<int> bare = [];

        // spec: CMP-HIL-005(3)
        private void Gives(Op op, IrExpression value, bool keepStorage = false)
        {
            if (op.Result is not { } result) { body.Add(Do(value)); return; }
            // spec: CMP-HIL-020(8). Publish a reader only for a layout
            // constructed with the library contract.
            if (op.Kind is OpKind.New or OpKind.Object && value.Type.Kind == IrTypeKind.Class && PromiseLike(result.Type))
                owner.thenables.Add(value.Type.Index);
            if (value.Type == IrType.Void)
            {
                // spec: TS-VALUE-011(21)
                // A void signature can hide a result. The caller may discard
                // that result, but cannot substitute undefined for it.
                if (value is IrExpression.CallValue call && !ReturnsUndefined(op.Target) && !ResolverCall(op.Target) && !Discarded(result))
                {
                    Gives(op, ObservedVoid(call), keepStorage: true);
                    return;
                }
                body.Add(Do(value));
                results[result.Id] = new IrExpression.Null(Any);
                return;
            }
            // spec: TS-REGEXP-010(2). The library creates a fresh
            // string array. A generic consumer can require boxed slots.
            // Check the completed result before publishing it.
            if (op.Target is Target.Library { Name: "String.split" } &&
                value.Type == IrType.ArrayOf(IrType.String) && TypeOf(result.Type) == IrType.ArrayOf(Any))
                value = Collect(value, IrType.ArrayOf(Any));
            // @caldril-difference TSD-022, @caldril-difference TSD-024. An assertion
            // or a value of any may need a check before entering a typed slot.
            var check = op.Relies & (Relies.ClaimHolds | Relies.Unchanged | Relies.OverloadHolds | Relies.LibraryHolds);
            if (op.Target is Target.Value { Held: Operand.Named argument } &&
                owner.project?.CheckedCallbacks.Contains(argument.Variable) == true)
                check |= Relies.OverloadHolds;
            // spec: CMP-HIL-005(3,4). A presence test sees the value
            // the field holds. Project it only for a typed consumer.
            var observed = check is Relies.None or Relies.Unchanged &&
                op.Kind is OpKind.Read or OpKind.ReadAt or OpKind.Load or OpKind.Narrow &&
                (op.From is not null || LocalRead(op) || ReadsEntryValue(op) ||
                    value.Type.IsNullable && op.Kind == OpKind.Read) && Observed(op);
            // An invalid date gives null even though the declaration promises a string.
            if (check == Relies.None && op.Target is Target.Library { Name: "Date.toJSON" } && Observed(op))
                observed = true;
            if (check == Relies.None && op.Kind == OpKind.Read && value.Type.IsNullable && op.From?.IsOpen != true &&
                result.Type.Only(Kinds.Primitive) && SaveOptional(result)) observed = true;
            if (observed && check == Relies.Unchanged && op.From is { } original && !op.CheckLiteral)
                savedDomains[result] = original;
            if (observed && check == Relies.Unchanged)
                owner.recording?.Skip(op, savedDomains.ContainsKey(result)
                    ? "The value is kept as it was read. A use that needs the narrower type checks it there."
                    : "The value is only tested, or used in a way that works for every type it can have.");
            if (observed) check = Relies.None;
            if (check != Relies.None)
            {
                var raw = Local("tested", value.Type);
                body.Add(Set(raw, value));
                value = Get(raw);
                if (check == Relies.ClaimHolds && OnlyPresence(op, result.Type))
                {
                    body.Add(IrCode.If(new IrExpression.IsNull(value), new IrStatement.Trap(TrapCode.TypeMismatch, $"{here}: expected a value of type {result.Type.Text}")));
                }
                // spec: TS-OBJECT-011(6)
                // The empty type literal admits primitives. Only objects and
                // functions meet the stronger requirement of object.
                else if (op.Detail == "{} where object is asked for")
                {
                    var held = And(Not(IsSymbol(value)), Or(Is(value, IrTypeOfKind.Object), Is(value, IrTypeOfKind.Function)));
                    body.Add(IrCode.If(Or(new IrExpression.IsNull(value), Not(held)),
                        new IrStatement.Trap(TrapCode.TypeMismatch, $"{here}: expected a value of type object")));
                }
                else if (check == Relies.OverloadHolds && result.Type.Shape?.Value.Arms.ToArray() is
                    [HilShapes.Builtin { Name: "Promise", Arguments: [var eventual] }])
                    value = CheckedPromise(value, result.Type, eventual);
                else Check(value, result.Type, check, result);
            }
            if (observed && op.From is { } from && value.Type.IsNullable &&
                from.Only(Kinds.Number | Kinds.Boolean | Kinds.String | Kinds.Absent)) wider.Add(result);
            if (LocalRead(op) && value.Type.Kind == IrTypeKind.Class && localLayouts.Contains(value.Type.Index))
                localValues.Add(result);
            if (LocalRead(op) && methods.Contains(result.Id) && value.Type.Kind == IrTypeKind.Function &&
                owner.rest.Contains(value.Type.Index)) keepStorage = true;
            if (op.Target is Target.One { Function: var factory } && owner.returnedCallbacks.Contains(factory) ||
                KeepsEntry(op, value.Type, result)) keepStorage = true;
            // spec: TS-ASSIGN-024(64). A generic spread returns own
            // properties. Its inferred T cannot turn the copy into the
            // original class instance or give it the array prototype.
            if (op.Target is Target.One direct && owner.copyFactories.Contains(direct.Function) &&
                value.Type.Kind == IrTypeKind.Object && result.Type.Only(Kinds.Object | Kinds.Array))
                localValues.Add(result);
            var storage = observed || keepStorage || entryResults.Contains(result.Id) || localValues.Contains(result) ? value.Type : StorageOf(op);
            // spec: CMP-HIL-007(5), CMP-IR-004(3). Retain the arguments of a
            // nominal application across a presence test of its receiver.
            if (value.Type.Kind == IrTypeKind.Constructed && storage.Kind == IrTypeKind.Class &&
                owner.applications[value.Type.Index].Class == storage.Index)
                storage = storage.IsNullable ? value.Type.NonNull().OrNull() : value.Type.NonNull();
            // spec: TS-FUNCTION-009(26). Keep the original callable for
            // immediate invocation. Its entry knows how to unpack a spread.
            if (value.Type.Kind == IrTypeKind.Object && storage.Kind == IrTypeKind.Function &&
                owner.rest.Contains(storage.Index) && owner.Consumers(function, result) is
                    [{ Target: Target.Value { Held: var fn } } callSite] && fn == result && callSite.Uses.Count(a => a == result) == 1)
                storage = value.Type;
            if (value.Type != storage && storage.Kind == IrTypeKind.Constructed && owner.TableOf(storage) != null)
                storage = value.Type.Kind == IrTypeKind.Object && !CheckedDictionary(op, storage) && CollectionRead(result, storage)
                    ? Any : TableResult(value, result, storage);
            // spec: VM-LAYOUT-011(5). Pass a generic result straight
            // to a read view. Its element checks belong to the reader.
            if (op.Kind == OpKind.Call && value.Type.IsArray && storage.IsArray &&
                (value.Type.ElementType().IsShape || value.Type.ElementType() == Any) && storage.ElementType().IsShape &&
                owner.Consumers(function, result) is
                    [{ Target: Target.One } or { Kind: OpKind.Array }] && ReadsOnly(function, result))
                storage = value.Type;
            // spec: TS-SYNTAX-003(23). A generic filter returns an array
            // of objects. Keep its slots and check individual reads.
            if (op.Kind is OpKind.Call or OpKind.ReadAccessor && value.Type.IsArray && !value.Type.IsNullable && storage.IsArray &&
                value.Type != storage && (value.Type.ElementType().Kind == IrTypeKind.Object ||
                    value.Type.ElementType().IsShape && storage.ElementType().IsShape) &&
                owner.Consumers(function, result).All(s =>
                    s.Operands is [var receiver, ..] && receiver == result &&
                    (s.Kind is OpKind.ReadAt or OpKind.ForEach || s.Kind == OpKind.Read && s.Name == "length" ||
                        ReadsArrayMethod(s, result))))
                storage = value.Type;
            // spec: TS-ARRAY-004(5). Sorting with no comparator
            // permutes the existing elements in the original array.
            if (op.Kind == OpKind.Call && value.Type.IsArray && !value.Type.IsNullable &&
                storage.IsArray && value.Type.ElementType().Kind == IrTypeKind.Object &&
                owner.Consumers(function, result) is
                    [{ Target: Target.Library { Name: "Array.sort" }, Parts.Count: 0, Operands: [var sorted] }] &&
                sorted == result)
                storage = value.Type;
            if (!observed && op.Kind == OpKind.Narrow && check == Relies.None && value.Type != storage && TestedBeforeUse(result))
            {
                // spec: TS-COLLECTION-001(47). A cached narrowing can
                // also supply an unrefined copy before the test.
                if (op.From?.Only(Kinds.Primitive) == true) wider.Add(result);
                deferred[result.Id] = storage;
                storage = value.Type;
            }
            if (KeepTable(op, value.Type, storage)) storage = value.Type.NonNull();
            storage = ReadList(op, value.Type, storage);
            // spec: TS-PATTERN-005(2). An inner tuple returned by
            // a generic producer keeps its slots. Check each binding
            // separately when the pattern takes it from the array.
            if (op.Kind == OpKind.ReadAt && value.Type.Kind == IrTypeKind.Object &&
                storage.IsArray && !storage.IsNullable && ReadsItems(result) &&
                owner.Consumers(function, result) is [{ Kind: OpKind.Items }])
                storage = IrType.ArrayOf(Any);
            if (owner.rowReads.Contains(op) && value.Type.Kind == IrTypeKind.Object && storage.IsArray &&
                !storage.IsNullable && storage.ElementType().IsArray)
                storage = IrType.ArrayOf(Any);
            // spec: TS-CLASS-015(6). Length does not depend on the
            // item type chosen by an erased base constructor.
            if (value.Type.Kind == IrTypeKind.Object && storage.IsArray && !storage.IsNullable &&
                storage.ElementType() != Any && op.Kind == OpKind.Read &&
                owner.Consumers(function, result) is [{ Kind: OpKind.Read, Name: "length" }])
                storage = IrType.ArrayOf(Any);
            // spec: TS-ARRAY-012(6). A Set constructor reads each
            // item once. A generic producer can keep its array layout.
            if (op.Kind == OpKind.Read && storage.IsArray && !storage.IsNullable && value.Type != storage &&
                value.Type.Kind is IrTypeKind.Object or IrTypeKind.Array &&
                owner.Consumers(function, result) is
                    [{ Kind: OpKind.New, Target: Target.Library { Name: "Set" },
                       Parts: [{ Kind: PartKind.Item, Value: var items }] }] && items == result)
            {
                value = Fit(value, IrType.ArrayOf(Any), true);
                storage = value.Type;
            }
            // spec: TS-ARRAY-001(8). A generic field can retain
            // open slots. Check each item at the callback and, for
            // filter, again when storing it in the new array.
            if (op.Kind == OpKind.Read && value.Type.Kind == IrTypeKind.Object &&
                storage.IsArray && !storage.IsNullable &&
                storage.ElementType().Kind is IrTypeKind.Number or IrTypeKind.Boolean or IrTypeKind.String &&
                owner.Consumers(function, result) is
                    [{ Target: Target.Library, Name: "filter" or "map" or "every" or "some" or "forEach" } visit] &&
                ReadsArrayMethod(visit, result))
                storage = IrType.ArrayOf(Any);
            // spec: TS-ARRAY-007(1). A join reads each value as it
            // stands, even when a generic field kept wider array slots.
            if (value.Type.Kind == IrTypeKind.Object && storage.IsArray && !storage.IsNullable && op.Kind == OpKind.Read &&
                owner.Consumers(function, result) is
                    [{ Target: Target.Library { Name: "Array.join" or "ReadonlyArray.join" }, Operands: [var list] } join] &&
                list == result && join.Parts.All(p => p.Value != result))
                storage = IrType.ArrayOf(Any);
            // spec: TS-ASSIGN-016(5). An immutable alias can keep
            // the boxed array. Check its elements when they are read.
            if (op.Kind == OpKind.Load && storage.IsArray && !storage.IsNullable &&
                op.Variable is { } binding)
            {
                if (value.Type.Kind == IrTypeKind.Object && EvolvingList(binding) ||
                    value.Type.IsArray && value.Type.ElementType().Kind == IrTypeKind.Object && localValues.Contains(new Operand.Named(binding)))
                {
                    storage = value.Type.IsArray ? value.Type : IrType.ArrayOf(Any);
                    localValues.Add(result);
                }
                else if (value.Type.Kind == IrTypeKind.Object && ReadsItems(result))
                    storage = IrType.ArrayOf(Any);
            }
            var nullable = value.Type.IsNullable;
            if (value.Type.Kind == IrTypeKind.Object && storage.IsArray && !storage.IsNullable &&
                (op.Kind == OpKind.Narrow && storage.ElementType() == Any && ErasedArgument(result) ||
                 op.Kind == OpKind.Read && ErasedParameter(result)))
            {
                var array = Local("testedArray", value.Type);
                body.Add(Set(array, value));
                body.Add(IrCode.If(Not(ArrayTest(Get(array))), new IrStatement.Trap(TrapCode.TypeMismatch, $"{here}: expected an array")));
                value = Get(array);
            }
            else value = value.Type.Kind == IrTypeKind.Object && storage.IsArray && !storage.IsNullable &&
                storage.ElementType() == Any && ReadsItems(result) ? ArrayItemsView(value, storage) :
                Fit(value, storage, storage.IsArray && storage != value.Type && ReadsOnly(function, result));
            // A fresh empty array can take the layout of its only destination.
            if (value is IrExpression.Number or IrExpression.String or IrExpression.Boolean ||
                value is IrExpression.ArrayLiteral { Elements.IsEmpty: true } &&
                owner.Consumers(function, result) is [{ Kind: OpKind.Give or OpKind.Return or OpKind.Store or OpKind.View or OpKind.Array } use] &&
                use.Uses.Count(v => v == result) == 1)
            {
                results[result.Id] = value;
                return;
            }
            var local = Local("%" + result.Id, value.Type);
            body.Add(Set(local, value));
            results[result.Id] = Get(local);
            if (result.Type.Shape?.Value is HilShapes.Predicate { Assertion: false } predicate && TestedForNarrowing(op, predicate.Position))
            {
                if ((uint)predicate.Position >= (uint)op.Parts.Count) throw new NotYetException("a predicate on this");
                if (predicate.Target == Caldril.Shapes.Ty.Unknown && op.Target is Target.Value { Held: Operand.Named callback } &&
                    owner.callbackPredicates.TryGetValue(callback.Variable, out var supplied))
                    predicate = supplied != null && supplied.Position == predicate.Position ? supplied :
                        throw new NotYetException("a predicate callback with different target types");
                var holds = Holds(Value(op.Parts[predicate.Position].Value), predicate.Target);
                RememberDictionary(result, op.Parts[predicate.Position].Value, predicate.Target);
                body.Add(IrCode.If(Ne(Get(local), holds), new IrStatement.Trap(TrapCode.TypeMismatch, $"{here}: PredicateHolds")));
            }
        }

        private void EmitStep(Op op)
        {
            here = op.At;
            if (pairReads.TryGetValue(op, out var projection))
            {
                if (projection != null) Gives(op, projection);
                else if (op.Kind == OpKind.Items) Steps(op.Regions[0].Body);
                return;
            }
            CheckReceiver(op);
            if (ReadStep(op) || ReadIteratorMethod(op) || OptionalMethod(op) || ReadMethodValue(op)) return;
            if (op.Result is { } held && methods.Contains(held.Id) && (op.Kind == OpKind.Global || op.Kind == OpKind.Read && op.Detail == "method")) return;
            if (op.Relies.HasFlag(Relies.PredicateHolds) && op.Result?.Type.Shape?.Value is not HilShapes.Predicate)
                throw new NotYetException("an assertion predicate");
            switch (op.Kind)
            {
                // ECMA-262 14.16. Without a debugger this statement has no effect.
                case OpKind.Debugger when owner.project?.Debug != true: break;
                case OpKind.Switch: Switch(op); break;
                case OpKind.ForEach: ForEach(op); break;
                case OpKind.Try: Try(op); break;
                case OpKind.Throw: Throw(op); break;
                case OpKind.Scope: Steps(op.Regions[0].Body); break;
                case OpKind.Read or OpKind.Call when (op.Kind == OpKind.Read ? op.Name == "size" :
                    op.Name is "get" or "has" or "keys" or "values") && op.Operands is [var mapOperand] &&
                    MappedHandle(mapOperand) is { } mapping:
                    Gives(op, MapHostRead(op, mapping)); break;
                case OpKind.Read or OpKind.Write when NativeUnionMember(op): break;
                case OpKind.Global or OpKind.Read or OpKind.Write when Imported(op, op): break;
                case OpKind.ReadAt or OpKind.WriteAt when owner.project?.NativeProperties.ContainsKey(op) == true &&
                    Imported(op, op): break;
                case OpKind.Call when op.Target is Target.Package intrinsic && owner.runtimeFunctions.Contains(function) &&
                    owner.runtimeUnit.Project.Intrinsics.TryGetValue(intrinsic, out var row):
                    Gives(op, DeclaredIntrinsic(op, row));
                    break;
                case OpKind.Call or OpKind.CallTagged or OpKind.New when op.Target is Target.Package package && Imported(op, package): break;
                case OpKind.Global when op.Name == "ProviderKey":
                    RequireClass(owner.ProviderClass("ProviderKey"));
                    break;
                case OpKind.Global when op.Name == "what was thrown" && caught is not null:
                    Gives(op, Caught()); break;
                case OpKind.Enum: FillEnum(op); break;
                case OpKind.Class: ClassStep(op); break;
                case OpKind.Key:
                    var key = Value(op.Operands[0]);
                    results[op.Result!.Id] = key.Type == owner.symbol ? key : TextOf(key);
                    break;
                case OpKind.New when op.Target is Target.Library { Name: "WeakMap" or "WeakSet" or "WeakRef" }: Gives(op, WeakNew(op)); break;
                case OpKind.New when op.Target is Target.Library { Name: "Promise" or "globalThis.Promise" }: Gives(op, NewPromise(op)); break;
                case OpKind.New when op.Target is Target.Library { Name: "Date" or "globalThis.Date" }: Gives(op, NewDate(Arguments(op))); break;
                case OpKind.New when op.Target is Target.Library { Name: "Map" or "Set" or "globalThis.Map" or "globalThis.Set" }: Gives(op, TableNew(op)); break;
                case OpKind.CallSuper: Super(op); break;
                case OpKind.Global when IsError(op.Name):
                    if (owner.StepsOf(function).Any(use => use.Kind != OpKind.Class && use.Uses.Contains(op.Result!)))
                        results[op.Result!.Id] = Conversion(op.Name!);
                    break;
                case OpKind.New when op.Target is Target.Library e && IsError(GlobalName(e.Name)):
                    Gives(op, SourceError(GlobalName(e.Name), Arguments(op))); break;
                case OpKind.Regex: Gives(op, RegexLiteral(op.Name!)); break;
                case OpKind.New when op.Target is Target.Library { Name: "Array" or "globalThis.Array" }:
                    if (!DeferredArray(op)) Gives(op, NewArray(op));
                    break;
                case OpKind.New when op.Target is Target.Library bytes && ByteKind(bytes.Name, out var kind):
                    Gives(op, ConstructBytes(op, kind)); break;
                case OpKind.New: Construct(op); break;
                case OpKind.InstanceOf when op.Operands[1] is Operand.Outside given && ByteKind(given.Name, out var bytesType):
                    Gives(op, new IrExpression.HasType(Fit(Value(op.Operands[0]), Any), owner.ByteType(bytesType))); break;
                case OpKind.InstanceOf when op.Operands[1] is Operand.Outside { Name: "Date" }:
                    Gives(op, new IrExpression.HasType(Fit(Value(op.Operands[0]), Any), owner.DateType())); break;
                case OpKind.InstanceOf when op.Operands[1] is Operand.Outside outside && IsError(outside.Name):
                    Gives(op, new IrExpression.InstanceOf(Fit(Value(op.Operands[0]), Any), owner.ErrorClass(outside.Name))); break;
                case OpKind.InstanceOf when op.Operands[1] is not Operand.Outside:
                    Gives(op, InstanceOf(op)); break;
                case OpKind.Array:
                    Gives(op, ArrayItems(op));
                    // A literal already stored by ??= must keep its identity at the join.
                    if (op.Parts.Count == 0 && results[op.Result!.Id] is IrExpression.ArrayLiteral) bare.Add(op.Result.Id);
                    break;
                case OpKind.Items: Items(op); break;
                case OpKind.ReadAt when op.Operands[0] is Operand.Temp t && patterns.TryGetValue(t.Id, out var pattern):
                    PatternItem(op, pattern); break;
                case OpKind.ReadAt or OpKind.WriteAt: AtKey(op); break;
                case OpKind.Object when op.Space is not null: OpenNamespace(op); break;
                case OpKind.Object when owner.EntryFactory(op) is { } factory:
                    Gives(op, NativeLiteral(op, factory), keepStorage: true);
                    break;
                case OpKind.Read or OpKind.Write when Resolve(op.Operands[0]) is Operand.Whole { Space.Kind: SpaceKind.Namespace } ns:
                    Export(op, ns.Space); break;
                case OpKind.Object when SaveOptions(op): break;
                case OpKind.Object:
                    Gives(op, Literal(op), keepStorage: CopiesInherited(op));
                    break;
                case OpKind.Rest: Gives(op, CopyObject(op), keepStorage: CopiesInherited(op)); break;
                case OpKind.Read when op.Operands is [Operand.Temp item] && countSources.TryGetValue(item.Id, out var count):
                    Gives(op, IrCode.Call(count, IrType.Number, Value(item))); break;
                case OpKind.Read when op.Name == "raw" && op.Operands is [var template] && template.TypeOf.Text == "TemplateStringsArray":
                    Gives(op, RawPieces(Value(template))); break;
                case OpKind.Read when MethodRead(op): break;
                case OpKind.Read when op.Detail == "super" && ReadSuper(op): break;
                case OpKind.Read when op.Relies.HasFlag(Relies.HasObject):
                    Gives(op, Detached(op)); break;
                case OpKind.Has: Gives(op, Present(op)); break;
                case OpKind.Write when owner.replacedDefinitions.Contains(op): break;
                case OpKind.Read or OpKind.Write: Member(op); break;
                case OpKind.ReadAccessor or OpKind.WriteAccessor: Method(op); break;
                case OpKind.Declare:
                    if (op.Variable!.Kind != VariableKind.Var) Declare(op.Variable);
                    break;
                case OpKind.Load:
                    var local = Read(op.Variable!);
                    Gives(op, local, keepStorage: local.Type.Kind == IrTypeKind.Function &&
                        (owner.rest.Contains(local.Type.Index) || owner.libraryAliases.ContainsKey(op.Variable!)));
                    break;
                case OpKind.Store:
                    StoreBinding(op.Variable!, op.Operands[0]);
                    if (owner.enumBindings.TryGetValue(op.Variable!, out var member))
                        SetEnumExport(member.Space, member.Name, Read(op.Variable!));
                    break;
                case OpKind.Binary: Gives(op, Binary(op)); break;
                case OpKind.Unary when op.Name == "there": RequireSource(op); break;
                case OpKind.Unary: Gives(op, Unary(op)); break;
                case OpKind.Same: Gives(op, Same(op)); break;
                // spec: TS-PATTERN-029(5,6). An intrinsic or declared
                // method lowered as a direct call has no closure slot.
                // Optional methods keep their actual read in results.
                case OpKind.Absent when op.Operands is [Operand.Temp tested] &&
                    methods.Contains(tested.Id) && !results.ContainsKey(tested.Id) &&
                    !tested.Type.May(Kinds.Absent):
                    Gives(op, False); break;
                case OpKind.Absent: Gives(op, new IrExpression.IsNull(InUnionCarrier(Inspect(op.Operands[0])))); break;
                case OpKind.Missing: Gives(op, Missing(InUnionCarrier(Inspect(op.Operands[0])))); break;
                case OpKind.TypeOf: TypeName(op); break;
                case OpKind.Truth: Gives(op, Truth(Inspect(op.Operands[0]))); break;
                case OpKind.Text: Gives(op, Joined([.. op.Parts.Select(part => Interpolate(Value(part.Value)))])); break;
                // A match as the string[] that it is: making it one asks whether every group took part.
                case OpKind.Claim when op.Relies == Relies.LibraryHolds && owner.IsRegex(Value(op.Operands[0]).Type.NonNull(), true) && TypeOf(op.Result!.Type).IsArray:
                    var groups = Local("groups", TypeOf(op.Result.Type));
                    body.Add(Set(groups, Fit(Value(op.Operands[0]), groups.Type)));
                    results[op.Result.Id] = Get(groups); break;
                case OpKind.Claim when EntryClaim(op): break;
                case OpKind.View when ArrayLikeSource(op): break;
                case OpKind.Narrow or OpKind.Claim or OpKind.View: Gives(op, Value(op.Operands[0])); break;
                case OpKind.Delete: Delete(op); break;
                case OpKind.Global when op.Name is "globalThis.Array" or "globalThis.Promise" &&
                    owner.Consumers(function, op.Result!).All(step =>
                        step.Target is Target.Library && step.Operands is [var receiver] && receiver == op.Result &&
                        step.Parts.All(p => p.Value != receiver)): break;
                case OpKind.Global: results[op.Result!.Id] = Global(op.Name!); break;
                case OpKind.CallTagged when op.Target is Target.Library { Name: "String.raw" }:
                    Gives(op, RawText(op)); break;
                case OpKind.CallTagged:
                case OpKind.Call:
                    Call(op);
                    // spec: TS-ASSIGN-006(2). A throw bypasses the
                    // refinement. Check the argument after a normal return.
                    if (op.Result?.Type.Shape?.Value is HilShapes.Predicate { Assertion: true } assertion &&
                        TestedForNarrowing(op, assertion.Position))
                    {
                        if ((uint)assertion.Position >= (uint)op.Parts.Count) throw new NotYetException("an assertion on this");
                        var holds = Holds(Value(op.Parts[assertion.Position].Value), assertion.Target);
                        body.Add(IrCode.If(Not(holds), new IrStatement.Trap(TrapCode.TypeMismatch, $"{here}: PredicateHolds")));
                    }
                    break;
                case OpKind.If: If(op); break;
                case OpKind.Loop: Loop(op); break;
                case OpKind.Label:
                    var label = nextLabel++;
                    labels[op.Name!] = (label, -1);
                    body.Add(new IrStatement.Labelled(label, Apart(op.Regions[0].Body)));
                    break;
                case OpKind.Break: body.Add(new IrStatement.BreakTo(labels[op.Name!].Leave)); break;
                case OpKind.Continue: body.Add(new IrStatement.BreakTo(labels[op.Name!].Next)); break;
                case OpKind.Give:
                    if (given.Peek() is { } captures && owner.IsRegex(captures.Type.NonNull(), true) && Value(op.Operands[0]).Type.IsArray)
                    {
                        // spec: TS-REGEXP-007(1). A fallback has no unmatched groups.
                        var fallback = op.Operands[0] is Operand.Temp source && bare.Contains(source.Id)
                            ? ArrayOf(IrType.String) : Fit(Value(op.Operands[0]), IrType.ArrayOf(IrType.String));
                        body.Add(Set(captures, Fit(RegexCall("asCaptures", captures.Type.NonNull(), fallback), captures.Type)));
                    }
                    // spec: TS-VALUE-001(2). Loop tests consume
                    // truthiness, including an absent indexed read.
                    else if (given.Peek() is { } guard && loopTests.Contains(guard))
                        body.Add(Set(guard, Truth(Inspect(op.Operands[0]))));
                    else if (given.Peek() is { } to)
                        body.Add(Set(to, to.Type.IsArray && op.Operands[0] is Operand.Temp literal && bare.Contains(literal.Id) ? ArrayOf(to.Type.ElementType()) : Fit(Value(op.Operands[0]), to.Type)));
                    else if (op.Operands[0] is not Operand.Constant) body.Add(Do(Value(op.Operands[0])));
                    break;
                case OpKind.YieldAll when resumeInput is not null: Delegate(op); break;
                case OpKind.Yield when resumeInput is not null:
                    var pause = new IrStatement.Return(Yielded(op));
                    pauses.Add(pause);
                    body.Add(pause);
                    if (op.Result is { } result && owner.StepsOf(function).Any(s => s.Uses.Contains(result)))
                        Gives(op, Get(resumeInput));
                    break;
                case OpKind.Return when resumeInput is not null:
                    body.Add(Return(Yielded(op)));
                    break;
                case OpKind.Isolate: Gives(op, Isolate(op)); break;
                case OpKind.Await: Gives(op, PlainAwait(op)); break;
                case OpKind.Return:
                    Finish(op.Operands.Count == 0 ? Operand.Undefined : op.Operands[0]);
                    break;
                case OpKind.Function when owner.RunsInChild(op.Function!): CopyRun(op.Function!); break;
                case OpKind.Function: Make(op.Function!); break;
                default: throw new NotYetException(Form(op));
            }
        }

        private static string Form(Op op) => op.Kind switch
        {
            OpKind.Import => "dynamic import with import()",
            OpKind.Element => "JSX",
            OpKind.Function => "a function as a value",
            OpKind.Read or OpKind.Write or OpKind.Object or OpKind.Rest or OpKind.ReadAccessor or OpKind.WriteAccessor => "an object and its members",
            OpKind.ReadAt or OpKind.WriteAt or OpKind.Array => "an array or a key",
            OpKind.Class or OpKind.New or OpKind.CallSuper or OpKind.InstanceOf => "a class",
            OpKind.Await or OpKind.Yield or OpKind.YieldAll => "`await` and `yield`",
            _ => $"`{Traits.Word(op.Kind)}`",
        };

        // ---- values --------------------------------------------------------------------------

        private Dictionary<Variable, (IrLocal Local, IrExpression.GetField Read)>? initialArrays;

        private bool IsKept(Variable variable) => variable.Owner.Kind == FunctionKind.Module && (variable.IsCaptured || owner.exported.Contains(variable)) && !variable.IsPerTurn && !owner.turns.Contains(variable);

        private readonly Dictionary<Variable, IrLocal> assigned = [];
        private IrLocal Place(Variable variable)
        {
            if (variables.TryGetValue(variable, out var known)) return known;
            if (variable.Owner != function) throw new NotYetException("a function that uses the variables around it");

            if (variable.Kind == VariableKind.Var || !StartsWithValue(variable)) assigned[variable] = Local(variable.Name + "?", IrType.Boolean);
            return variables[variable] = Local(variable.Name, BindingStorage(variable));
        }

        // spec: CMP-HIL-013(4)
        private IrExpression Read(Variable variable)
        {
            if (isolated && variable.Owner != function && !ChildBinding(variable)) return IsolatedValue(variable);
            if (variable.Kind == VariableKind.This && variable.Owner == function && receiverArgument is not null) return Get(receiverArgument);
            if (variable.Kind == VariableKind.This && function.IsStatic && StaticReceiver is { } receiver) return ClassValue(receiver);
            if (owner.forward.Contains(variable))
            {
                var cell = CellOf(variable);
                return new IrExpression.Sequence([RequireDeclaration(variable, cell)],
                    FieldRead(cell, 0, owner.classes[cell.Type.Index].Fields[0], here.ToString()));
            }
            // spec: TS-FUNCTION-009(13). The parameter receives undefined
            // before its initializer. The resulting store creates the cell.
            if (variable.Owner == function && variable.Kind == VariableKind.Parameter &&
                Shared(variable) && !initialized.Contains(variable)) return Get(variables[variable]);
            if (Shared(variable))
            {
                // spec: CMP-HIL-013(2). Read the cell in its own storage before unboxing.
                var cell = CellOf(variable);
                return new IrExpression.GetField(cell, 0, owner.classes[cell.Type.Index].Fields[0].Type);
            }
            if (variable.Owner != function && !IsKept(variable)) return Capture(variable);
            if (variable.Kind == VariableKind.This && variable.Owner == function &&
                function.Class is { } c && environment is not null)
                return new IrExpression.Trap(IrType.Of(owner.ClassIndex(c)), TrapCode.TypeMismatch, $"{here}: HasObject");
            if (variable.Kind == VariableKind.This && variable.Owner == function && self is not null) return Get(self);
            if (!IsKept(variable))
            {
                var readLocal = Get(Place(variable));
                if (!assigned.TryGetValue(variable, out var flag)) return readLocal;
                return Cond(Get(flag), readLocal, new IrExpression.Trap(readLocal.Type, TrapCode.NullDeref, $"{here}: FirstValue of {variable.Name}"));
            }
            var (value, isThere) = owner.Kept(variable);
            var read = new IrExpression.GetField(State, value, owner.fields[value].Type);
            if (function.Kind != FunctionKind.Module && owner.early.TryGetValue(variable, out var initial))
            {
                if (initial is Operand.Constant { Kinds: Kinds.Number or Kinds.Boolean } && Value(initial) is { } literal &&
                    literal.Type == read.Type) return literal;
                // spec: CMP-HIL-013(4). A constant keeps the same
                // array throughout a call. Its contents can still change.
                if (initialArrays != null && read.Type.IsArray && initial is Operand.Temp)
                {
                    if (!initialArrays.TryGetValue(variable, out var pair))
                        initialArrays.Add(variable, pair = (Local(variable.Name, read.Type), read));
                    return Get(pair.Local);
                }
                return read;
            }
            // The module's own steps come in order, and what they read is there.
            if (variable.Kind == VariableKind.Var) return read;
            // spec: RMOD-SECTIONS-012(2). The site supplies the read position.
            var position = owner.project == null ? $"{here}: " : "";
            // spec: CMP-HIL-005(8). The binding can exist without a first assignment.
            var reason = variable.Kind == VariableKind.Let && !StartsWithValue(variable)
                ? $"'{variable.Name}' is read before it is assigned ({position}FirstValue)"
                : $"'{variable.Name}' is read before its declaration has run ({position}FirstValue)";
            return new IrExpression.Sequence(
                [IrCode.If(Not(new IrExpression.GetField(State, isThere, IrType.Boolean)),
                    new IrStatement.Trap(TrapCode.NullDeref, reason))], read);
        }

        private void Write(Variable variable, IrExpression value)
        {
            if (owner.forward.Contains(variable))
            {
                body.Add(RequireDeclaration(variable, CellOf(variable)));
                body.AddRange(FieldWrite(CellOf(variable), 0, owner.classes[owner.Holder(variable).Index].Fields[0], value));
                return;
            }
            if (Shared(variable))
            {
                if (variable.Owner == function && !initialized.Contains(variable)) StartCell(variable, value);
                else
                {
                    var cell = CellOf(variable);
                    body.Add(new IrStatement.SetField(cell, 0, Fit(value, owner.classes[cell.Type.Index].Fields[0].Type)));
                }
                return;
            }
            if (!IsKept(variable))
            {
                body.Add(Set(Place(variable), Fit(value, Place(variable).Type)));
                if (assigned.TryGetValue(variable, out var flag)) body.Add(Set(flag, True));
                return;
            }
            var (at, isThere) = owner.Kept(variable);
            if (variable.Owner != function && variable.Kind != VariableKind.Var)
            {
                var declared = variable.Kind == VariableKind.Let && !StartsWithValue(variable)
                    ? owner.DeclarationFlag(variable) : isThere;
                body.Add(IrCode.If(Not(new IrExpression.GetField(State, declared, IrType.Boolean)), new IrStatement.Trap(TrapCode.NullDeref, $"{here}: FirstValue of '{variable.Name}' is assigned before its declaration has run")));
            }
            body.Add(new IrStatement.SetField(State, at, value));
            body.Add(new IrStatement.SetField(State, isThere, True));
        }

        private IrExpression Value(Operand operand)
        {
            var value = ReadOperand(operand);
            // spec: CMP-HIL-026(2). Locate a deferred declaration check at the read.
            if (operand is Operand.Named named && value is IrExpression.Sequence or IrExpression.Call &&
                owner.project?.Reads.TryGetValue(named, out var span) == true)
                value = value with { Span = span };
            return value;
        }

        private IrExpression ReadOperand(Operand operand) => operand switch
        {
            Operand.Temp temp when qualified.TryGetValue(temp.Id, out var name) => Value(name),
            Operand.Temp temp when deferred.TryGetValue(temp.Id, out var type) =>
                Fit(results[temp.Id], type, type.IsArray && ReadsOnly(function, temp)),
            Operand.Temp temp => results.TryGetValue(temp.Id, out var known) ? known : throw new NotYetException("a value that a step does not give yet"),
            Operand.Named name when savedDomains.TryGetValue(name, out var from) => SnapshotValue(name, from),
            Operand.Named { Variable: var variable } => Read(variable),
            Operand.Constant { Kinds: Kinds.Number } number => Num(double.Parse(number.Text, NumberStyles.Float, CultureInfo.InvariantCulture)),
            Operand.Constant { Kinds: Kinds.Boolean } boolean => boolean.Text == "true" ? True : False,
            Operand.Constant { Kinds: Kinds.String } text => Literal(text.Text),
            Operand.Constant { Kinds: Kinds.Null } => new IrExpression.Null(Any, IrAbsence.Null),
            Operand.Constant { Kinds: Kinds.Undefined } => new IrExpression.Null(Any),
            Operand.Constant { Kinds: Kinds.BigInt } number => owner.BigLiteral(number.Text),
            Operand.Constant constant => throw new NotYetException($"`{constant.Text}` as a value"),
            Operand.Code code => Closure(code.Function),
            Operand.Made made => ClassValue(made.Class),
            Operand.MemberKey key => SavedKey(key),
            Operand.Outside outside when outside.Name.StartsWith("Symbol.", StringComparison.Ordinal) => WellKnown(outside.Name),
            Operand.Whole whole => owner.SpaceValue(whole.Space),
            _ => throw new NotYetException("a name of the host as a value"),
        };

        // Half of a pair has no form in a module's texts, which are UTF-8: it is made of its unit.
        internal static IrExpression Literal(string written)
        {
            List<IrExpression> pieces = [];
            var whole = new System.Text.StringBuilder();
            var text = Hil.HilBuilder.Unescaped(written);
            for (var at = 0; at < text.Length; at++)
                if (char.IsSurrogatePair(text, at)) { whole.Append(text, at, 2); at++; }
                else if (!char.IsSurrogate(text[at])) whole.Append(text[at]);
                else
                {
                    if (whole.Length > 0) pieces.Add(Text(whole.ToString()));
                    whole.Clear();
                    pieces.Add(Intrinsic(IntrinsicId.StringFromUnit, IrType.String, IrScalars.I32(text[at])));
                }
            if (whole.Length > 0) pieces.Add(Text(whole.ToString()));
            return Joined(pieces);
        }

        // ---- operators -----------------------------------------------------------------------
        // spec: CMP-HIL-005(3). The operands can have erased storage even
        // with a primitive bound. Check both tags before reading either payload.
        private IrExpression.Let Ordered(string sign, IrExpression left, IrExpression right)
        {
            var a = Local("left", Any);
            var b = Local("right", Any);
            IrExpression Both(IrTypeOfKind kind) => And(Is(Get(a), kind), Is(Get(b), kind));
            IrExpression Compare(IrExpression x, IrExpression y) => sign switch
            {
                "<" => Lt(x, y), "<=" => Le(x, y), ">" => Gt(x, y), _ => Ge(x, y),
            };
            return new IrExpression.Let(a, Fit(left, Any), new IrExpression.Let(b, Fit(right, Any),
                Cond(Both(IrTypeOfKind.Number), Compare(Fit(Get(a), IrType.Number), Fit(Get(b), IrType.Number)),
                Cond(Both(IrTypeOfKind.String), Compare(TextOperation("compare", Fit(Get(a), IrType.String), Fit(Get(b), IrType.String)), Num(0)),
                Cond(Both(IrTypeOfKind.BigInt), BigBinary(sign, Fit(Get(a), IrType.BigInt), Fit(Get(b), IrType.BigInt)),
                    new IrExpression.Trap(IrType.Boolean, TrapCode.TypeMismatch, $"{here}: expected matching ordered types"))))));
        }


        // An operator needs the type that the tests before it have shown.
        private IrExpression Operated(IrExpression value, Operand operand) =>
            value.Type.Kind is IrTypeKind.Object or IrTypeKind.String && operand.TypeOf.Only(Kinds.String) ? Fit(value, IrType.String) :
            value.Type.Kind == IrTypeKind.Object && operand.TypeOf.Only(Kinds.Number) ? Fit(value, IrType.Number) : value;

        private IrExpression Binary(Op op)
        {
            // spec: CMP-HIL-005(3). Evaluation has already occurred.
            // A false promise of non-return must never supply an operand.
            if (op.Detail == "unreachable")
                return new IrExpression.Trap(TypeOf(op.Result!.Type), TrapCode.TypeMismatch, $"{here}: expected never");
            var (left, right) = (Value(op.Operands[0]), Value(op.Operands[1]));
            if (op.Detail == "ordered") return Ordered(op.Name!, left, right);
            if (left.Type == owner.date && right.Type == owner.date && op.Name is "<" or "<=" or ">" or ">=")
                (left, right) = (Time(left), Time(right));
            // spec: CMP-HIL-005(3,7). A local that kept a possibly missing
            // entry for its presence test still holds the original value.
            if (op.Name != "+" || left.Type != IrType.String && right.Type != IrType.String)
                (left, right) = (Operated(left, op.Operands[0]), Operated(right, op.Operands[1]));
            if (left.Type == IrType.String && right.Type == IrType.String)
                return op.Name switch
                {
                    "+" => Concat(left, right),
                    "<" => Lt(TextOperation("compare", left, right), Num(0)), "<=" => Le(TextOperation("compare", left, right), Num(0)),
                    ">" => Gt(TextOperation("compare", left, right), Num(0)), ">=" => Ge(TextOperation("compare", left, right), Num(0)),
                    _ => throw new NotYetException($"`{op.Name}` of texts"),
                };
            // spec: TS-ASSIGN-024(43). An erased key retains its
            // runtime kind. A numeric addition needs the number arm.
            if (op.Name == "+" && op.Result!.Type.Only(Kinds.Number))
            {
                if (left.Type.Kind == IrTypeKind.Object) left = Fit(left, IrType.Number);
                if (right.Type.Kind == IrTypeKind.Object) right = Fit(right, IrType.Number);
            }
            // spec: CMP-HIL-005(3). An indexed argument can have a
            // numeric bound. Check the actual value before arithmetic.
            if (left.Type.IsTypeParameter && op.Operands[0].TypeOf.Only(Kinds.Number)) left = Fit(left, IrType.Number);
            if (right.Type.IsTypeParameter && op.Operands[1].TypeOf.Only(Kinds.Number)) right = Fit(right, IrType.Number);
            if (op.Name == "+" && (left.Type == IrType.String || right.Type == IrType.String)) return Concat(TextOf(left), TextOf(right));
            if (op.Detail == "count" && left.Type == IrType.BigInt) right = Big("fromNumber", Num(1));
            if (left.Type == IrType.BigInt && (right.Type == IrType.BigInt || right.Type == IrType.Number) ||
                left.Type == IrType.Number && right.Type == IrType.BigInt) return BigBinary(op.Name!, left, right);
            if (left.Type != IrType.Number || right.Type != IrType.Number) throw new NotYetException($"`{op.Name}` of a {left.Type.Kind} and a {right.Type.Kind}");
            if (op.Name is "&" or "|" or "^" or "<<" or ">>" or ">>>")
            {
                if (left is IrExpression.Local or IrExpression.Number) right = Bits(op.Operands[1], right);
                left = Bits(op.Operands[0], left);
            }
            // spec: CMP-IR-018(3). Products of two small integers are exact, including signed zero.
            if (op.Name == "*" && left is IrExpression.Number { Value: var a } && right is IrExpression.Number { Value: var b } &&
                a is >= -67108864 and <= 67108864 && b is >= -67108864 and <= 67108864 &&
                Math.Truncate(a) == a && Math.Truncate(b) == b) return Num(a * b);
            IrExpression Made(IrBinaryOperator by, bool isTest = false) => new IrExpression.Binary(by, left, right, isTest ? IrType.Boolean : IrType.Number);
            return op.Name switch
            {
                "+" => Made(IrBinaryOperator.Add), "-" => Made(IrBinaryOperator.Subtract), "*" => Made(IrBinaryOperator.Multiply), "/" => Made(IrBinaryOperator.Divide),
                "%" => Rem(left, right), "**" => Intrinsic(IntrinsicId.F64Pow, IrType.Number, left, right),
                "&" => Made(IrBinaryOperator.BitwiseAnd), "|" => Made(IrBinaryOperator.BitwiseOr), "^" => Made(IrBinaryOperator.BitwiseXor),
                "<<" => Made(IrBinaryOperator.ShiftLeft), ">>" => Made(IrBinaryOperator.ShiftRight), ">>>" => Made(IrBinaryOperator.UnsignedShiftRight),
                "<" => Made(IrBinaryOperator.Less, true), "<=" => Made(IrBinaryOperator.LessOrEqual, true), ">" => Made(IrBinaryOperator.Greater, true), ">=" => Made(IrBinaryOperator.GreaterOrEqual, true),
                _ => throw new NotYetException($"the operator `{op.Name}`"),
            };
        }

        // spec: TS-PATTERN-020(2). Destructuring checks the source
        // before evaluating a computed key or an assignment target.
        private void RequireSource(Op op)
        {
            var value = Value(op.Operands[0]);
            var held = Local("source", value.Type);
            body.Add(Set(held, value));
            if (value.Type.IsNullable)
            {
                var message = Cond(Missing(Get(held)), Text("Cannot destructure undefined"), Text("Cannot destructure null"));
                body.Add(IrCode.If(new IrExpression.IsNull(Get(held)),
                    owner.TypeError(message)));
            }
            results[op.Result!.Id] = Get(held);
        }

        private IrExpression Unary(Op op)
        {
            var value = Value(op.Operands[0]);
            // Unary plus and `!` take the kept value as it is.
            if (op.Name is "-" or "~" or "numeric") value = Operated(value, op.Operands[0]);
            return (op.Name, value.Type.Kind) switch
            {
                ("!", _) => Not(Truth(value)),
                ("+" or "numeric", _) when value.Type == owner.date => Time(value),
                ("-", IrTypeKind.BigInt) => Big("unary", value, Num(0)),
                ("~", IrTypeKind.BigInt) => Big("unary", value, Num(1)),
                ("numeric", IrTypeKind.BigInt) => value,
                ("-", IrTypeKind.Number) => Neg(value),
                ("+" or "numeric", IrTypeKind.Number) => value,
                // spec: TS-NUMBER-001(2). These primitives use the same
                // conversion as Number. Unary plus does not accept bigint.
                ("+", IrTypeKind.String or IrTypeKind.Boolean) => OpenNumber(Fit(value, Any)),
                ("+", IrTypeKind.Object) when op.Operands[0].TypeOf.Only(Kinds.String | Kinds.Boolean | Kinds.Number | Kinds.Absent)
                    => OpenNumber(Fit(value, Any)),
                ("~", IrTypeKind.Number) => new IrExpression.Binary(IrBinaryOperator.BitwiseXor, value, Num(-1), IrType.Number),
                _ => throw new NotYetException($"`{op.Name}` of a {value.Type.Kind}"),
            };
        }

        private IrExpression Same(Op op)
        {
            if (typeTests?.TryGetValue(op, out var test) == true)
                return op.Name == "===" ? Get(test) : Not(Get(test));
            var (left, right) = (Inspect(op.Operands[0]), Inspect(op.Operands[1]));
            // spec: CMP-IR-018(3). Keep a single-use mask next to its zero test.
            if (op.Name == "!==" && right is IrExpression.Number(0))
                left = Bits(op.Operands[0], left);
            // spec: CMP-HIL-022(7). Each module owns a closure for
            // the same global conversion. Its witness travels with it.
            var first = owner.LibraryAlias(function, op.Operands[0]);
            var second = owner.LibraryAlias(function, op.Operands[1]);
            if (first is "Number" or "String" or "Boolean") return ConversionTest(right, first);
            if (second is "Number" or "String" or "Boolean") return ConversionTest(left, second);
            return SameIdentity(left, right, op.Name == "===");

            IrExpression ConversionTest(IrExpression other, string name)
            {
                var test = new IrExpression.HasType(Fit(other, Any), owner.EmptyEntry(name));
                return op.Name == "===" ? test : Not(test);
            }
        }

        private static IrExpression Joined(List<IrExpression> texts) => texts.Count == 0 ? Text("") : texts.Aggregate(Concat);

        // ---- calls ---------------------------------------------------------------------------

        // What the library has under the name, where it is read before what it is given is worked out: the call names it again.
        private IrExpression Global(string name) => name switch
        {
            "console.log" or "console.error" or "console.warn" or "console.info" or "console.debug" => ConsoleMethod(name),
            _ when name.StartsWith("globalThis.", StringComparison.Ordinal) => Global(name[11..]),
            "encodeURI" or "decodeURI" or "encodeURIComponent" or "decodeURIComponent" or
                "Number.isInteger" or "Number.isSafeInteger" or "Number.isFinite" or "Number.isNaN" => Conversion(name),
            _ when IsError(name) => Conversion(name),
            "globalThis" or "Object" or "JSON" => LibraryValue(name),
            "Array.of" or "Object.values" or "Object.keys" or "Object.entries" => Conversion(name),
            "Date" or "Date.now" or "Date.parse" or "Date.UTC" or "Array.isArray" or "JSON.parse" or "JSON.stringify" or "Object.is" or "isFinite" or "isNaN" => Conversion(name),
            "console" => LibraryValue("Console"),
            "Math" => LibraryValue("Math"),
            "Number" or "Boolean" or "String" or "BigInt" or "parseFloat" or "parseInt" or "Math.sumPrecise" => Conversion(name),
            _ when PromiseStatic(name) => PromiseMethod(name),
            _ when ByteConstant(name) is { } width => Num(width),
            _ when name.StartsWith("Symbol.", StringComparison.Ordinal) => WellKnown(name),
            "undefined" => new IrExpression.Null(Any),
            "NaN" => Num(double.NaN), "Infinity" => Num(double.PositiveInfinity),
            _ when RuntimeLibrary.Constants.TryGetValue(name, out var number) => Num(number),
            _ when name.StartsWith("Math.", StringComparison.Ordinal) => MathMethod(name),
            _ => throw new NotYetException($"`{name}`"),
        };

        private void Call(Op op)
        {
            if (op.Target is Target.Library service && service.Name.StartsWith("provid", StringComparison.OrdinalIgnoreCase) && ProviderCall(op, service)) return;
            // spec: CMP-HIL-005(4). A primitive fallback has no
            // receiver for the class method selected by flow typing.
            if (op is { Detail: "conversion", Name: "toString", Operands: [var input] } &&
                textChoices.Contains(input) && op.Result!.Type.Only(Kinds.String))
            {
                Gives(op, JoinText(Value(input)));
                return;
            }
            if (CallHeld(op) || CallAlternatives(op) || CallOpenRest(op) || SequenceCall(op) || CallLibraryAlias(op)) return;
            if (op.Parts.Any(p => p.Kind == PartKind.Spread))
            {
                switch (op.Target)
                {
                    case Target.One { Function: var target }:
                        Gives(op, SpreadCall(op, owner.closures.Contains(target) ? Closure(target) : null, target));
                        return;
                    case Target.Through when op.Held is Operand.Temp held && !optionalMethods.Contains(held.Id) && results.TryGetValue(held.Id, out var callable) &&
                        !superMethods.ContainsKey(held.Id):
                        Gives(op, op.Operands is [var source]
                            ? WithReceiver(Receiver(source), Fit(callable, callable.Type.NonNull()), [], SpreadArguments(op))
                            : SpreadCall(op, Fit(callable, callable.Type.NonNull())));
                        return;
                    case Target.Value value:
                        Gives(op, SpreadCall(op, Callee(value.Held)));
                        return;
                }
            }
            switch (op.Target)
            {
                case Target.Library { Name: "Console.log" or "Console.error" or "Console.warn" or "Console.info" or "Console.debug" } console:
                    if (op.Parts.Any(static part => part.Kind == PartKind.Spread))
                    {
                        Gives(op, owner.library.ConsoleLine(WellFormed(SpreadLine(op)), console.Name is "Console.error" or "Console.warn"));
                        return;
                    }
                    Gives(op, owner.library.ConsoleLine(WellFormed(Joined([.. op.Parts.SelectMany((part, at) => at == 0 ? new[] { ShowArgument(part.Value) } : [Text(" "), ShowArgument(part.Value)])])), console.Name is "Console.error" or "Console.warn"));
                    return;
                case Target.One { Function: var called }:
                    if (owner.closures.Contains(called))
                    {
                        Gives(op, Apply(Closure(called), Arguments(op), known: called));
                        return;
                    }
                    Gives(op, Invoke(called, called.Class is not null && !called.IsStatic ? Value(op.Operands[0]) : null,
                        Arguments(op), optionalResult: AcceptsMissingResult(op, called)));
                    return;
                case Target.Through when op.Held is Operand.Temp field && methodCalls.TryGetValue(field.Id, out var view):
                    Gives(op, CallMember(view, op.Name!, Arguments(op), TypeOf(field.Type))); return;
                case Target.Through when op.Held is Operand.Temp baseRead && superMethods.TryGetValue(baseRead.Id, out var method):
                    var spread = SpreadArguments(op);
                    Gives(op, Invoke(method, method.IsStatic ? null : Receiver(op.Operands[0]), spread is null ? Arguments(op) : [], spread: spread));
                    return;
                case Target.Through when op.Held is Operand.Temp held && !optionalMethods.Contains(held.Id) && results.ContainsKey(held.Id):
                    // spec: TS-FUNCTION-011(4). A held union uses the
                    // same checked signature as a direct call.
                    var member = Callee(held);
                    Gives(op, op.Operands is [var instance]
                        ? WithReceiver(Receiver(instance), member, Arguments(op))
                        : Apply(member, Arguments(op)));
                    return;
                case Target.Through or Target.OneOf: Method(op); return;
                case Target.Library { Name: "AsyncIterable.[asyncIterator]" or "AsyncIterableIterator.[asyncIterator]" }:
                    Gives(op, AsyncSource(Receiver(op.Operands[0]))); return;
                case Target.Library { Name: "AsyncIterator.next" or "AsyncIterator.return" or "AsyncIterator.throw" or
                    "AsyncIterableIterator.next" or "AsyncIterableIterator.return" or "AsyncIterableIterator.throw" }:
                    IteratorRequest(op, async: true); return;
                case Target.Library { Name: "Iterator.next" or "Iterator.return" or "Iterator.throw" }:
                    IteratorRequest(op); return;
                // spec: TS-ITERATION-001(43), TS-ITERATION-002(2), TS-ITERATION-007(11)
                case Target.Library { Name: "Generator.[iterator]" or "AsyncGenerator.[asyncIterator]" or
                    "ArrayIterator.[iterator]" or "SetIterator.[iterator]" or "MapIterator.[iterator]" or
                    "StringIterator.[iterator]" or "RegExpStringIterator.[iterator]" or "IterableIterator.[iterator]" }:
                    Gives(op, Receiver(op.Operands[0])); return;
                case Target.Library { Name: "String.[iterator]" }:
                    if (!IndexedLoop(op, "[iterator]")) Gives(op, Cursor(Receiver(op.Operands[0]), "values", IrType.String));
                    return;
                case Target.Library { Name: "Iterable.[iterator]" }:
                    Gives(op, OpenSource(Receiver(op.Operands[0]))); return;
                case Target.Library generator when generator.Name is "Generator.next" or "Generator.return" or "Generator.throw" or
                    "MapIterator.next" or "SetIterator.next" or "ArrayIterator.next" or "StringIterator.next" or "RegExpStringIterator.next" or "IterableIterator.next" or
                    "AsyncGenerator.next" or "AsyncGenerator.return" or "AsyncGenerator.throw":
                    var argument = Arguments(op).FirstOrDefault() ?? new IrExpression.Null(Any);
                    var operation = generator.Name switch
                    {
                        "Generator.return" or "AsyncGenerator.return" => 1,
                        "Generator.throw" or "AsyncGenerator.throw" => 2,
                        _ => 0,
                    };
                    var iterator = Receiver(op.Operands[0]);
                    Gives(op, iterator.Type == owner.asyncIterator ? Request(iterator, Num(operation), argument) :
                        Resume(iterator, operation, argument));
                    return;
                // spec: TS-ARRAY-013(6). A full fill can initialize the new slots directly.
                case Target.Library { Name: "Array" } when DeferredArray(op): return;
                case Target.Library { Name: "Array" or "Array.of" or "Array.from" }: Gives(op, NewArray(op)); return;
                case Target.Library { Name: "Array.isArray" }:
                    // spec: TS-ARRAY-014(3). No primitive can take
                    // the array arm. Still evaluate the argument.
                    var candidate = Arguments(op).Single();
                    if (candidate.Type.Kind is IrTypeKind.Number or IrTypeKind.Boolean or IrTypeKind.String or IrTypeKind.BigInt)
                    {
                        body.Add(Do(candidate));
                        Gives(op, False);
                    }
                    else Gives(op, ArrayTest(candidate));
                    return;
                case Target.Library name when name.Name.StartsWith("Array.", StringComparison.Ordinal) || name.Name.StartsWith("ReadonlyArray.", StringComparison.Ordinal):
                    var methodName = name.Name[(name.Name.IndexOf('.') + 1)..];
                    if (!IndexedLoop(op, methodName)) Gives(op, ArrayCall(op, methodName));
                    return;
                case Target.Library weak when weak.Name.Split('.')[0] is "WeakMap" or "WeakSet" or "WeakRef":
                    Gives(op, WeakCall(op, weak.Name));
                    return;
                case Target.Library { Name: "Map.groupBy" or "Object.groupBy" } grouping:
                    Gives(op, GroupBy(op, grouping.Name == "Object.groupBy"));
                    return;
                case Target.Library map when map.Name.Split('.')[0] is "Map" or "Set" or "ReadonlyMap" or "ReadonlySet":
                    if (!TableLoop(op))
                    {
                        // An optional T has its own linked slot. Let the destination
                        // check the raw lookup before projecting a structural bound.
                        Gives(op, TableCall(op));
                    }
                    return;
                case Target.Library error when IsError(error.Name): Gives(op, SourceError(error.Name, Arguments(op))); return;
                // spec: TS-OBJECT-002(15). Each primitive uses its
                // own text conversion, including after an optional call.
                case Target.Library when op.Name == "toString" && op.Parts.Count == 0 &&
                    op.Operands is [var scalar] && scalar.TypeOf.Only(Kinds.String | Kinds.Number | Kinds.Boolean | Kinds.Absent):
                    Gives(op, TextOf(Receiver(scalar)));
                    return;
                case Target.Library { Name: "Object.toString" } when op.Detail != "super" ||
                    Receiver(op.Operands[0]).Type is not { Kind: IrTypeKind.Class } home || !owner.ErrorInstance(home.Index):
                    Gives(op, JoinText(Receiver(op.Operands[0]))); return;
                case Target.Library { Name: "Error.toString" or "Object.toString" }:
                    var errorValue = Receiver(op.Operands[0]);
                    if (errorValue.Type.Kind != IrTypeKind.Class || !owner.ErrorInstance(errorValue.Type.Index)) throw new NotYetException("an error viewed as an object");
                    // spec: CMP-HIL-012(4). Super selects the base body with the original receiver.
                    Gives(op, new IrExpression.Call(op.Detail == "super" ? new IrCallee.Function(owner.errorText) :
                        new IrCallee.Virtual(errorValue.Type.Index, 0, owner.errorText), [errorValue], IrType.String));
                    return;
                case Target.Library { Name: "Promise.then" or "Promise.catch" or "Promise.finally" or "Promise.reject" } reaction:
                    Gives(op, Reaction(op, reaction.Name)); return;
                case Target.Library { Name: "Promise.all" or "Promise.race" or "Promise.any" or "Promise.allSettled" } group:
                    Gives(op, PromiseGroup(op, group.Name)); return;
                case Target.Library { Name: "Promise.withResolvers" }: Gives(op, WithResolvers(op)); return;
                case Target.Library { Name: "Promise.resolve" } promise: Gives(op, PromiseCall(op, promise.Name)); return;
                case Target.Library { Name: "String.split" } when SplitCaptures(op): return;
                // spec: TS-PROFILE-004(1). Assign writes the target and
                // returns it. The intersection describes no new object.
                case Target.Library library:
                    Gives(op, LibraryCall(op, library.Name), keepStorage: library.Name is "Object.assign" or "globalThis.Object.assign" ||
                        GlobalName(library.Name) == "JSON.stringify" && Observed(op));
                    return;
                case Target.Value value: Gives(op, Apply(Callee(value.Held), Arguments(op))); return;
                // spec: CMP-HIL-012(3). A linked field or call result
                // can itself be the function. Read it through the same
                // checked receiver as a local callable, including optional calls.
                case Target.Package or Target.Open when op.Held is Operand.Temp saved &&
                    results.TryGetValue(saved.Id, out var closure) && closure.Type.Kind == IrTypeKind.Function:
                    Gives(op, Apply(Callee(saved), Arguments(op)));
                    return;
                default: throw new NotYetException("a call of something not known");
            }
        }

        // ---- control -------------------------------------------------------------------------

        // spec: CMP-HIL-012(1)
        private void If(Op op)
        {
            var result = op.Result is { } wanted ? Local("%" + wanted.Id, JoinStorage(op)) : null;
            if (result?.Type.IsNullable == true && op.Result!.Type.Only(Kinds.Number | Kinds.String | Kinds.Boolean | Kinds.Absent))
            {
                wider.Add(op.Result);
                SaveOptional(op.Result);
            }
            given.Push(result);
            var condition = ItemTest(op, Value(op.Operands[0]));
            // spec: TS-VALUE-002(32). A present value cannot select
            // a fallback that has no representation at the join.
            if (condition is IrExpression.Local absent && body is [.., IrStatement.Assign(var checkedFlag,
                    IrExpression.IsNull({ Type.IsNullable: false }))] && checkedFlag == absent.Source)
                body.AddRange(Side("else"));
            else if (condition is IrExpression.Boolean constant)
                body.AddRange(Side(constant.Value ? "then" : "else"));
            else
                body.Add(new IrStatement.If(Truth(condition), Side("then"), Side("else")));
            given.Pop();
            if (result is not null) results[op.Result!.Id] = Get(result);

            ImmutableArray<IrStatement> Side(string role)
            {
                if (op.Regions.FirstOrDefault(region => region.Role == role) is not { } region) return [];
                // spec: VM-EXEC-010(2). On the present side of ?? the cast
                // checks the scalar itself. Use the very same saved value.
                if (role == "else" && result?.Type.Kind is IrTypeKind.Number or IrTypeKind.Boolean &&
                    condition is IrExpression.Local test && body is [.., IrStatement.Assign(var flag,
                        IrExpression.IsNull(IrExpression.Local { Type.Kind: IrTypeKind.Object } held))] &&
                    flag == test.Source && region.Body is [{ Kind: OpKind.Give, Operands: [Operand.Temp item] }] &&
                    !deferred.ContainsKey(item.Id) && !qualified.ContainsKey(item.Id) &&
                    results.TryGetValue(item.Id, out var value) && value == held)
                    return [Set(result, new IrExpression.Narrow(held, result.Type))];
                if (role != "then" || dictionaryTests == null || op.Operands[0] is not Operand.Temp testValue ||
                    !dictionaryTests.TryGetValue(testValue.Id, out var proof)) return Apart(region.Body);
                // spec: CMP-HIL-012(1). A true result of a && b also proves a.
                if (op.Result is { } joined && op.Regions.Any(r => r.Role == "else" && r.Body is
                    [{ Kind: OpKind.Give, Operands: [Operand.Constant { Kinds: Kinds.Boolean, Text: "false" }] }]))
                    dictionaryTests[joined.Id] = proof;
                var prior = checkedDictionary;
                checkedDictionary = proof;
                try { return Apart(region.Body); }
                finally { checkedDictionary = prior; }
            }
        }

        // Leaving the loop leaves the label around it, and going on leaves the one around its body: what comes next is the update,
        // and in a `do` the test.
        private readonly List<Variable> perTurn = [];

        // spec: CMP-HIL-013(6)
        private void Loop(Op op)
        {
            var (leave, next) = (nextLabel++, nextLabel++);
            labels[op.Name!] = (leave, next);
            var fresh = perTurn.ToArray();
            perTurn.Clear();
            // Closures in the initializer keep their own binding, even on the first turn.
            foreach (var binding in fresh)
            {
                var cell = shared[binding];
                body.Add(Set(cell, new IrExpression.New(cell.Type.Index, null, [Read(binding)])));
            }
            var condition = True;
            var turn = ImmutableArray.CreateBuilder<IrStatement>();
            foreach (var region in op.Regions)
                switch (region.Role)
                {
                    case "test":
                        var goes = Local("goes", IrType.Boolean);
                        loopTests.Add(goes);
                        given.Push(goes);
                        var test = Apart(region.Body);
                        given.Pop();
                        if (region == op.Regions[0] && owner.project?.Debug != true &&
                            LeadingComparison(test, goes) is { } comparison && TestOnly(region))
                        {
                            condition = comparison;
                            break;
                        }
                        turn.AddRange(test);
                        turn.Add(IrCode.If(Not(Get(goes)), new IrStatement.BreakTo(leave)));
                        break;
                    case "body":
                        turn.Add(new IrStatement.Labelled(next, Apart(region.Body)));
                        foreach (var binding in fresh)
                        {
                            var cell = shared[binding];
                            turn.Add(Set(cell, new IrExpression.New(cell.Type.Index, null, [Read(binding)])));
                        }
                        break;
                    default: turn.AddRange(Apart(region.Body)); break;
                }
            body.Add(new IrStatement.Labelled(leave, [new IrStatement.Loop(condition, turn.ToImmutable(), [])]));
        }
    }
}
